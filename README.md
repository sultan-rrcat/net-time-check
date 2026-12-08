# NetTimeCheck

A standalone Windows GUI that checks **ping reachability** and **remote system time** (like `net time \\HOST`) for every host in a /24 subnet, default `200.200.200.1-254`, and shows clock drift against the operator PC.

Designed for **air-gapped, mission-critical networks**: read-only, no installation, no dependencies, no network traffic outside the scanned subnet.

**New to .NET?** Start with [`docs/LEARNING.md`](docs/LEARNING.md). It explains the toolchain, the build loop, and the C# in this repo from zero.

## Features
- Scans 254 hosts in parallel; full scan typically finishes in seconds.
- Per host: `Online (n ms)` / `Offline` in one Ping column, approximate **System Type**, remote time (UTC and local), drift in seconds, status.
- **System Type (approx.)** from free evidence in every scan: ping TTL, TCP 445 and the time source. Turn on **Deep identify** for extra read-only evidence: core TCP ports, MAC vendor, NetBIOS name/role, SMB server info.
- **Selected host details** panel under the grid shows the confidence, evidence, MAC/vendor, open ports, detected names and time source for the selected row.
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
- Network route to the target subnet; local firewall allows outbound ICMP, TCP 445, UDP 123 (and, if you use Deep identify, TCP 22/23/80/139/443/3389/9100 and UDP 137).

Nothing to install. No admin rights needed. Check the runtime:
```
reg query "HKLM\SOFTWARE\Microsoft\NET Framework Setup\NDP\v4\Full" /v Release
```
`528040` or higher = 4.8 or newer.

## Target-side requirements
- Windows: firewall allows ICMP echo and File and Printer Sharing (SMB-In, TCP 445).
- Linux/devices: an NTP service answering on UDP 123 to get time; otherwise only ping is shown.
- Deep identify (optional): TCP 22/23/80/139/443/3389/9100 responses, UDP 137 NetBIOS, and SMB server info are used only as identification evidence. ARP is used only for hosts on a directly attached subnet. Nothing is written to the target.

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
3. Leave **Deep identify** off for the fastest scan, or turn it on to add the identification probes described below. The setting starts off at every launch.
4. Click **Scan**. Click **Stop** to cancel. Double-click a row to re-check one host; Ctrl+C copies selected rows. **Show logs** opens today's log.
5. Double-click a **Hostname** cell to label a host. The name is saved immediately and is still there after a restart. Select any row to see the evidence for its System Type in the panel under the grid.

### System Type (approx.)
The column is a best guess from read-only evidence, not an OS fingerprint scanner. With Deep identify off it uses only the free ping TTL (128 = Windows family, 64 = Linux/Unix or network gear, 255 = network gear), whether TCP 445 answered, and which time source replied. With Deep identify on it also checks TCP 22, 23, 80, 139, 443, 3389, 9100, asks NetBIOS (UDP 137), reads SMB server info for 445 hosts, and looks up the MAC vendor for on-link hosts. The extra probes run only for hosts that answered something.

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

The details panel shows the confidence (low/medium/high) and the exact evidence for the selected row. A detected NetBIOS/SMB name is shown there as a hint only; it never overwrites the manual Hostname or `hostnames.txt`.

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
