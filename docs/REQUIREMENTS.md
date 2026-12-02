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
| FR-03 | M | For each host probe TCP 445 (2000 ms timeout). Open = classify as **Windows**; closed/filtered = **Other**. |
| FR-04 | M | For Windows hosts retrieve remote time with `NetRemoteTOD` (`netapi32.dll`). Return UTC time and the host's timezone offset. Hard timeout 5 s. |
| FR-05 | M | For Other hosts that did not answer SMB, send an NTP v3 client request to UDP 123 (2000 ms timeout). If answered, use the transmit timestamp as the remote time. |
| FR-06 | M | Compute drift in seconds = remote UTC - local UTC, corrected by half the measured round trip. Show with sign (+ = remote ahead). |
| FR-07 | M | Display results in a grid with columns: IP, Ping, RTT (ms), Type, Remote Time (local), Remote Time (UTC), Drift (s), Status, Message, Last Checked. |
| FR-08 | M | Grid has 254 pre-created rows (one per host) updated live as each host completes. Sort by clicking any column header. |
| FR-09 | M | Status values and colors: OK (green), DRIFT (amber), PING ONLY (grey), ACCESS DENIED (orange), UNREACHABLE (red), ERROR (red), PENDING/SCANNING (white). |
| FR-10 | M | Drift threshold in seconds (default 5, range 0-3600). Drift above threshold gives status DRIFT. |
| FR-11 | M | Buttons: **Scan**, **Stop**, **Show logs**. Stop cancels pending work within 3 s. (Export CSV deferred; see "Open questions".) |
| FR-12 | M | Show operator PC local time, UTC, and timezone in the header, updated every second. |
| FR-13 | M | Status bar: total / alive / OK / drift / ping only / unreachable counts, scan duration, and progress (n of 254). |
| FR-14 | S | Auto-repeat option: re-scan every N seconds (min 10, default off). |
| FR-15 | — | **Removed** (operator decision 2026-12-02): reverse DNS hostname lookup. The grid and the model no longer carry a hostname. |
| FR-16 | — | **Deferred** (operator decision 2026-12-02): Export CSV (UTF-8 with BOM) via Save dialog; all grid columns plus scan timestamp. |
| FR-17 | S | Filter box / checkbox: "show problems only" (anything not OK). |
| FR-18 | C | Double-click a row to re-check only that host. |
| FR-19 | C | Copy selected rows to clipboard (tab-separated). |
| FR-20 | M | **Show logs** button opens today's log file in the default text editor. If no log exists yet, explain where it will be written. |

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
| NFR-04 | M | Full scan of 254 hosts, of which 20% are dead, completes in under 30 s with concurrency 64. |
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
| SEC-04 | M | No telemetry and no files written next to the exe. The only file the app writes is its own daily log under `%LOCALAPPDATA%\NetTimeCheck\logs`; it contains no credentials. |
| SEC-05 | — | **Deferred** with FR-16: CSV cell sanitizing against formula injection. |
| SEC-06 | S | Concurrency capped (default 64, max 128) to avoid flooding the network. |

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

## 9. Open questions (agent: append decisions here)
- Should .255 be scanned? **Decision:** no, .1-.254 only.
- Show local timezone abbreviation of remote hosts? **Decision:** show UTC offset (e.g. UTC+05:30).
- Reverse DNS hostname lookup? **Decision (2026-12-02):** removed at the operator's request. It was opt-in because a PTR lookup can leave the scanned /24 (it asks the configured DNS server), which would break NFR-03; the feature is gone rather than kept disabled.
- NTP has no timezone field. **Decision:** "Remote Time (local)" stays blank for hosts whose time came from NTP; the UTC column is always filled.
- Remote time resolution from `NetRemoteTOD` is one second, so a correct host can show +/-1 s drift. **Decision:** accepted; the default threshold is 5 s.
- CSV export? **Decision (2026-12-02):** deferred at the operator's request; this build writes only its own log. If it is reinstated, FR-16, SEC-05, AC-7 and TEST_PLAN U-06/F-16 apply again: UTF-8 with BOM, CRLF, quote all fields, double inner quotes, and prefix cells starting with `= + - @` with `'`.
