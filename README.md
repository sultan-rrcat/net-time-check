# NetTimeCheck

A standalone Windows GUI that checks **ping reachability** and **remote system time** (like `net time \\HOST`) for every host in a /24 subnet, default `200.200.200.1-254`, and shows clock drift against the operator PC.

Designed for **air-gapped, mission-critical networks**: read-only, no installation, no dependencies, no network traffic outside the scanned subnet.

**New to .NET?** Start with [`docs/LEARNING.md`](docs/LEARNING.md). It explains the toolchain, the build loop, and the C# in this repo from zero.

## Features
- Scans 254 hosts in parallel; full scan typically finishes in seconds.
- Per host: `Online (n ms)` / `Offline` in one Ping column, device type (Windows / Other), remote time (UTC and local), drift in seconds, status.
- Windows hosts: remote time via SMB (`NetRemoteTOD`, same API as `net time`).
- Linux / network devices: remote time via NTP query (UDP 123) if the device answers.
- Color-coded results, drift threshold, auto-repeat scan, single-host re-check (double-click), clipboard copy.
- Editable **Hostname** column; names are saved between runs in `%LOCALAPPDATA%\NetTimeCheck\hostnames.txt`.
- **Read-only:** never changes time or settings on any device.
- Writes a daily log under `%LOCALAPPDATA%\NetTimeCheck\logs`; **Show logs** opens it. No CSV export in this build (see `docs/REQUIREMENTS.md`, "Open questions").

## Requirements (operator PC)
- Windows 10 (1903+) or Windows 11 (older Windows 10 needs the .NET Framework 4.8 offline installer)
- .NET Framework 4.8 or newer (built into Windows 10 1903+ and Windows 11)
- Logged in as a domain user permitted to query remote time
- Network route to the target subnet; local firewall allows outbound ICMP, TCP 445, UDP 123

Nothing to install. No admin rights needed. Check the runtime:
```
reg query "HKLM\SOFTWARE\Microsoft\NET Framework Setup\NDP\v4\Full" /v Release
```
`528040` or higher = 4.8 or newer.

## Target-side requirements
- Windows: firewall allows ICMP echo and File and Printer Sharing (SMB-In, TCP 445).
- Linux/devices: an NTP service answering on UDP 123 to get time; otherwise only ping is shown.

## Build (dev PC, online)
**Prerequisites (one-time):**
1. .NET 8 SDK: check with `dotnet --list-sdks`.
2. .NET Framework 4.8 Developer Pack (targeting pack): check that this folder exists:
   `C:\Program Files (x86)\Reference Assemblies\Microsoft\Framework\.NETFramework\v4.8`

Full step-by-step setup, including installing both, is in [`docs/LEARNING.md`](docs/LEARNING.md).

**Build:**
```
build.cmd
```
Output: `dist\NetTimeCheck.exe` and its SHA-256 hash. Only this one file is deployed. The project targets `net48`, so the exe uses only .NET Framework 4.8 APIs and needs nothing else on the operator PC. Copy it via approved media and verify the hash:
```
powershell Get-FileHash NetTimeCheck.exe -Algorithm SHA256
```
If Windows marks the file as downloaded: `powershell Unblock-File NetTimeCheck.exe`.

If operator PCs include Windows 10 older than 1903 and cannot install .NET 4.8, change `TargetFramework` to `net472` in `NetTimeCheck.csproj` and rebuild.

## Usage
1. Run `NetTimeCheck.exe`.
2. Confirm the subnet (default `200.200.200`), drift threshold (default 5 s), and optional auto-repeat interval.
3. Click **Scan**. Click **Stop** to cancel. Double-click a row to re-check one host; Ctrl+C copies selected rows. **Show logs** opens today's log.
4. Double-click a **Hostname** cell to label a host. The name is saved immediately and is still there after a restart.

### Hostnames
Hostnames are stored in `%LOCALAPPDATA%\NetTimeCheck\hostnames.txt`, one `ip=hostname` line per host. The file is the source of truth: it is loaded at startup, so you can also prepare it by hand before launching the app:
```
# NetTimeCheck hostnames. One per line: ip=hostname. Lines starting with # are ignored.
200.200.200.1=core-switch
200.200.200.10=file-server
```
Blank lines and `#` comments are ignored, invalid IPs and empty names are skipped, and a repeated IP keeps the last line. The app rewrites the file after every edit (UTF-8 without BOM, sorted by IP); a failed save shows one warning with the path. Nothing is written next to the exe.

### Logs
Each run appends to `%LOCALAPPDATA%\NetTimeCheck\logs\log-yyyy-MM-dd.txt` (one file per day). It records app start, scan start/stop/complete with counters and duration, single-host re-checks, access-denied totals, and unexpected errors. It never records credentials, and nothing is written next to the exe.

### Status meanings
| Status | Color | Meaning |
|---|---|---|
| OK | Light green | Online, time retrieved, drift within threshold |
| DRIFT | Light red | Online, time retrieved, drift above threshold |
| PING ONLY | Light yellow | Online, but no time source answered |
| ACCESS DENIED | Light yellow | Online, but the current user is not allowed to read the time |
| UNREACHABLE | Light grey | Offline: no ping reply and no open service |
| ERROR | Light yellow | Online, but the time query failed (details in the Message column) |

## Accuracy
`NetRemoteTOD` has 1-second resolution; NTP is more precise. Drift is `remote UTC - local UTC` with a half round-trip correction. Suitable for spotting drift, not for precision timing.

## Documentation
- [`docs/LEARNING.md`](docs/LEARNING.md) - guided tour for developers new to .NET
- `AGENTS.md` - instructions for coding agents
- `docs/REQUIREMENTS.md` - requirements specification
- `docs/ARCHITECTURE.md` - design and technical details
- `docs/TEST_PLAN.md` - verification checklist
