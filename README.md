# NetTimeCheck

A standalone Windows GUI that checks **ping reachability** and **remote system time** (like `net time \\HOST`) for every host in a /24 subnet, default `200.200.200.1-254`, and shows clock drift against the operator PC.

Designed for **air-gapped, mission-critical networks**: read-only, no installation, no dependencies, no network traffic outside the scanned subnet.

## Features
- Scans 254 hosts in parallel; full scan typically finishes in seconds.
- Per host: `Online (n ms)` / `Offline` in one Ping column, approximate **System Type**, remote time (UTC and local), drift in seconds, status.
- **System Type (approx.)** from free evidence in every scan: ping TTL, TCP 445 and the time source. Identification probes add read-only evidence for hosts that answered: core TCP ports, MAC vendor, NetBIOS name/role, SMB server info.
- **Host details** window (double-click any cell except Hostname) shows Identity, Reachability, Time and Identification for that host: status, ping/RTT, TTL, remote times, drift, time source, confidence, evidence, MAC/vendor, open ports, detected names and the **Last status/sync check** time. Measured rows open with the values already on screen (no re-check); `PENDING` rows are scanned first. One reused modeless window, **Copy all** and **Close**.
- Windows hosts: remote time via SMB (`NetRemoteTOD`, same API as `net time`).
- Linux / network devices: remote time via NTP query (UDP 123) if the device answers.
- Color-coded results, drift threshold, auto-repeat scan, single-host re-check (double-click), clipboard copy.
- Editable **Hostname** column; names are saved between runs in `%LOCALAPPDATA%\NetTimeCheck\hostnames.json`.
- **Control room PCs** filter: show only the hosts marked as control-room PCs; those rows are marked with `*` in the Hostname column.
- **Read-only:** never changes time or settings on any device.
- Writes one append-only log at `%LOCALAPPDATA%\NetTimeCheck\logs\NetTimeCheckLogs.log`; **Show logs** opens it. No CSV export in this build (see `docs/REQUIREMENTS.md`, "Open questions").

## Requirements (operator PC)
- Windows 10 (1903+) or Windows 11 (older Windows 10 needs the .NET Framework 4.8 offline installer)
- .NET Framework 4.8 or newer (built into Windows 10 1903+ and Windows 11)
- Logged in as a domain user permitted to query remote time
- Network route to the target subnet; local firewall allows outbound ICMP, TCP 445, UDP 123, plus TCP 22/23/80/139/443/3389/9100 and UDP 137 for the identification probes.

Nothing to install. No admin rights needed. Check the runtime:
```
reg query "HKLM\SOFTWARE\Microsoft\NET Framework Setup\NDP\v4\Full" /v Release
```
`528040` or higher = 4.8 or newer.

## Target-side requirements
- Windows: firewall allows ICMP echo and File and Printer Sharing (SMB-In, TCP 445).
- Linux/devices: an NTP service answering on UDP 123 to get time; otherwise only ping is shown.
- Identification: TCP 22/23/80/139/443/3389/9100 responses, UDP 137 NetBIOS, and SMB server info are used only as identification evidence. ARP is used only for hosts on a directly attached subnet. Nothing is written to the target.

## Build (dev PC, online)
**Prerequisites (one-time):**
1. .NET 8 SDK: check with `dotnet --list-sdks`.
2. .NET Framework 4.8 Developer Pack (targeting pack): check that this folder exists:
   `C:\Program Files (x86)\Reference Assemblies\Microsoft\Framework\.NETFramework\v4.8`

Full step-by-step setup for both prerequisites is on Microsoft Learn. If either check fails, install it before building; the build stops with a clear error instead of pulling in packages.

**Build:**
```
build.cmd
```
Output: `dist\NetTimeCheck.exe` and its SHA-256 hash. Only this one file is deployed. The project targets `net48`, so the exe uses only .NET Framework 4.8 APIs and needs nothing else on the operator PC. Copy it via approved media and verify the hash:
```
powershell Get-FileHash NetTimeCheck.exe -Algorithm SHA256
```
If Windows marks the file as downloaded: `powershell Unblock-File NetTimeCheck.exe`.

**Test:** `test.cmd` runs the `tests\Verify` harness (0 failed checks = pass). UI and network checks are listed in `docs/TEST_PLAN.md`.

If operator PCs include Windows 10 older than 1903 and cannot install .NET 4.8, change `TargetFramework` to `net472` in `NetTimeCheck.csproj` and rebuild.

## Usage
1. Run `NetTimeCheck.exe`.
2. Confirm the subnet (default `200.200.200`), drift threshold (default 5 s), and optional auto-repeat interval (default 60 s; off until you enable it).
3. Click **Scan**. Click **Stop** to cancel. Double-click a row's IP, Ping, System Type or time cell to open its **Host details** window with the values already shown; a not-yet-scanned row is scanned first. Ctrl+C copies selected rows. **Show logs** opens the log.
4. Double-click a **Hostname** cell to label a host. The name is saved immediately and is still there after a restart. Double-click any other cell of a measured row to see its details; the window does not re-check the host on open.
5. Tick **Control room PCs** to show only the hosts marked in `hostnames.json`; the marker is a `*` in the Hostname column. Tick **Problems only** to hide hosts that are in sync.

### System Type (approx.)
The column is a best guess from read-only evidence, not an OS fingerprint scanner. It uses the free ping TTL (128 = Windows family, 64 = Linux/Unix or network gear, 255 = network gear), whether TCP 445 answered, and which time source replied, plus the identification probes: TCP 22, 23, 80, 139, 443, 3389, 9100, NetBIOS (UDP 137), SMB server info for 445 hosts, and the MAC vendor for on-link hosts. The extra probes run only for hosts that answered something.

| Label | Meaning |
|---|---|
| Windows | SMB plus TTL/139/3389/NetBIOS signals |
| Windows Server (DC) | SMB or NetBIOS reports a domain-controller role |
| SMB device | 445 answered, but the OS is not confirmed (often Samba or a NAS) |
| Linux/Unix | SSH, Linux TTL, or Linux-like web/NTP signals |
| Network device (Vendor) | TTL 255 or a network vendor OUI |
| Printer (Vendor) | Printer vendor OUI or port 9100 |
| NAS (Vendor) | Storage vendor OUI |
| Windows (VM) / Linux (VM) | Hypervisor OUI (VMware, Hyper-V, VirtualBox, QEMU, Xen) |
| Unknown | No distinguishing evidence |

The details window shows the confidence (low/medium/high) and the exact evidence for that host. A detected NetBIOS/SMB name is shown there as a hint only; it never overwrites the manual Hostname or `hostnames.json`.

### Hostnames and control-room marks
Hostnames and control-room marks are stored in `%LOCALAPPDATA%\NetTimeCheck\hostnames.json`. The file is the source of truth: it is loaded at startup and reloaded at the start of every scan, so you can also prepare it by hand while the app is closed:
```json
{
  "hosts": [
    { "ip": "200.200.200.1", "hostname": "core-switch", "control_room": false },
    { "ip": "200.200.200.10", "hostname": "file-server", "control_room": true }
  ]
}
```
`control_room` may also be written as `"Yes"`/`"No"`. Entries with an invalid IP, or an empty name without `control_room`, are skipped; a repeated IP keeps the last line. The app rewrites the file after every hostname edit (UTF-8 without BOM, sorted by IP); a failed save shows one warning with the path. On the first run it creates the file when missing, and if the older `hostnames.txt` is present it migrates those names into `hostnames.json` immediately. Nothing is written next to the exe.

### Logs
Every run appends to the single file `%LOCALAPPDATA%\NetTimeCheck\logs\NetTimeCheckLogs.log`; it is never truncated. It records app start, scan start/stop/complete with counters and duration, single-host re-checks, access-denied totals, and unexpected errors. It never records credentials, and nothing is written next to the exe.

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
- [`CONTRIBUTING.md`](CONTRIBUTING.md) - build, test and contribution rules
- [`CHANGELOG.md`](CHANGELOG.md) - released changes
- [`LICENSE`](LICENSE) - proprietary notice
- `AGENTS.md` - instructions for coding agents
- `docs/REQUIREMENTS.md` - requirements specification
- `docs/ARCHITECTURE.md` - design and technical details
- `docs/TEST_PLAN.md` - verification checklist
