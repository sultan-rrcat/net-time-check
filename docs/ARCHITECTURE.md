# NetTimeCheck - Architecture and Technical Notes

## 1. Overview
```
MainForm (UI thread)
  |  Scan / Stop / settings
  v
Scanner  --- ThreadPool workers (SemaphoreSlim, default 64) --->  per-host pipeline
  |                                                                  |
  |  <------------- HostResult via BeginInvoke ----------------------+
  v
DataGridView (254 rows)  +  status bar counters
```

## 2. Per-host pipeline
```
1. PingProbe.Run(ip)            -> reachable, rttMs
2. TcpProbe.IsOpen(ip, 445)     -> smbOpen
3a. smbOpen:   RemoteTod.Get(ip) -> utc, tzOffsetMin, error code
3b. !smbOpen:  NtpClient.Query(ip) -> utc, offset
4. DriftMath.Compute(...)       -> driftSeconds
5. Classify -> HostStatus, message
6. Reverse DNS (optional, 1 s)
```
Steps 1 and 2 can run concurrently. Every step is wrapped in try/catch and returns a result object; no exception escapes the worker.

## 3. Components
### HostResult / HostStatus / DeviceKind
Fields: `Ip, Hostname, Pingable, RttMs, Device, RemoteUtc (DateTime?), RemoteLocal (DateTime?), TzOffsetMinutes (int?), DriftSeconds (double?), Status, Message, CheckedAt`.
`HostStatus`: `Pending, Scanning, Ok, Drift, PingOnly, AccessDenied, Unreachable, Error`.
`DeviceKind`: `Unknown, Windows, Other`. A new row starts as `Pending` / `Unknown` with the nullable fields unset.

### SubnetInput (pure)
`TryParse(text, out prefix)` accepts `a.b.c` or `a.b.c.0` (each octet 0-255, network octet must be 0) and returns the normalized `a.b.c`; everything else is rejected. `BuildAddresses(prefix)` returns `x.x.x.1` through `x.x.x.254` (254 entries) and throws `ArgumentException` for an invalid prefix. MainForm validates with `TryParse` before scanning, so no address outside the /24 can ever be built.

### PingProbe
`TryPing(ip, out rttMs)`, 2 attempts of 1500 ms, best RTT kept. Never throws: `PingException` and all-failed attempts return `false`. Dispose the `Ping` object.

### TcpProbe
`IsOpen(ip, port)`, `TcpClient.BeginConnect` + `WaitOne(2000)`; close the client and the wait handle in `finally`. Refused/timeout/`SocketException` all mean closed. `SmbPort = 445` is the only port the app probes.

### RemoteTod (the `net time` equivalent)
```csharp
[DllImport("netapi32.dll", CharSet = CharSet.Unicode)]
static extern int NetRemoteTOD(string uncServerName, out IntPtr bufferPtr);
[DllImport("netapi32.dll")]
static extern int NetApiBufferFree(IntPtr buffer);

[StructLayout(LayoutKind.Sequential)]
struct TIME_OF_DAY_INFO {
    public uint   tod_elapsedt;   // seconds since 1970-01-01 UTC
    public uint   tod_msecs;
    public uint   tod_hours;      // remote local time fields
    public uint   tod_mins;
    public uint   tod_secs;
    public uint   tod_hunds;
    public int    tod_timezone;   // minutes WEST of... see note
    public uint   tod_tinterval;
    public uint   tod_day;
    public uint   tod_month;
    public uint   tod_year;
    public uint   tod_weekday;
}
```
- Call with `"\\\\" + ip`. Marshal with `Marshal.PtrToStructure`; free the buffer in `finally`.
- UTC = `1970-01-01 + tod_elapsedt` seconds. **Do not add `tod_msecs`:** on the tested Windows 10/11 hosts it is not the sub-second remainder (it tracked system uptime, ~26 h), so adding it shifted the result by more than a day. Resolution is one second.
- `tod_timezone` is minutes **west** of GMT: positive = west, negative = east. The app stores the negated value (minutes east), matching `TimeZoneInfo`. Resolved empirically 2026-12-02 on a UTC+05:30 host: `tod_timezone = -330`, `GetUtcOffset = +330`.
- `tod_hours` / `tod_mins` / `tod_secs` are documented as the remote's local wall clock but returned UTC on the tested hosts. Never read them; derive local time as `utc + offset`.
- Return codes: `0` OK; `5` access denied; `53` network path not found; `1722` RPC unavailable; others -> Error with the numeric code in Message.
- **Hard timeout:** the API can block 20 s or more. Run it on a dedicated background thread and `Join(5000)`; if still running, abandon the thread (`IsBackground = true`) and report timeout. Do not call `Thread.Abort`.
- Connecting by IP forces NTLM. If the domain blocks NTLM, valid users get error 5. Optional fallback (S-priority): resolve hostname via reverse DNS and retry with the name so Kerberos can be used.

### NtpClient
Hand-written NTPv3 client, no library.
- Packet: 48 bytes, byte 0 = `0x1B` (LI=0, VN=3, Mode=3). Zero the rest.
- Send via `UdpClient`, receive with a 2000 ms timeout.
- Parse transmit timestamp: bytes 40-47; seconds = big-endian uint32 at 40, fraction = big-endian uint32 at 44. NTP epoch = 1900-01-01 UTC. `utc = epoch + seconds + fraction/2^32`.
- Validate: response length >= 48, mode (byte0 & 7) is 4 (server) or 5, stratum != 0 (0 = kiss-o'-death, report as "NTP refused").
- Record T1 (before send) and T4 (after receive) from `Stopwatch`/`DateTime.UtcNow`.

### DriftMath
```
rtt   = T4 - T1                          (local)
local = T4 - rtt/2                       (local UTC at the moment the remote clock was sampled)
drift = remoteUtc - local                (seconds, + means remote is ahead)
```
For NetRemoteTOD, T1/T4 bracket the API call. Pure static functions; keep them testable. `IsAboveThreshold(drift, threshold)` gives the FR-10 decision (absolute value) so the UI never re-implements it.

### Scanner
- One instance per scan: `new Scanner(addresses, threshold, resolveHostnames, onResult, onFinished)` then `Start()`. A stopped scan's workers unwind on their own while the next scan uses a fresh instance, so Stop never blocks a restart.
- Inputs are explicit addresses from `SubnetInput.BuildAddresses`, which also lets the double-click re-check scan a single host.
- `ThreadPool.QueueUserWorkItem` per host gated by `SemaphoreSlim(64)`. The token is checked before ping, before the TCP probe, and before publishing; a cancelled host returns no result.
- Stop cancels queued workers at once and the UI ignores in-flight results by sequence number. In-flight probes still finish under their own timeouts (ping at most 3 s, RemoteTOD at most 5 s); the UI does not wait for them.
- Auto-repeat: the 1 s UI timer starts a new scan only when no scan is running and the chosen interval has elapsed. An invalid subnet turns auto-repeat off instead of popping a timer-driven dialog.
- Publishes `HostResult` to the UI via `BeginInvoke`; guards for form disposed. One host's exception becomes that row's ERROR, never a scan failure.
- Reverse DNS is opt-in (`_resolveHostnames`, default off) and runs on a task with a 1 s wait; any failure yields an empty hostname.

### MainForm
- Built from a `TableLayoutPanel` (toolbar, header clock, grid, status strip), so resizing and DPI scaling are deterministic; no absolute positions.
- Top panel: subnet textbox (default `200.200.200`), threshold numeric (0-3600), Scan/Stop, reverse DNS opt-in, auto-repeat checkbox + interval (min 10 s), problems-only checkbox.
- Header labels: operator local time, UTC, timezone (1 s Timer).
- `DataGridView`: read-only, `DoubleBuffered = true` (set via reflection on the control's protected property), virtual mode not required for 254 rows, `AllowUserToAddRows = false`. Show mode with fill weights.
- The 254 rows are created once and looked up by IP, never by row index, because sorting reorders them. A `SortCompare` handler sorts IPs numerically (not lexically) and RTT/drift numerically.
- Row colors set in one `StatusColor(status)`; status text in one `StatusText(status)`.
- Double-click re-checks one host through the same Scanner with a one-element address list; Ctrl+C copies selected rows as TSV.
- Status strip with counters, progress (n of 254) and duration.

### Program
- `Application.EnableVisualStyles()`. High-DPI awareness comes from `app.manifest` (PerMonitorV2); no P/Invoke needed. Use `AutoScaleMode.Dpi` on the form.
- Runtime check: read registry `HKLM\SOFTWARE\Microsoft\NET Framework Setup\NDP\v4\Full\Release`; if < 528040 (4.8), show a MessageBox and exit.
- Global handlers `Application.ThreadException` and `AppDomain.UnhandledException`: show a message, never silently die.

### CsvExporter (deferred)
CSV export is not part of this build (see `docs/REQUIREMENTS.md`, "Open questions"). The app writes no files. If it is reinstated: UTF-8 with BOM, CRLF, quote all fields, double inner quotes, and prefix `'` for cells starting with `=`, `+`, `-`, `@`.

## 4. Threading rules
- Only the UI thread touches controls.
- Shared counters use `Interlocked`.
- Worker threads never throw to the pool; top-level try/catch in each work item.
- On Stop: set a volatile flag, release waiting workers, do not abort threads.
- `Thread` is not `IDisposable`; its OS handle is released by the finalizer. Handle counts therefore settle after a GC rather than immediately. Measured over 50 scans the process is flat (421 -> 421 handles, 37 -> 37 threads after warm-up).

## 5. Performance budget
254 hosts, concurrency 64, worst case per dead host ~ 1.5 s x 2 pings + 2 s TCP/NTP = about 5 s. Four waves give a worst case of about 20 s. Typical scans with mostly live hosts finish in a few seconds.

## 6. Build notes
- Project: `NetTimeCheck.csproj` (SDK-style), `TargetFramework=net48`, `LangVersion=10.0`, `TreatWarningsAsErrors=true`, no `PackageReference`.
- The .NET Framework 4.8 Developer Pack provides the reference assemblies, so the compiler rejects any API newer than 4.8. (If the pack is absent the SDK may try to restore a reference-assembly package from NuGet; that works on the online dev PC but is build-time only and is not shipped.)
- Build with `build.cmd`: it runs `dotnet build -c Release -o dist`, deletes `.pdb`/`.config` side files, and prints the SHA-256. Only `dist\NetTimeCheck.exe` is deployed.
- Language features requiring runtime types absent from .NET Framework (ranges/indices, records, `init`) are not allowed even though `LangVersion` 10 would accept some of them.
- Release steps: build, compute SHA-256, record hash and version in the release notes, copy via approved media, smoke-test on a Windows 10 PC with .NET 4.8 and on Windows 11.
