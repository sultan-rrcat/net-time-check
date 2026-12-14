# NetTimeCheck - Test Plan

Run on a lab VLAN or a small slice of the range before the production subnet. Record results in the Result column (PASS/FAIL, date, tester).

## 1. Unit-level checks (pure logic)
Run locally with `test.cmd` (or `dotnet run -c Release --project tests\Verify`); exit code 0 and "0 failed" = all passed. The harness compiles the app's real source files, it does not copy them.

| ID | Check | Expected | Result |
|---|---|---|---|
| U-01 | IP list generation for `200.200.200` | 254 addresses, .1 to .254 | PASS 2026-12-02 (tests/Verify) |
| U-02 | Subnet validation: `200.200.200`, `200.200.200.0`, `300.1.1`, `abc`, empty, `1.2.3.4.5`, `1.2.3.4/24` | first two accepted, rest rejected | PASS 2026-12-02 (tests/Verify) |
| U-03 | NTP packet build | 48 bytes, byte0 = 0x1B | PASS 2026-12-02 (tests/Verify) |
| U-04 | NTP parse of a known response | correct UTC within 1 ms | PASS 2026-12-02 (tests/Verify; also rejects short, wrong-mode, stratum 0/16) |
| U-05 | DriftMath: remote 10 s ahead, rtt 200 ms | drift about +10.0 s | PASS 2026-12-02 (tests/Verify) |
| U-06 | CSV escaping of `a,"b"` and `=1+1` | quoted, quotes doubled, formula prefixed | N/A (deferred with FR-16) |
| U-07 | Numeric IP sort | .2 before .10 | PASS 2026-12-08 (tests/Verify, U-09 output sorted) |
| U-08 | `Logger.CurrentLogPath` | under `%LOCALAPPDATA%\NetTimeCheck\logs`, not next to the exe, single `NetTimeCheckLogs.log` | PASS 2026-12-08 (tests/Verify) |
| U-09 | Hostname JSON parse/format: `ip`/`hostname`/`control_room`, `"Yes"`/`true` marks, empty name with mark, invalid IP, missing key, malformed JSON, legacy `ip=hostname` lines | valid hosts kept, invalid skipped, output sorted numerically, `.007` normalized, quotes/backslashes round-trip, bad JSON rejected | PASS 2026-12-08 (tests/Verify) |
| U-10 | `HostNameStore.FilePath` | `%LOCALAPPDATA%\NetTimeCheck\hostnames.json`, not next to the exe | PASS 2026-12-08 (tests/Verify) |
| U-11 | TTL bucketing: 64, 63, 128, 127, 255, 129, none | 64, 64, 128, 128, 255, 255, 0 | PASS 2026-12-08 (tests/Verify) |
| U-12 | OUI lookup: VMware, Synology, Cisco, Epson, unknown prefix; separator and malformed handling | correct vendor + category, unknown rejected | PASS 2026-12-08 (tests/Verify) |
| U-13 | NBSTAT query build | 50 bytes, name length 0x20, wildcard `CK`, type 0x21 | PASS 2026-12-08 (tests/Verify) |
| U-14 | NBSTAT parse: synthetic reply with name, workgroup, 0x1C DC, 0x20 file server; short/zero-answer packets | name/domain/roles found, bad packets rejected | PASS 2026-12-08 (tests/Verify) |
| U-15 | Classifier rules: Windows, DC, Linux, printer, network, NAS, VM, SMB only, no evidence | expected labels/confidence, TTL evidence | PASS 2026-12-08 (tests/Verify) |
| U-16 | On-link check: same /24, other /24, invalid mask, loopback | same/loopback true, others false | PASS 2026-12-08 (tests/Verify) |
| U-17 | Port scan of closed loopback ports with a 500 ms budget | no open ports, returns within budget | PASS 2026-12-08 (tests/Verify) |
| U-18 | NBSTAT loopback with no service | fails within 2 s, no exception | PASS 2026-12-08 (tests/Verify) |
| U-19 | `NetServerGetInfo` loopback | returns or fails within budget, no exception | PASS 2026-12-08 (tests/Verify) |
| U-20 | `SendARP` loopback | returns within budget, no exception | PASS 2026-12-08 (tests/Verify) |
| U-21 | `HostDetailsModel`: PENDING/SCANNING guard, four fixed sections, identity/reachability/time/identification values, control-room mark, `-` for missing values, null fingerprint, clipboard text, window title | exact label/value text, no exception | |

## 2. Functional tests (live network)
| ID | Scenario | Expected | Result |
|---|---|---|---|
| F-01 | Windows 10/11 domain PC, correct clock | OK, type Windows, drift within +/-2 s | |
| F-02 | Windows Server | OK | |
| F-03 | Windows 7 PC | OK or documented error; no crash | |
| F-04 | Windows host, clock set 30 s fast | DRIFT, about +30 s | |
| F-05 | Windows host, clock 30 s slow | DRIFT, about -30 s | |
| F-06 | Windows host, timezone different from operator | UTC column matches, local column shows host time | |
| F-07 | Linux device with ntpd/chrony | OK/DRIFT via NTP | |
| F-08 | Linux device without NTP | PING ONLY | |
| F-09 | Powered-off IP | UNREACHABLE; scan not stalled | |
| F-10 | Windows host with firewall blocking 445, ICMP allowed | PING ONLY | |
| F-11 | Windows host with ICMP blocked, 445 open | time retrieved, Ping = No | |
| F-12 | User without rights to query time | ACCESS DENIED | |
| F-13 | Full /24 scan with mixed hosts | completes under 30 s, counts add up to 254 | |
| F-14 | Stop clicked mid-scan | stops within 3 s, finished rows intact | |
| F-15 | Auto-repeat 10 s for 10 minutes | no UI freeze, no memory growth | |
| F-16 | Export CSV, open in Excel | all columns, correct encoding | N/A (deferred with FR-16) |
| F-17 | Change subnet to another /24 and scan | uses new prefix; no contact with old one | |
| F-18 | Sort by each column | sorts correctly; IP numerically, Ping blank then Online by RTT then Offline, drift numerically | |
| F-19 | Problems-only filter | hides OK rows, counters unchanged | |
| F-20 | Click **Show logs** after a scan | the single `NetTimeCheckLogs.log` opens; contains start/stop/complete lines; no file next to the exe | |
| F-21 | Edit a Hostname cell, close the app, restart | name is still in the grid; `hostnames.json` contains the matching `ip`/`hostname` entry | |
| F-22 | Hand-edit `hostnames.json` while the app is closed (add a mapping, set `control_room`, add a malformed line), then start | grid shows the valid entries; bad lines ignored with one warning; no crash | |
| F-23 | Clear a Hostname cell and restart | name is gone from the grid and from the file (a control-room mark alone is kept) | |
| F-24 | Check Message on a Windows host and an NTP host | `NetRemoteTOD / SMB (445)` and `NTP / UDP (123)` respectively | |
| F-25 | Check Ping column before, during and after a scan | blank before; `Online (n ms)` for a reply; `Offline` for no ICMP reply | |
| F-26 | Check row colors after a scan | light green OK, light red DRIFT, light yellow PING ONLY / ACCESS DENIED / ERROR, light grey UNREACHABLE; white before scan | |
| F-27 | Identification is always on: capture any mixed scan | TCP 22/23/80/139/443/3389/9100, UDP 137 and SendARP appear for hosts that answered; dead hosts get only ICMP | |
| F-28 | Identification, Windows 10/11 host | `Windows` with medium/high confidence; details list TTL, MAC/vendor, open ports and any NetBIOS/SMB info | |
| F-29 | Identification, Linux host with SSH | `Linux/Unix` (or `Linux (VM)` in a VM); details show port 22 and the Linux TTL | |
| F-30 | Identification, switch/printer/NAS | `Network device (Vendor)`, `Printer (Vendor)` or `NAS (Vendor)` when the OUI or ports support it; evidence line matches | |
| F-31 | Detected NetBIOS/SMB name on a host with a manual Hostname | detected name appears in the details window only; `hostnames.json` and the Hostname cell are unchanged | |
| F-32 | Auto-repeat defaults | checkbox off at every start; interval shows 60 s | |
| F-33 | Stop during a scan with identification probes | stops within 3 s; finished rows keep their values | |
| F-34 | Double-click a measured row (any cell except Hostname) | the **Host details** window opens immediately with Identity, Reachability, Time and Identification; the row does not turn SCANNING and **Last status/sync check** keeps its old value; no network call is made | |
| F-35 | Set `control_room: true` for one host, restart | its Hostname shows `* name` even with the filter off; ticking **Control room PCs** hides every other row; both filters together show only marked non-OK hosts | |
| F-36 | Clear the name of a marked host | `*` stays; the entry stays in `hostnames.json` with an empty `hostname` | |
| F-37 | Close the details window, then double-click another measured row | the same window instance reappears with the new host; **Close** and Esc hide it; no orphan window is left after the main window closes | |
| F-38 | Hand-edit `hostnames.json` while the app is open, then click **Scan** (or wait for auto-repeat) | new names/marks appear at the start of that scan; the log gains no per-scan "loaded" line | |
| F-39 | Start the app when `hostnames.json` is missing (with and without an old `hostnames.txt`) | the file appears under `%LOCALAPPDATA%\NetTimeCheck` on the first run; an old text file's names are migrated into it; an empty `hosts` array is written when there is nothing to migrate | |
| F-40 | Double-click a `PENDING` row (before the first scan) | that host is scanned and the **Host details** window opens with its result when it arrives; no other host is contacted | |
| F-41 | Double-click a Hostname cell | the cell starts inline editing; no details window opens; the name is saved as before | |
| F-42 | Keep the details window open during auto-repeat | the window updates when its own host is measured; it keeps showing the previous values for other hosts | |
| F-43 | Click **Copy all** in the details window | clipboard contains the four section titles and every `label: value` line | |

## 3. Non-functional and safety
| ID | Check | Expected | Result |
|---|---|---|---|
| N-01 | Packet capture during a scan (lab) | only ICMP, TCP 445, UDP 123, TCP 22/23/80/139/443/3389/9100, UDP 137 and ARP, all inside the subnet; no DNS, nothing outside it | |
| N-02 | Packet capture: any write operation to remote | none | |
| N-03 | 50 consecutive scans | handle/thread count stable (Task Manager / `Get-Process`) | PASS 2026-12-08 (tests/Verify, loopback: 100 scans 447->508->513 handles, threads flat after warm-up) |
| N-04 | Start on clean Win10 (no dev tools) | runs, no install prompts | |
| N-05 | Start on Win11 | runs | |
| N-06 | Run as standard user (non-admin) | runs fully | |
| N-07 | 125% and 150% DPI | no clipped controls in the main window (grid rows, headers, toolbar, status strip) or in the details window (wrapped values, buttons) | |
| N-08 | Disconnect network cable mid-scan | rows become UNREACHABLE/ERROR; app stays responsive | |
| N-09 | Exe file size | under 1 MB | PASS 2026-12-08 (74,752 bytes) |
| N-10 | AppLocker/AV on a hardened PC | runs after whitelisting by hash | |
| N-11 | Watch file writes during a scan and a hostname edit | only `%LOCALAPPDATA%\NetTimeCheck\logs\NetTimeCheckLogs.log` and `hostnames.json` are written (plus a transient `.tmp` during the save); nothing next to the exe | |
| N-12 | Make `hostnames.json` read-only, then edit a name | one warning with the path; the name still applies to the current run; scan still works | |
| N-13 | Packet capture focused on a dead IP | only ICMP echo requests reach it; no TCP/UDP identification probes or ARP are sent to hosts that never answered | |

## 4. Release checklist
- [ ] `build.cmd` zero warnings
- [ ] All tests above PASS or have a documented waiver
- [ ] SHA-256 recorded: `D8C6D3EAF15D3DA21F843A95876C6F45B75FB31D43A1BFE501B94F07E9978087`
- [ ] Version in title bar matches release notes
- [ ] Tested on a PC with only .NET Framework 4.8 (not 4.8.1)
- [ ] Source and docs archived with the release
