# NetTimeCheck - Test Plan

Run on a lab VLAN or a small slice of the range before the production subnet. Record results in the Result column (PASS/FAIL, date, tester).

## 1. Unit-level checks (pure logic)
Run locally with `dotnet run --project learn\Verify` (exit code 0 = all passed). The harness compiles the app's real source files, it does not copy them.

| ID | Check | Expected | Result |
|---|---|---|---|
| U-01 | IP list generation for `200.200.200` | 254 addresses, .1 to .254 | PASS 2026-12-02 (learn/Verify) |
| U-02 | Subnet validation: `200.200.200`, `200.200.200.0`, `300.1.1`, `abc`, empty, `1.2.3.4.5`, `1.2.3.4/24` | first two accepted, rest rejected | PASS 2026-12-02 (learn/Verify) |
| U-03 | NTP packet build | 48 bytes, byte0 = 0x1B | PASS 2026-12-02 (learn/Verify) |
| U-04 | NTP parse of a known response | correct UTC within 1 ms | PASS 2026-12-02 (learn/Verify; also rejects short, wrong-mode, stratum 0/16) |
| U-05 | DriftMath: remote 10 s ahead, rtt 200 ms | drift about +10.0 s | PASS 2026-12-02 (learn/Verify) |
| U-06 | CSV escaping of `a,"b"` and `=1+1` | quoted, quotes doubled, formula prefixed | N/A (deferred with FR-16) |
| U-07 | Numeric IP sort | .2 before .10 | |
| U-08 | `Logger.CurrentLogPath` | under `%LOCALAPPDATA%`, not next to the exe, `log-yyyy-MM-dd.txt` | PASS 2026-12-02 (learn/Verify) |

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
| F-18 | Sort by each column | sorts correctly, IP numerically | |
| F-19 | Problems-only filter | hides OK rows, counters unchanged | |
| F-20 | Click **Show logs** after a scan | today's log opens; contains start/stop/complete lines; no file next to the exe | |

## 3. Non-functional and safety
| ID | Check | Expected | Result |
|---|---|---|---|
| N-01 | Packet capture during a scan (lab) | only ICMP, TCP 445, UDP 123, and ARP inside the subnet; no DNS, nothing outside it | |
| N-02 | Packet capture: any write operation to remote | none | |
| N-03 | 50 consecutive scans | handle/thread count stable (Task Manager / `Get-Process`) | PASS 2026-12-02 (learn/Verify, loopback: 100 scans 420->440 handles, threads flat; 400-scan run plateaus at +22) |
| N-04 | Start on clean Win10 (no dev tools) | runs, no install prompts | |
| N-05 | Start on Win11 | runs | |
| N-06 | Run as standard user (non-admin) | runs fully | |
| N-07 | 125% and 150% DPI | no clipped controls | |
| N-08 | Disconnect network cable mid-scan | rows become UNREACHABLE/ERROR; app stays responsive | |
| N-09 | Exe file size | under 1 MB | PASS 2026-12-02 (37,376 bytes) |
| N-10 | AppLocker/AV on a hardened PC | runs after whitelisting by hash | |

## 4. Release checklist
- [ ] `build.cmd` zero warnings
- [ ] All tests above PASS or have a documented waiver
- [ ] SHA-256 recorded: `67922C241660C9450D6181F40CE86EBE32FEC7D076F5E895C1D71F202F61BF74`
- [ ] Version in title bar matches release notes
- [ ] Tested on a PC with only .NET Framework 4.8 (not 4.8.1)
- [ ] Source and docs archived with the release
