# NetTimeCheck - Architecture and Technical Notes

## 1. Overview
```
MainForm (UI thread)
  |  Scan / Stop / Export / settings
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
### HostResult / HostStatus
Fields: `Ip, Hostname, Pingable, RttMs, DeviceType, RemoteUtc (DateTime?), RemoteLocal (DateTime?), TzOffsetMinutes (int?), DriftSeconds (double?), Status, Message, CheckedAt`.
`HostStatus`: `Pending, Scanning, Ok, Drift, PingOnly, AccessDenied, Unreachable, Error`.

### PingProbe
`System.Net.NetworkInformation.Ping.Send(ip, 1500)`, 2 attempts, keep best RTT. Dispose the Ping object. Catch `PingException`.

### TcpProbe
`TcpClient.BeginConnect` + `WaitOne(2000)`; close the client in `finally`. Treat refused/timeout as closed.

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
- UTC = `1970-01-01 + tod_elapsedt` seconds.
- `tod_timezone` is minutes from GMT as reported by the remote (sign convention: negative = east of GMT per MS docs for this field). **Verify empirically** against a host whose timezone is known and document the result here.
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
For NetRemoteTOD, T1/T4 bracket the API call. Pure static functions; keep them testable.

### Scanner
- Inputs: base prefix, concurrency, cancellation token, per-host callback.
- `ThreadPool.QueueUserWorkItem` per host gated by `SemaphoreSlim`. Check the cancellation flag before each step.
- Auto-repeat: a `System.Windows.Forms.Timer` on the UI thread starts a new scan only if the previous one has completed.
- Publishes `HostResult` to the UI via `BeginInvoke`; guard for form disposed.

### MainForm
- Top panel: subnet textbox (default `200.200.200`), threshold numeric, auto-repeat checkbox + interval, Scan/Stop/Export buttons, problems-only checkbox.
- Header labels: operator local time, UTC, timezone (1 s Timer).
- `DataGridView`: read-only, `DoubleBuffered = true` (set via reflection on the control's protected property), virtual mode not required for 254 rows, `AllowUserToAddRows = false`, column sort handler that sorts IPs numerically (not lexically).
- Row colors set in a single `ApplyStatusColor(row, status)`.
- Status strip with counters.

### Program
- `Application.EnableVisualStyles()`. High-DPI awareness comes from `app.manifest` (PerMonitorV2); no P/Invoke needed. Use `AutoScaleMode.Dpi` on the form.
- Runtime check: read registry `HKLM\SOFTWARE\Microsoft\NET Framework Setup\NDP\v4\Full\Release`; if < 528040 (4.8), show a MessageBox and exit.
- Global handlers `Application.ThreadException` and `AppDomain.UnhandledException`: show a message, never silently die.

### CsvExporter
UTF-8 with BOM, CRLF, quote all fields, double inner quotes, prefix `'` for cells starting with `=`, `+`, `-`, `@`. Pure function returning a string.

## 4. Threading rules
- Only the UI thread touches controls.
- Shared counters use `Interlocked`.
- Worker threads never throw to the pool; top-level try/catch in each work item.
- On Stop: set a volatile flag, release waiting workers, do not abort threads.

## 5. Performance budget
254 hosts, concurrency 64, worst case per dead host ~ 1.5 s x 2 pings + 2 s TCP/NTP = about 5 s. Four waves give a worst case of about 20 s. Typical scans with mostly live hosts finish in a few seconds.

## 6. Build notes
- Project: `NetTimeCheck.csproj` (SDK-style), `TargetFramework=net48`, `LangVersion=10.0`, `TreatWarningsAsErrors=true`, no `PackageReference`.
- The .NET Framework 4.8 Developer Pack provides the reference assemblies, so the compiler rejects any API newer than 4.8. (If the pack is absent the SDK may try to restore a reference-assembly package from NuGet; that works on the online dev PC but is build-time only and is not shipped.)
- Build with `build.cmd`: it runs `dotnet build -c Release -o dist`, deletes `.pdb`/`.config` side files, and prints the SHA-256. Only `dist\NetTimeCheck.exe` is deployed.
- Language features requiring runtime types absent from .NET Framework (ranges/indices, records, `init`) are not allowed even though `LangVersion` 10 would accept some of them.
- Release steps: build, compute SHA-256, record hash and version in the release notes, copy via approved media, smoke-test on a Windows 10 PC with .NET 4.8 and on Windows 11.
