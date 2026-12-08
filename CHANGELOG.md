# Changelog

All notable changes to NetTimeCheck are documented in this file.
The format follows [Keep a Changelog](https://keepachangelog.com/en/1.1.0/), and
the project uses [Semantic Versioning](https://semver.org/).

## [Unreleased]

### Added
- `test.cmd` wrapper for the verification harness, now under `tests/Verify`.
- `CONTRIBUTING.md`, `CHANGELOG.md`, and `LICENSE`.

### Changed
- Repository layout: `learn/` scratch projects and the .NET learning guide were
  removed; the verification harness moved from `learn/Verify` to `tests/Verify`.

### Fixed
- `hostnames.json` is now created on the first run (or migrated immediately from
  the legacy `hostnames.txt`) instead of waiting for the first in-app edit.
- The **Hide details / Show details** toggle is no longer clipped in half by a
  fixed row height, so it stays readable and clickable at any DPI.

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
