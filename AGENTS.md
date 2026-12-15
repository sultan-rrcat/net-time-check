# AGENTS.md - Instructions for coding agents

Read this file fully before writing any code. Then read `docs/REQUIREMENTS.md` and `docs/ARCHITECTURE.md`.

## 1. Project in one paragraph
**NetTimeCheck** is a standalone Windows GUI tool (single `.exe`) for operators of an **air-gapped, mission-critical LAN**. It scans `200.200.200.1-254` (editable /24), and for each host shows ping reachability and the remote clock (the equivalent of `net time \\HOST`), plus clock drift versus the operator PC. Targets are Windows 7/10/11, Windows Server, and Linux-based network devices.

## 2. Hard constraints (never violate)
1. **Toolchain:** .NET 8 SDK (`dotnet build`) with the SDK-style project `NetTimeCheck.csproj`, `TargetFramework` = **`net48`** (.NET Framework 4.8), `LangVersion` = 10. Do not change the target framework or language version without explicit approval.
2. **Language features:** modern C# up to 10 is allowed (string interpolation, `?.`, `??`, expression-bodied members, `out var`, tuples, pattern matching, `async/await`). **Do NOT use** features that need runtime support missing from .NET Framework: `Index`/`Range` (`^1`, `..`), `record` types, `init` accessors, default interface members, `System.Text.Json`, `Span<T>`-centric code. Nullable reference types are disabled; implicit usings are disabled (write explicit `using`s).
3. **WinForms, built in code.** No designer files, no `.resx`, no XAML. The only non-`.cs` source files of the shipped app are `NetTimeCheck.csproj` and `app.manifest`; `tests/` is a separate verification harness and is never part of the release.
4. **Zero dependencies.** No `<PackageReference>`, no third-party DLLs, no ILMerge/Costura, no downloaded resources. Only the framework assemblies (`System`, `System.Core`, `System.Windows.Forms`, `System.Drawing`).
5. **Single output file:** `dist\NetTimeCheck.exe`. No registry writes, and no files written next to the exe. The app writes only two persistent files, both under `%LOCALAPPDATA%\NetTimeCheck`: its append-only log `logs\NetTimeCheckLogs.log` and the operator-editable hostname list `hostnames.json` (rewritten through a transient `.tmp` file so a failed save cannot truncate it; CSV export is deferred, see `docs/REQUIREMENTS.md`). `build.cmd` removes `.pdb` and `.config` side files.
6. **Target runtime: .NET Framework 4.8** (built into Windows 10 1903+ and Windows 11). The `net48` targeting pack enforces this at compile time; do not reference anything newer.
7. **Read-only tool.** It must never set, sync, or modify the time or any setting on any remote device. No `net time /set`, no NTP server mode, no writes of any kind to remote hosts.
8. **Air-gapped safe.** No outbound connections except to addresses inside the configured /24: ICMP, TCP 22/23/80/139/443/445/3389/9100, UDP 123/137, and ARP for hosts on a directly attached subnet. No telemetry, no update checks, no external DNS, no remote resources. The identification probes (extra ports, NBSTAT, SMB server info, ARP/OUI) always run for hosts that answered; dead hosts skip them.
9. **Never block the UI thread.** All network I/O runs on worker threads or tasks; UI updates go through `Control.BeginInvoke`.
10. **Every remote call has a hard timeout** and a try/catch. One dead host must never hang or crash the scan.

## 3. Commands
```
build.cmd                                   # dotnet build -c Release -> dist\NetTimeCheck.exe + SHA-256
dotnet build -c Release                     # same compile without the post steps
test.cmd                                    # run tests\Verify (exit code 0 = all checks passed)
dotnet run -c Release --project tests\Verify # same harness without the wrapper script
dist\NetTimeCheck.exe                       # run (GUI)
powershell Get-FileHash dist\NetTimeCheck.exe -Algorithm SHA256
```
Dev prerequisites (verify before starting): `dotnet --list-sdks` shows 8.x, and this folder exists:
`C:\Program Files (x86)\Reference Assemblies\Microsoft\Framework\.NETFramework\v4.8`
(from the .NET Framework 4.8 Developer Pack). If the build cannot find reference assemblies, stop and tell the user to install the Developer Pack; do not work around it by adding packages.

`tests\Verify` compiles the app's real source files and must stay green: run `test.cmd` after logic changes. Manual UI and network checks are in `docs/TEST_PLAN.md`. Keep pure logic (NTP packet parsing, drift math, IP range generation, subnet validation, JSON parsing) in static methods in separate classes so it stays easy to check.

## 4. Repository layout
```
AGENTS.md
README.md
CONTRIBUTING.md
CHANGELOG.md
LICENSE
NetTimeCheck.sln
build.cmd
test.cmd             runs the tests\Verify harness
.gitignore
docs/REQUIREMENTS.md
docs/ARCHITECTURE.md
docs/TEST_PLAN.md
src/NetTimeCheck/NetTimeCheck.csproj  SDK-style project, zero dependencies
src/NetTimeCheck/app.manifest         asInvoker, per-monitor DPI awareness
src/NetTimeCheck/Program.cs           entry point, runtime check, global exception handler
src/NetTimeCheck/Model/               HostResult + status/confidence enums, HostNameEntry
src/NetTimeCheck/Scanning/            Scanner (orchestration, concurrency, cancellation,
                                      auto-repeat) and SubnetInput (validation, pure)
src/NetTimeCheck/Network/             PingProbe (ICMP + reply TTL), TcpProbe (port 445),
                                      PortScanProbe (core TCP sweep 22/23/80/139/443/3389/9100)
src/NetTimeCheck/Time/                RemoteTod (net time equivalent), NtpClient (v3),
                                      DriftMath (pure)
src/NetTimeCheck/Identification/      NetBiosProbe (NBSTAT 137), SmbServerInfo (level 101),
                                      ArpProbe (SendARP + on-link), OuiVendorTable,
                                      HostFingerprint, SystemClassifier (pure),
                                      SystemClassification
src/NetTimeCheck/Storage/             Logger (append-only log) and HostNameStore
                                      (%LOCALAPPDATA%\NetTimeCheck\hostnames.json)
src/NetTimeCheck/Ui/                  MainForm, HostDetailsForm (code-built windows) and
                                      HostDetailsModel (pure details content)
tests/Verify/                         verification harness: compiles the real
                                      src/NetTimeCheck/**/*.cs except Program.cs and the
                                      two windows. Never part of the release.
```
One class per file. Namespace `NetTimeCheck` (folders are for navigation only; do not add sub-namespaces unless the code splits into a second assembly).

## 5. Code style
- 4-space indent, braces on their own line (Allman), `PascalCase` for types/methods, `camelCase` for locals, `_camelCase` for private fields.
- Max ~60 lines per method; comment the *why*, not the *what*.
- No `catch {}` that swallows silently: catch specific exceptions, map to a `HostStatus` and an error message shown in the grid.
- All P/Invoke declarations live in the class that uses them; free unmanaged buffers (`NetApiBufferFree`) in `finally`.
- No magic numbers: timeouts, concurrency, thresholds are named constants at the top of the class.

## 6. Working method
1. Implement in this order, building and manually testing after each step:
   `HostResult`/`HostFingerprint` -> `PingProbe` -> `TcpProbe` -> `RemoteTod` -> `NtpClient` -> `DriftMath` -> `SystemClassifier` -> `PortScanProbe` -> `NetBiosProbe` -> `SmbServerInfo` -> `ArpProbe`/`OuiVendorTable` -> `Scanner` -> `MainForm` -> `Program`.
2. After each step run `build.cmd`; fix **all warnings** (the project treats warnings as errors).
3. Do not add features not listed in `docs/REQUIREMENTS.md`. If something is ambiguous, pick the safest (most read-only, most defensive) option and record it under "Open questions" in `docs/REQUIREMENTS.md`.
4. Do not refactor unrelated files in the same change.
5. **Always commit in multiple focused commits, one topic each** (a fix, a test move, a docs change). Never bundle unrelated changes into one commit. Only fall back to a single commit when the changes cannot be separated, and say so in the commit body.

## 7. Definition of done
- `build.cmd` succeeds with zero warnings and outputs `dist\NetTimeCheck.exe` (only that file plus nothing else needed to run).
- `test.cmd` reports 0 failed checks.
- All **Must** requirements in `docs/REQUIREMENTS.md` are implemented.
- Test cases in `docs/TEST_PLAN.md` pass (mark results in that file).
- Exe starts on a clean Windows 10 (1903+) and Windows 11 PC with no installs.
- UI stays responsive during a full 254-host scan; Stop cancels within ~3 seconds.
- README is updated if behavior or options changed.

## 8. Security and safety checklist (review before finishing)
- [ ] No code path writes to a remote host.
- [ ] No hardcoded credentials; uses the current Windows logon only.
- [ ] No addresses outside the configured /24 are contacted.
- [ ] The identification probes send only the documented core probes (ICMP, TCP 22/23/80/139/443/445/3389/9100, UDP 123/137, on-link ARP); no SNMP/community strings, no reverse DNS, no nmap/raw sockets, no writes.
- [ ] Input (subnet textbox) is validated: exactly three octets 0-255, or a full `a.b.c.0` form; reject everything else.
- [ ] No persistent file is written by the app except the local log and the hostname file, both under `%LOCALAPPDATA%\NetTimeCheck` (the hostname save may create a transient `.tmp` in the same folder); nothing next to the exe (CSV export is deferred; see `docs/REQUIREMENTS.md`).
- [ ] No `PackageReference` in `NetTimeCheck.csproj`.
- [ ] No sensitive data in logs: no credentials, tokens, or remote file contents; log lines are app events and error messages only.
