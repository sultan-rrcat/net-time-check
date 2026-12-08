# Contributing to NetTimeCheck

This is an internal, proprietary tool (see `LICENSE`). Changes must preserve its
core promise: a single read-only executable that is safe on an air-gapped subnet.

## Before you start
- Read `AGENTS.md` (hard constraints + code style) and `docs/REQUIREMENTS.md`.
- Read `docs/ARCHITECTURE.md` before touching scanning, probes, or the UI.
- Prerequisites: .NET 8 SDK and the .NET Framework 4.8 Developer Pack. Check:
  - `dotnet --list-sdks` shows `8.x`
  - `C:\Program Files (x86)\Reference Assemblies\Microsoft\Framework\.NETFramework\v4.8` exists

## Build, test, run
```
build.cmd        # Release build -> dist\NetTimeCheck.exe + SHA-256
test.cmd         # verification harness (tests\Verify); 0 failed = pass
dist\NetTimeCheck.exe
```
`build.cmd` must finish with zero warnings (warnings are errors). Run `test.cmd`
after any logic change, and work through the relevant cases in
`docs/TEST_PLAN.md` for UI or network changes.

## Rules that are never waived
- **Read-only:** never write time, settings, files, or anything else to a remote host.
- **Within the /24 only:** no telemetry, update checks, external DNS, or remote resources.
- **Zero dependencies:** no `PackageReference`, no third-party DLLs, no downloaded assets.
- **Target `net48` / C# 10:** avoid APIs and language features missing from .NET Framework 4.8.
- **Single output file:** nothing is written next to the exe. The app writes only
  `%LOCALAPPDATA%\NetTimeCheck\logs\NetTimeCheckLogs.log` and `hostnames.json`.
- **Never block the UI thread;** every remote call needs a hard timeout and a
  specific `try`/`catch`.

## Code style
- 4-space indent, Allman braces, `PascalCase` types/methods, `_camelCase` private fields.
- One class per file, namespace `NetTimeCheck`.
- Keep methods short (~60 lines); comment the *why*.
- Name timeouts, concurrency limits, and thresholds as constants at the top of the class.
- Put pure logic (parsing, math, validation) in static methods so it can be checked.

## Change workflow
1. Create a short branch (for example `fix/details-toggle`).
2. Keep one topic per change; do not refactor unrelated files.
3. Update the code, then `build.cmd` and `test.cmd`.
4. Update the docs that describe the behavior (`README.md`, `docs/REQUIREMENTS.md`,
   `docs/ARCHITECTURE.md`, `docs/TEST_PLAN.md`) and add an entry to `CHANGELOG.md`.
5. Rebuild `dist\NetTimeCheck.exe`, record its SHA-256 in `docs/TEST_PLAN.md`, and
   smoke-test the exe on a clean Windows 10/11 PC.
6. Commit with an imperative subject and a short body explaining why.
7. Always use **multiple focused commits, one topic each**; never bundle
   unrelated changes. Only use a single commit when the changes cannot be
   separated, and say why in the body.

Never commit credentials, tokens, captured network data, or machine-specific paths.
