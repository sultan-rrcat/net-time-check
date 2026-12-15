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
1. PingProbe.Run(ip)            -> reachable, rttMs, ttl
2. TcpProbe.IsOpen(ip, 445)     -> smbOpen
3a. smbOpen:   RemoteTod.Get(ip) -> utc, tzOffsetMin, error code
3b. !smbOpen:  NtpClient.Query(ip) -> utc, offset
4. DriftMath.Compute(...)       -> driftSeconds
5. Identification probes, only for hosts that answered:
   ArpProbe -> MAC/OUI; PortScanProbe -> core ports;
   NetBiosProbe -> name/domain/roles; SmbServerInfo -> name/version/type
6. SystemClassifier.Classify(fingerprint) -> label, confidence, evidence
7. Classify -> HostStatus, message
```
Steps 1 and 2 can run concurrently. Every step is wrapped in try/catch and returns a result object; no exception escapes the worker. The scan token is checked between steps, and ping, TCP and RemoteTOD also observe it while blocked (see the Stop notes below).

## 3. Components
### HostResult / HostStatus / DeviceKind / Confidence
Fields: `Ip, Pingable, RttMs, Device, Fingerprint, Classification, RemoteUtc (DateTime?), RemoteLocal (DateTime?), TzOffsetMinutes (int?), DriftSeconds (double?), Status, Message, CheckedAt`.
`HostStatus`: `Pending, Scanning, Ok, Drift, PingOnly, AccessDenied, Unreachable, Error`.
`DeviceKind`: `Unknown, Windows, Other` (kept for the TOD/NTP routing path).
`Confidence`: `Low, Medium, High`.
`Fingerprint` (`HostFingerprint`) holds the free signals (TTL, SMB open, time source) plus the identification evidence (open ports, NetBIOS name/domain/roles, SMB name/version/type, MAC/vendor). `Classification` is the immutable `SystemClassification` (label, confidence, evidence). A new row starts as `Pending` / `Unknown` / `Unknown` with the nullable fields unset.

### SubnetInput (pure)
`TryParse(text, out prefix)` accepts `a.b.c` or `a.b.c.0` (each octet 0-255, network octet must be 0) and returns the normalized `a.b.c`; everything else is rejected. `BuildAddresses(prefix)` returns `x.x.x.1` through `x.x.x.254` (254 entries) and throws `ArgumentException` for an invalid prefix. MainForm validates with `TryParse` before scanning, so no address outside the /24 can ever be built.

### PingProbe
`TryPing(ip, out rttMs, out ttl)` and the token overload, 2 attempts of 1500 ms, best RTT kept. The TTL comes from the reply that produced the best RTT and is free evidence of the initial TTL (128 = Windows family, 64 = Linux/Unix or network gear, 255 = network gear). Never throws: `PingException` and all-failed attempts return `false`. Dispose the `Ping` object. The overload taking a `CancellationToken` stops between attempts, so Stop costs at most one in-flight timeout.

### TcpProbe
`IsOpen(ip, port, token)`, `TcpClient.BeginConnect` + `WaitHandle.WaitAny(connect, token.WaitHandle, 2000)`; close the client and the wait handle in `finally`. A cancelled token aborts the pending connect immediately instead of waiting out the timeout. Refused/timeout/`SocketException` all mean closed. `SmbPort = 445` is probed for the time path; the extra core ports are in `PortScanProbe`.

### PortScanProbe
`Scan(ip, token)` starts all core ports (22, 23, 80, 139, 443, 3389, 9100) at once and gives the whole set one 700 ms deadline, so an unreachable host pays the budget once, not once per port. It polls `IAsyncResult.IsCompleted` every 10 ms, records only handshakes that complete, and closes every pending socket in `finally`. The token is checked in the loop, so Stop returns quickly.

### NetBiosProbe
NBSTAT query to UDP 137, 500 ms budget, `Socket.Poll(50 ms)` slices so Stop is never blocked long. The 50-byte query is the wildcard name `*` encoded as 32 characters + type `0x21` + class IN. The parser walks the DNS-compressed answer and reads the 18-byte node entries: suffix `0x00` unique = computer name, `0x00` group = workgroup/domain, `0x1C` = domain controller, `0x20` = file server. Name and domain are display-only; they never touch `hostnames.json`. `BuildRequest` and `TryParse` are public and socket-free for tests/Verify.

### SmbServerInfo
`NetServerGetInfo(level 101)` on `netapi32.dll` for hosts with 445 open. Returns server name, reported OS major/minor, and `SV_TYPE_*` role flags (domain controller 0x8/0x10, time source 0x20, print queue 0x200). Like `RemoteTOD`, it runs on a background thread with a 1.5 s hard timeout and a 50 ms token poll; the buffer is freed with `NetApiBufferFree` in `finally`. Access denied or any other error is simply missing evidence.

### ArpProbe / OuiVendorTable
`SendARP` from `iphlpapi.dll`, only for targets in a subnet this PC is directly attached to (`IsOnLink` compares the target and each local IPv4 address under its mask). Off-link hosts are skipped because the gateway's MAC would mislabel the device. `SendARP` has no timeout argument, so it uses the same abandoned-background-thread pattern with a 1 s boundary. `OuiVendorTable` maps the first three octets to a curated vendor + category (VM, network, printer, storage, computer); a miss is normal and only means "not in the table".

### SystemClassifier (pure)
Rule engine over `HostFingerprint`, no I/O. `TtlClass` buckets the reply TTL to 64/128/255. The rules prefer distinctive evidence: a printer/storage OUI outranks OS hints; DC flags give `Windows Server (DC)`; SMB with a Windows TTL/OS version/139/3389 gives `Windows`; SMB alone gives `SMB device`; SSH or a Linux TTL gives `Linux/Unix`; TTL 255 or a network OUI gives `Network device (Vendor)`; VM OUIs add `(VM)`. Confidence grows with the number of agreeing signals. Weak evidence returns a low-confidence label or `Unknown`, never a confident guess. The evidence string is shown in the details window.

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
- **Hard timeout:** the API can block 20 s or more. Run it on a dedicated background thread and poll `Join(100)` up to 5000 ms; if still running, abandon the thread (`IsBackground = true`) and report timeout. Do not call `Thread.Abort`. The poll also checks the scan token, so a Stop does not wait the full 5 s.
- Connecting by IP forces NTLM. If the domain blocks NTLM, valid users get error 5; that is reported as ACCESS DENIED, with a count in the scan log.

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
- One instance per scan: `new Scanner(addresses, threshold, onResult, onFinished)` then `Start()`. A stopped scan's workers unwind on their own while the next scan uses a fresh instance, so Stop never blocks a restart.
- Inputs are explicit addresses from `SubnetInput.BuildAddresses`, which also lets the double-click re-check scan a single host.
- `ThreadPool.QueueUserWorkItem` per host gated by `SemaphoreSlim(64)`. The token is checked before ping, after ping, before the TCP probe, before the time query, and before publishing; a cancelled host returns no result.
- Stop cancels queued workers at once and the UI ignores in-flight results by sequence number. In-flight calls are token-aware: the TCP wait aborts immediately, ping stops between attempts, and the RemoteTOD poll returns within 100 ms. The slowest in-flight call is a 2 s NTP receive, so a stopped scan settles in about 1-2 s (measured).
- Auto-repeat: the 1 s UI timer starts a new scan only when no scan is running and the chosen interval has elapsed. An invalid subnet turns auto-repeat off instead of popping a timer-driven dialog.
- Publishes `HostResult` to the UI via `BeginInvoke`; guards for form disposed. One host's exception becomes that row's ERROR, never a scan failure.
- Access-denied results are counted (`Interlocked`) and written as one summary line at the end of the scan, not one line per host: a subnet where SMB answers but time queries are denied would otherwise produce up to 254 file appends, and the grid already shows each host's message.
- Identification probes always run for hosts that answered ping, 445 or a time query, so a dead host never pays for them. Each probe has its own hard timeout and observes the token; the classifier runs in the worker, never on the UI thread.

### MainForm
- Built from a `TableLayoutPanel` (toolbar, header clock, grid, status strip), so resizing and DPI scaling are deterministic; no absolute positions.
- Typography: one 10 pt Segoe UI `Font` on the form, created before any child, so every control inherits it. `DataGridView` ignores the font for row and header heights (it keeps 22/23 px), so `RowTemplate.Height` is `Font.Height + 8` and the header height is measured (`ColumnHeadersHeightSizeMode = AutoSize`, wrapping off). Column `FillWeight`s follow the measured 10 pt widths so the full `yyyy-MM-dd HH:mm:ss` stays visible at the default 1320x700 window. `StatusStrip` does not inherit the form font, so it is set explicitly; its labels are auto-sized instead of fixed widths.
- Top panel: subnet textbox (default `200.200.200`), threshold numeric (0-3600), Scan/Stop/Show logs, auto-repeat checkbox + interval (min 10 s, default 60 s), problems-only checkbox, control-room-only checkbox.
- Header labels: operator local time, UTC, timezone (1 s Timer).
- `DataGridView`: `DoubleBuffered = true` (set via reflection on the control's protected property), virtual mode not required for 254 rows, `AllowUserToAddRows = false`. Show mode with fill weights. All columns are read-only except Hostname; `EditMode = EditProgrammatically` and the double-click handler calls `BeginEdit`, so the operator cannot type into another cell. Starting a scan calls `EndEdit` first.
- The 254 rows are created once and looked up by IP, never by row index, because sorting reorders them. A `SortCompare` handler sorts IPs numerically (not lexically), Ping as blank / Online by RTT / Offline, and drift numerically.
- Row colors set in one `StatusColor(status)`; status and ping text come from `HostDetailsModel` so the grid and the details window cannot drift apart. Only four light colors: green OK, red DRIFT, yellow PING ONLY / ACCESS DENIED / ERROR (online but no usable time), grey UNREACHABLE; PENDING/SCANNING stay white.
- Double-click on the Hostname cell edits it. Double-click on any other cell is read-only: a measured row opens (or retargets) the single `HostDetailsForm` with the stored values and makes no network call and no `SCANNING` flash; a `PENDING` row starts a single-host scan through the same Scanner with a one-element address list and the window opens when the first measured result for it arrives (`_detailsAfterScanIp`). A `SCANNING` row or an in-flight full scan ignores the double-click. `ApplyResult` refreshes the open window when a later scan (full, auto-repeat) reports that IP, so the window never has to resync on open. Ctrl+C copies selected rows as TSV.
- Hostname edits end in `CellEndEdit`: the trimmed value (with any leading `*` stripped) is kept in a `Dictionary<string, HostNameEntry>` keyed by IP, `RenderRow` re-applies it plus the `*` control-room marker, and `HostNameStore.Save` rewrites the file immediately. An unchanged or cancelled edit writes nothing. A save failure shows one warning per session with the file path; the name still applies to the current run.
- Row visibility is centralized in `IsRowVisible` / `ApplyRowVisibility`: the control-room filter (marked in `hostnames.json`) and the problems-only filter both have to pass. Hostnames are reloaded silently (`Load(false)`) at the start of every scan, so hand-edited names and marks appear on the next scan without a log line per auto-repeat.
- **Show logs** opens `Logger.CurrentLogPath` through `Process.Start` with `UseShellExecute = true`. If the file does not exist yet it shows an informational dialog with the path; a `Win32Exception` (no log-file association) becomes an error dialog instead of a crash.
- Status strip with counters, progress (n of 254) and duration.
- The form owns two disposable UI resources: its `Font` and the single `HostDetailsForm`; both are disposed in `Dispose(bool)`.

### HostDetailsModel / HostDetailsForm
- `HostDetailsModel` is pure: `Build(HostResult, HostNameEntry)` returns four fixed sections of label/value text (Identity, Reachability, Time, Identification), missing values become `-`, and `ToPlainText` produces the **Copy all** clipboard form. It also owns `IsMeasured(status)` (false for PENDING/SCANNING, the window guard), `StatusText`, `PingText`, `ConfidenceText` and the control-room marker constant. Because it has no WinForms dependency it is compiled into `tests\Verify` (U-21).
- `HostDetailsForm` is code-built: bold IP heading, gray summary line (status, System Type, ping), a scrollable stack of sections (bold title + two-column label/value grid), **Copy all** and **Close** (`CancelButton`, so Esc closes). Value labels wrap to the window width via `MaximumSize` recomputed on resize. It is modeless and owned by `MainForm` (`Show(owner)`), so it closes with the main window and never blocks the grid. It keeps its own font copy and disposes it, so closing order can never dispose a font still in use.
- The window only renders; it never touches the network, the grid, or `hostnames.json`.

### Program
- `Application.EnableVisualStyles()`. High-DPI awareness comes from `app.manifest` (PerMonitorV2); no P/Invoke needed. Use `AutoScaleMode.Dpi` on the form.
- Runtime check: read registry `HKLM\SOFTWARE\Microsoft\NET Framework Setup\NDP\v4\Full\Release`; if < 528040 (4.8), show a MessageBox and exit.
- Global handlers `Application.ThreadException` and `AppDomain.UnhandledException`: show a message, never silently die.

### Logger
- Static, thread-safe, one append-only file: `%LOCALAPPDATA%\NetTimeCheck\logs\NetTimeCheckLogs.log`. It is never truncated; no rotation is implemented. Nothing is ever written next to the exe, so the app stays a single deployable file.
- `Info` / `Warn` / `Error` prefix each line with local time and level. `Error(message, Exception)` appends the exception text; it never logs credentials.
- Every write takes a private lock, creates the folder if needed, and appends with `File.AppendAllText`. `IOException`, `UnauthorizedAccessException` and `SecurityException` are swallowed on purpose: a full or read-only disk must never break a scan.
- Logged events: app start (version, OS, .NET, timezone), scan start, stop and completion (counters, duration), single-host re-check, access-denied totals, worker failures, and UI/unhandled exceptions.

### HostNameStore
- Static, thread-safe, one file: `%LOCALAPPDATA%\NetTimeCheck\hostnames.json`. Nothing is written next to the exe.
- Format: UTF-8 without BOM, `{ "hosts": [ { "ip", "hostname", "control_room" } ] }`, sorted numerically by IP. The JSON is parsed and written by hand (a minimal private reader inside the class) because `System.Text.Json` and any package are forbidden on `net48`. `TryParse` accepts a root-level array as well, accepts `control_room` as a boolean, `"Yes"`/`"No"`, `"true"`/`"false"` or `1`, and also reads the misspelled legacy key `control_rool`; malformed JSON is a warning + ignored, never a crash. `BuildJson` produces the inverse and is pure, so the parser/formatter pair is unit-checked in `tests/Verify`. An empty name is only kept when `control_room` is set.
- Legacy `hostnames.txt` (`ip=hostname`) is migrated on the first run when `hostnames.json` is missing: the names are written as JSON immediately, so the documented path exists even before the first in-app edit. If neither file exists, an empty `hostnames.json` is created so the operator can prepare it by hand.
- `Save` writes a `.tmp` file and then `File.Replace`s the real file, so an interrupted save cannot truncate the list. `IOException`, `UnauthorizedAccessException` and `SecurityException` become a `false` return plus an error string; the caller logs it and warns the operator once. `Load(bool log)` treats a missing or unreadable file as an empty map so hostnames can never block a scan; `log: false` suppresses the per-load log line used by the per-scan reload.
- MainForm loads the map before `PrepareRows` (at startup, with logging) and again at the start of every scan (without logging), so hand-edited entries and control-room marks appear on the next scan. Entries for IPs outside the current /24 stay in the map and are preserved on save.

### CsvExporter (deferred)
CSV export is not part of this build (see `docs/REQUIREMENTS.md`, "Open questions"). The app writes only its log and the hostname list, both under `%LOCALAPPDATA%`. If CSV is reinstated: UTF-8 with BOM, CRLF, quote all fields, double inner quotes, and prefix `'` for cells starting with `=`, `+`, `-`, `@`.

## 4. Threading rules
- Only the UI thread touches controls.
- Shared counters use `Interlocked`.
- Worker threads never throw to the pool; top-level try/catch in each work item.
- On Stop: set a volatile flag, release waiting workers, do not abort threads.
- `Thread` is not `IDisposable`; its OS handle is released by the finalizer. Handle counts therefore settle after a GC rather than immediately. Measured over 100 loopback scans: 447 -> 508 -> 513 handles (the first batch warms up the thread pool, RPC cache and the always-on identification probes), threads flat; growth after warm-up is bounded, not a leak.

## 5. Performance budget
254 hosts, concurrency 64, worst case per dead host ~ 1.5 s x 2 pings + 2 s TCP/NTP = about 5 s. Four waves give a worst case of about 20 s. Typical scans with mostly live hosts finish in a few seconds.
Only hosts that answered pay the identification stage: worst case 0.7 s port sweep + 0.5 s NBSTAT + 1.5 s SMB info + 1 s ARP, and most live hosts complete much faster. Dead hosts still cost only the base pipeline. The 700 ms port sweep is shared by all core ports, not per port.

## 6. Build notes
- Project: `src\NetTimeCheck\NetTimeCheck.csproj` (SDK-style), `TargetFramework=net48`, `LangVersion=10.0`, `TreatWarningsAsErrors=true`, no `PackageReference`.
- The .NET Framework 4.8 Developer Pack provides the reference assemblies, so the compiler rejects any API newer than 4.8. (If the pack is absent the SDK may try to restore a reference-assembly package from NuGet; that works on the online dev PC but is build-time only and is not shipped.)
- Build with `build.cmd`: it runs `dotnet build -c Release -o dist`, deletes `.pdb`/`.config` side files, and prints the SHA-256. Only `dist\NetTimeCheck.exe` is deployed.
- Language features requiring runtime types absent from .NET Framework (ranges/indices, records, `init`) are not allowed even though `LangVersion` 10 would accept some of them.
- Release steps: build, compute SHA-256, record hash and version in the release notes, copy via approved media, smoke-test on a Windows 10 PC with .NET 4.8 and on Windows 11.
