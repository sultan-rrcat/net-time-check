# NetTimeCheck - Requirements Specification

Priority: **M** = Must, **S** = Should, **C** = Could.

## 1. Purpose and context
Operators of an air-gapped, mission-critical LAN need a fast way to confirm which systems are alive and whether their clocks agree. Existing tools (`ping`, `net time`) are manual, one host at a time, and do not work for non-Windows devices.

## 2. Environment
| Item | Value |
|---|---|
| Target subnet | `200.200.200.0/24`, hosts .1-.254 (.0 network and .255 broadcast excluded) |
| Number of hosts | up to 254 |
| Targets | Windows 7/10/11, Windows Server, Linux-based network devices |
| Operator PC | Windows 10/11 |
| Network | Fully air-gapped |
| Authentication | Current Windows logon (domain); no credentials entered in the tool |
| Distribution | Single `.exe` carried on physical media |
| Dev toolchain | .NET 8 SDK + .NET Framework 4.8 Developer Pack; SDK-style project targeting `net48`, C# 10, WinForms |

## 3. Functional requirements
| ID | Pri | Requirement |
|---|---|---|
| FR-01 | M | Scan every host `x.x.x.1` to `x.x.x.254` of a configurable /24. Default `200.200.200`. |
| FR-02 | M | For each host send ICMP echo (2 attempts, 1500 ms timeout each); record reachable yes/no and best RTT in ms. |
| FR-03 | M | For each host probe TCP 445 (2000 ms timeout). Open/closed selects the time source (NetRemoteTOD vs NTP) and is evidence for the approximate System Type; an open 445 alone is not labelled Windows. |
| FR-04 | M | For Windows hosts retrieve remote time with `NetRemoteTOD` (`netapi32.dll`). Return UTC time and the host's timezone offset. Hard timeout 5 s. |
| FR-05 | M | For Other hosts that did not answer SMB, send an NTP v3 client request to UDP 123 (2000 ms timeout). If answered, use the transmit timestamp as the remote time. |
| FR-06 | M | Compute drift in seconds = remote UTC - local UTC, corrected by half the measured round trip. Show with sign (+ = remote ahead). |
| FR-07 | M | Display results in a grid with columns: IP, Ping, Hostname, System Type (approx.), Remote Time (local), Remote Time (UTC), Drift (s), Status, Message, Last Checked. The Ping column merges reachability and RTT: `Online (n ms)` or `Offline`; blank until measured. |
| FR-08 | M | Grid has 254 pre-created rows (one per host) updated live as each host completes. Sort by clicking any column header. |
| FR-09 | M | Status values and light colors: OK (green), DRIFT (red), PING ONLY / ACCESS DENIED / ERROR (yellow), UNREACHABLE (grey), PENDING/SCANNING (white). Rule: online + on time = green; online + out of sync = red; online + no time source = yellow; offline = grey. |
| FR-10 | M | Drift threshold in seconds (default 5, range 0-3600). Drift above threshold gives status DRIFT. |
| FR-11 | M | Buttons: **Scan**, **Stop**, **Show logs**. Stop cancels pending work within 3 s. (Export CSV deferred; see "Open questions".) |
| FR-12 | M | Show operator PC local time, UTC, and timezone in the header, updated every second. |
| FR-13 | M | Status bar: total / alive / OK / drift / ping only / unreachable counts, scan duration, and progress (n of 254). |
| FR-14 | S | Auto-repeat option: re-scan every N seconds (min 10, default off). |
| FR-15 | — | **Removed** (operator decision 2026-12-02): reverse DNS hostname lookup. The Hostname column is operator-entered only (FR-21); nothing is resolved on the network. |
| FR-16 | — | **Deferred** (operator decision 2026-12-02): Export CSV (UTF-8 with BOM) via Save dialog; all grid columns plus scan timestamp. |
| FR-17 | S | Filter box / checkbox: "show problems only" (anything not OK). |
| FR-18 | C | Double-click a row to re-check only that host. |
| FR-19 | C | Copy selected rows to clipboard (tab-separated). |
| FR-20 | M | **Show logs** button opens today's log file in the default text editor. If no log exists yet, explain where it will be written. |
| FR-21 | M | Hostname column is editable (double-click the cell). Each edit is saved immediately to `%LOCALAPPDATA%\NetTimeCheck\hostnames.txt`, one `ip=hostname` line per host. The file is the source of truth: it is loaded at startup and repopulates the grid, and hand-edited entries take effect on the next run. Blank lines and `#` comments are ignored; an invalid IP or empty name is skipped; a repeated IP keeps the last line. |
| FR-22 | M | Show an approximate **System Type (approx.)** from free evidence in every scan (ping TTL, TCP 445, time source). **Deep identify** (checkbox, off by default, not persisted) additionally probes TCP 22, 23, 80, 139, 443, 3389, 9100, UDP 137 (NetBIOS NBSTAT), SMB server info (`NetServerGetInfo`), and the on-link MAC OUI. The classifier returns a label, confidence and evidence. Labels: Windows, Windows Server (DC), SMB device, Linux/Unix, Network device (Vendor), Printer (Vendor), NAS (Vendor), Windows (VM), Linux (VM), Unknown. Extra probes run only for hosts that answered something. |
| FR-23 | M | A details panel under the grid shows the selected host's System Type, confidence, evidence, MAC/vendor, open ports, detected NetBIOS/SMB name and roles, and time source. Detected names are display-only: they never overwrite the manual Hostname column or `hostnames.txt`. |

## 4. Status decision logic
```
ping reply?   tcp445 open?   result
no            no             -> try NTP; if none -> UNREACHABLE (ICMP blocked hosts with NTP still show time)
no            yes            -> NetRemoteTOD (host blocks ICMP but is a Windows box)
yes           yes            -> NetRemoteTOD -> OK/DRIFT; error 5 -> ACCESS DENIED; other error -> ERROR
yes           no             -> NTP; answer -> OK/DRIFT; none -> PING ONLY
```

## 5. Non-functional requirements
| ID | Pri | Requirement |
|---|---|---|
| NFR-01 | M | Single file `NetTimeCheck.exe`, under 1 MB, no installer, no admin rights. |
| NFR-02 | M | Runs on Windows 10 (1903+) and 11 with only the OS-included .NET Framework 4.8. |
| NFR-03 | M | Zero external dependencies; no network access outside the scanned /24. |
| NFR-04 | M | Full scan of 254 hosts, of which 20% are dead, completes in under 30 s with concurrency 64 when Deep identify is off. Deep identify adds bounded probes only for hosts that answered: a 700 ms shared TCP sweep, 500 ms NBSTAT, 1.5 s SMB info, 1 s ARP. |
| NFR-05 | M | UI never freezes; all I/O off the UI thread. |
| NFR-06 | M | A host failure (timeout, exception) affects only that row. |
| NFR-07 | M | Memory under 100 MB; no thread/handle leaks across repeated scans (test 50 consecutive scans). |
| NFR-08 | S | Window resizable, minimum 1000x600, grid fills the window, readable at 100-150% DPI scaling. |
| NFR-09 | S | Window title shows version `NetTimeCheck vX.Y.Z`. |

## 6. Security requirements
| ID | Pri | Requirement |
|---|---|---|
| SEC-01 | M | Strictly read-only toward all remote hosts. |
| SEC-02 | M | Uses the current user's Windows token; never stores or prompts for credentials. |
| SEC-03 | M | Subnet input validated; scanning restricted to one /24 at a time. |
| SEC-04 | M | No telemetry and no files written next to the exe. The app writes only its own daily log under `%LOCALAPPDATA%\NetTimeCheck\logs` and the operator hostname list at `%LOCALAPPDATA%\NetTimeCheck\hostnames.txt` (replaced atomically through a temporary file in the same folder); neither contains credentials. |
| SEC-05 | — | **Deferred** with FR-16: CSV cell sanitizing against formula injection. |
| SEC-06 | S | Concurrency capped (default 64, max 128) to avoid flooding the network. |
| SEC-07 | M | Deep identify uses only the documented read-only probes inside the /24: ICMP, TCP 22/23/80/139/443/445/3389/9100, UDP 123/137, and on-link ARP. No SNMP, no community strings, no reverse DNS, no nmap or raw sockets, no writes to remote hosts. |

## 7. Out of scope
Setting or syncing time; SNMP; WMI/WinRM; multi-subnet or CIDR larger than /24; IPv6; alerts/email; persistent history or database; remote command execution.

## 8. Acceptance criteria
- AC-1: Windows host with correct clock shows OK with drift within +/-2 s.
- AC-2: Host with clock deliberately 30 s off shows DRIFT with about 30 s drift.
- AC-3: Powered-off IP shows UNREACHABLE and does not slow the rest of the scan beyond timeouts.
- AC-4: Linux device with ntpd shows OK/DRIFT; without NTP shows PING ONLY.
- AC-5: Windows host with firewall blocking 445 shows PING ONLY, not ERROR.
- AC-6: Stop button halts the scan within 3 s and leaves completed rows intact.
- AC-7: Deferred with FR-16; this build has no CSV export.
- AC-8: **Show logs** opens the current daily log; the log lives under `%LOCALAPPDATA%`, never next to the exe.
- AC-9: A hostname typed into the grid is still shown after closing and restarting the app; a hand-edited `hostnames.txt` repopulates the grid at startup.
- AC-10: A Windows host with SMB, TTL 128 and RDP/139 shows `Windows` (medium/high confidence), a Linux host with SSH shows `Linux/Unix`, and an offline host shows `Unknown`.
- AC-11: Deep identify is off at every start; when off, the extra probes are not sent. When on, a responsive host shows MAC/vendor, open ports and any detected NetBIOS/SMB name in the details panel, and the manual Hostname is unchanged.

## 9. Open questions (agent: append decisions here)
- Should .255 be scanned? **Decision:** no, .1-.254 only.
- Show local timezone abbreviation of remote hosts? **Decision:** show UTC offset (e.g. UTC+05:30).
- Reverse DNS hostname lookup? **Decision (2026-12-02):** removed at the operator's request. It was opt-in because a PTR lookup can leave the scanned /24 (it asks the configured DNS server), which would break NFR-03; the feature is gone rather than kept disabled.
- Hostname persistence? **Decision (2026-12-08):** operator-entered names live in `%LOCALAPPDATA%\NetTimeCheck\hostnames.txt` (`ip=hostname`, UTF-8 without BOM, `#` comments allowed). The file is the source of truth, loaded at startup and rewritten atomically after every edit. It is not stored next to the exe because the exe may be on read-only media and the app must stay a single deployable file.
- NTP has no timezone field. **Decision:** "Remote Time (local)" stays blank for hosts whose time came from NTP; the UTC column is always filled.
- Remote time resolution from `NetRemoteTOD` is one second, so a correct host can show +/-1 s drift. **Decision:** accepted; the default threshold is 5 s.
- System Type classification? **Decision (2026-12-08):** approximate by design. Free TTL from the existing ping, TCP 445 and the time source are always used. **Deep identify** is a checkbox, off by default and not persisted (off again at each start), that adds the core read-only port sweep, NBSTAT, SMB server info and on-link MAC OUI. Details go in a panel under the grid, not in extra columns. SMB alone is reported as `SMB device`, not `Windows`.
- Vendor table? **Decision (2026-12-08):** a curated ~150-prefix OUI table embedded in `src/OuiVendorTable.cs` (VM, network, printer, storage and common PC vendors). The full IEEE registry is not embedded because of size and licensing. A hit identifies the adapter vendor, not proof of the system vendor.
- Detected NetBIOS/SMB names? **Decision (2026-12-08):** display-only in the details panel. They never auto-fill the Hostname column or modify `hostnames.txt`; the manual file stays the source of truth.
- SNMP / `net view` / nmap? **Decision:** not used. SNMP needs a community string (a credential), `net view` depends on the often-disabled Computer Browser service, and nmap/raw sockets need admin rights. `NetServerGetInfo` and NBSTAT give the useful read-only subset.
- CSV export? **Decision (2026-12-02):** deferred at the operator's request; this build writes only its own log and the hostname list. If it is reinstated, FR-16, SEC-05, AC-7 and TEST_PLAN U-06/F-16 apply again: UTF-8 with BOM, CRLF, quote all fields, double inner quotes, and prefix cells starting with `= + - @` with `'`.
