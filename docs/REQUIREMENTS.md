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
| FR-14 | S | Auto-repeat option: re-scan every N seconds (min 10, default 60, off until enabled). |
| FR-15 | — | **Removed** (operator decision 2026-12-02): reverse DNS hostname lookup. The Hostname column is operator-entered only (FR-21); nothing is resolved on the network. |
| FR-16 | — | **Deferred** (operator decision 2026-12-02): Export CSV (UTF-8 with BOM) via Save dialog; all grid columns plus scan timestamp. |
| FR-17 | S | Filter box / checkbox: "show problems only" (anything not OK). |
| FR-18 | S | Double-click a non-Hostname cell of a measured row to open the **Host details** window (FR-23) with the values already shown, without contacting the host again. A `PENDING` row starts a single-host scan and opens the window as soon as that result arrives. |
| FR-19 | C | Copy selected rows to clipboard (tab-separated). |
| FR-20 | M | **Show logs** button opens the log file in the default text editor. If no log exists yet, explain where it will be written. |
| FR-21 | M | Hostname column is editable (double-click the cell). Each edit is saved immediately to `%LOCALAPPDATA%\NetTimeCheck\hostnames.json` (JSON: `hosts` array of `ip`, `hostname`, `control_room`). The file is the source of truth: it is loaded at startup and reloaded at the start of every scan, and hand-edited entries take effect on the next scan. An invalid IP or an empty name without `control_room` is skipped; a repeated IP keeps the last line. The file is created on the first run when missing; if the older `hostnames.txt` exists, its names are migrated into `hostnames.json` immediately. |
| FR-22 | M | Show an approximate **System Type (approx.)** from evidence in every scan (ping TTL, TCP 445, time source). For hosts that answered, additionally probe TCP 22, 23, 80, 139, 443, 3389, 9100, UDP 137 (NetBIOS NBSTAT), SMB server info (`NetServerGetInfo`), and the on-link MAC OUI. The classifier returns a label, confidence and evidence. Labels: Windows, Windows Server (DC), SMB device, Linux/Unix, Network device (Vendor), Printer (Vendor), NAS (Vendor), Windows (VM), Linux (VM), Unknown. Extra probes run only for hosts that answered something; dead hosts skip them. |
| FR-23 | M | Double-clicking a measured row opens a modeless **Host details** window with four fixed sections: **Identity** (IP, hostname, control-room mark, status), **Reachability** (ping/RTT, TTL, last status/sync check), **Time** (remote local, remote UTC, drift, time source) and **Identification** (System Type, confidence, evidence, MAC/vendor, open ports, detected NetBIOS/SMB name and roles). The window shows the stored result and never triggers a scan or a time query by itself; a later scan of that host refreshes it. One window instance is reused and it has **Copy all** and **Close**. It is never opened for a `PENDING`/`SCANNING` row; a `PENDING` row gets a single-host scan and the window opens when the result arrives. Detected names are display-only: they never overwrite the manual Hostname column or `hostnames.json`. |
| FR-24 | M | **Control room PCs** checkbox filters the grid to hosts whose `control_room` mark is set in `hostnames.json`. Marked rows show a `*` before the Hostname even when the filter is off. The filter combines with **Problems only** (both must pass). Marking is file-edit only; there is no in-app toggle. |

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
| NFR-04 | M | Full scan of 254 hosts, of which 20% are dead, completes in under 30 s with concurrency 64. Identification adds bounded probes only for hosts that answered: a 700 ms shared TCP sweep, 500 ms NBSTAT, 1.5 s SMB info, 1 s ARP. |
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
| SEC-04 | M | No telemetry and no files written next to the exe. The app writes only its own append-only log at `%LOCALAPPDATA%\NetTimeCheck\logs\NetTimeCheckLogs.log` and the operator hostname list at `%LOCALAPPDATA%\NetTimeCheck\hostnames.json` (replaced atomically through a temporary file in the same folder); neither contains credentials. |
| SEC-05 | — | **Deferred** with FR-16: CSV cell sanitizing against formula injection. |
| SEC-06 | S | Concurrency capped (default 64, max 128) to avoid flooding the network. |
| SEC-07 | M | The identification probes use only the documented read-only probes inside the /24: ICMP, TCP 22/23/80/139/443/445/3389/9100, UDP 123/137, and on-link ARP. No SNMP, no community strings, no reverse DNS, no nmap or raw sockets, no writes to remote hosts. |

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
- AC-8: **Show logs** opens the single log file; the log lives under `%LOCALAPPDATA%`, never next to the exe, and is appended to, never truncated.
- AC-9: A hostname typed into the grid is still shown after closing and restarting the app; a hand-edited `hostnames.json` repopulates the grid at startup and at the start of every scan.
- AC-10: A Windows host with SMB, TTL 128 and RDP/139 shows `Windows` (medium/high confidence), a Linux host with SSH shows `Linux/Unix`, and an offline host shows `Unknown`.
- AC-11: Double-clicking a measured host opens the **Host details** window with its status, ping/TTL, remote times, drift, time source, MAC/vendor, open ports and any detected NetBIOS/SMB name, plus the **Last status/sync check** time; the manual Hostname is unchanged and no new network call is made. A `PENDING` row gets a single-host scan and the window then opens with that result.
- AC-12: With `control_room: true` in `hostnames.json`, the row shows a `*` before the Hostname, and ticking **Control room PCs** hides every other row. Clearing the mark and rescanning removes the `*`.

## 9. Open questions (agent: append decisions here)
- Should .255 be scanned? **Decision:** no, .1-.254 only.
- Show local timezone abbreviation of remote hosts? **Decision:** show UTC offset (e.g. UTC+05:30).
- Reverse DNS hostname lookup? **Decision (2026-12-02):** removed at the operator's request. It was opt-in because a PTR lookup can leave the scanned /24 (it asks the configured DNS server), which would break NFR-03; the feature is gone rather than kept disabled.
- Hostname persistence? **Decision (2026-12-08):** operator-entered names and control-room marks live in `%LOCALAPPDATA%\NetTimeCheck\hostnames.json` (JSON `hosts` array of `ip`, `hostname`, `control_room`, UTF-8 without BOM). The file is the source of truth, loaded at startup and reloaded at the start of every scan, and rewritten atomically after every edit. It is created on the first run when missing, and the older `hostnames.txt` is migrated into it immediately. It is not stored next to the exe because the exe may be on read-only media and the app must stay a single deployable file.
- NTP has no timezone field. **Decision:** "Remote Time (local)" stays blank for hosts whose time came from NTP; the UTC column is always filled.
- Remote time resolution from `NetRemoteTOD` is one second, so a correct host can show +/-1 s drift. **Decision:** accepted; the default threshold is 5 s.
- System Type classification? **Decision (2026-12-08):** approximate by design. Free TTL from the existing ping, TCP 445 and the time source are always used, and the identification probes (core port sweep, NBSTAT, SMB server info, on-link MAC OUI) always run for hosts that answered; a dead host skips them. The operator found the extra probes fast enough, so there is no toggle. Details go in the details window, not in extra columns. SMB alone is reported as `SMB device`, not `Windows`.
- Vendor table? **Decision (2026-12-08):** a curated ~150-prefix OUI table embedded in `src/NetTimeCheck/Identification/OuiVendorTable.cs` (VM, network, printer, storage and common PC vendors). The full IEEE registry is not embedded because of size and licensing. A hit identifies the adapter vendor, not proof of the system vendor.
- Detected NetBIOS/SMB names? **Decision (2026-12-08):** display-only in the details window. They never auto-fill the Hostname column or modify `hostnames.json`; the manual file stays the source of truth.
- Control-room PC marks? **Decision (2026-12-08):** a `control_room` flag per host in `hostnames.json`, edited by hand (no in-app toggle). The **Control room PCs** checkbox filters the grid to those rows, marked with `*` in the Hostname column. A separate `controlroom.txt` and an inline ` [control]` suffix were both rejected: one file keeps the host list in one place, and JSON gives the flag an explicit type.
- Log file? **Decision (2026-12-08):** one append-only file `%LOCALAPPDATA%\NetTimeCheck\logs\NetTimeCheckLogs.log` instead of one dated file per day, at the operator's request. It is never truncated; no rotation is implemented, so very long-lived installs grow the file.
- SNMP / `net view` / nmap? **Decision:** not used. SNMP needs a community string (a credential), `net view` depends on the often-disabled Computer Browser service, and nmap/raw sockets need admin rights. `NetServerGetInfo` and NBSTAT give the useful read-only subset.
- CSV export? **Decision (2026-12-02):** deferred at the operator's request; this build writes only its own log and the hostname list. If it is reinstated, FR-16, SEC-05, AC-7 and TEST_PLAN U-06/F-16 apply again: UTF-8 with BOM, CRLF, quote all fields, double inner quotes, and prefix cells starting with `= + - @` with `'`.
- Details on screen? **Decision (2026-12-14):** the fixed-height details panel under the grid was removed at the operator's request and replaced by the **Host details** window (FR-23) opened with a row double-click. It is modeless and reused (one instance, no window farm). Double-click is read-only: a measured row shows the stored values immediately, with no re-check and no `SCANNING` flash, so the **Last status/sync check** line tells the operator how fresh the data is. A `PENDING` row has nothing to show, so its double-click starts the single-host scan and the window opens with the first result. The Hostname cell keeps double-click-to-edit; the window opens from the other cells. Typography is 10 pt Segoe UI (12 pt was tried and pushed the remote-time columns out of the grid), with grid row/header/status heights derived from the font instead of fixed pixels.
