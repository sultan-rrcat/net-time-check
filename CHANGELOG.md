# Changelog

All notable changes to NetTimeCheck are documented in this file.
The format follows [Keep a Changelog](https://keepachangelog.com/en/1.1.0/), and
the project uses [Semantic Versioning](https://semver.org/).

## [Unreleased]

### Added
- **Host details** window for a measured host: four fixed sections (Identity,
  Reachability, Time, Identification) with ping/RTT, TTL, remote times, drift,
  time source, last status/sync check, confidence, evidence, MAC/vendor, open
  ports and detected names, plus **Copy all** and **Close**. Opened by
  double-clicking any cell except Hostname; measured rows show the stored values
  without a re-check, `PENDING` rows are scanned first and the window opens with
  the result. One modeless instance is reused. `HostDetailsModel` is pure and
  covered by `tests/Verify` (U-21).
- `test.cmd` wrapper for the verification harness, now under `tests/Verify`.
- `CONTRIBUTING.md`, `CHANGELOG.md`, and `LICENSE`.

### Changed
- Typography is 10 pt Segoe UI (12 pt was tried and pushed the remote-time
  columns out of the grid). Grid row, header and status-strip heights are now
  derived from the font instead of fixed pixel values, and column widths follow
  the measured text widths.
- The fixed-height details panel under the grid was removed; its content moved
  to the **Host details** window, so the grid gets the full window height.
- Repository layout: `learn/` scratch projects and the .NET learning guide were
  removed; the verification harness moved from `learn/Verify` to `tests/Verify`.
- Repository layout: the project moved to `src/NetTimeCheck/` and its sources are
  grouped by concern (`Model/`, `Scanning/`, `Network/`, `Time/`,
  `Identification/`, `Storage/`, `Ui/`); `HostNameEntry` was extracted to its own
  file. No behavior change; `build.cmd` and `test.cmd` still run from the
  repository root.

### Fixed
- `hostnames.json` is now created on the first run (or migrated immediately from
  the legacy `hostnames.txt`) instead of waiting for the first in-app edit.

## [1.0.0] - 2026-12-08

### Added
- Parallel scan of a /24 subnet with ping reachability and RTT.
- Remote time via `NetRemoteTOD` (SMB) and NTP, with drift against the operator PC.
- Approximate **System Type** from TTL, SMB, time source, core TCP ports,
  NetBIOS NBSTAT, SMB server info, and MAC OUI.
- Details panel with evidence, MAC/vendor, open ports, detected names and roles.
- Editable hostname column with `hostnames.json` persistence and control-room marks.
- Control-room and problems-only filters, auto-repeat, single-host re-check,
  clipboard copy, and a single append-only log.
- Read-only, dependency-free `net48` build that ships as one `dist\NetTimeCheck.exe`.
