# PicLingo 1.3.0 Verification Report

Verification date: November 13, 2026. Application source build commit: `a8481b6695dc23243a8a28dd6be44c008398360f`. Documentation and release helper script updates were committed separately; verification records for packaged application code correspond to that build and this report.

## Current Delivery Status

| Item | Result |
|---|---|
| Windows x64 NSIS | Production-restricted build generated; full installer QA passed |
| Mac Apple Silicon DMG/ZIP | Native ARM runner build, strict code-signing integrity, and app workflow checks passed |
| Mac Intel DMG/ZIP | Native Intel runner build, strict code-signing integrity, and app workflow checks passed |
| `npm audit` | 0 known vulnerabilities across UI, Electron runtime, and macOS/Windows build tool lockfiles |
| Production Windows signing | Not yet configured; this installer is not commercially signed |
| Production Mac Developer ID / Notarization | Not yet configured; builds are ad-hoc signed |
| Production online update URL | Not yet configured; client supports configuring GitHub or HTTPS directories |
| End-to-end auto-upgrade with signed builds | Pending verification with production signing and staging feed |

Without production signing configured, the production policy explicitly refuses automatic download/install, while normal image translation, PSD export, and manual installation remain fully functional. Positive auto-update state transitions were verified via controlled event tests, and real `electron-updater` failure paths were verified against a local HTTPS server and real installers.

[Native macOS Build Run](https://github.com/Tliam-cmd/PicLingo/actions/runs/43365641536) - [Source Commit](https://github.com/Tliam-cmd/PicLingo/commit/a8481b6695dc23243a8a28dd6be44c008398360f) - [Draft PR](https://github.com/Tliam-cmd/PicLingo/pull/1)

## Code and UI Integrity

Original CSS, icon sources, image page `app.js`, and image processing `engine.py` remain byte-identical. CSS, `app.js`, main process, and updater modules inside the production Windows ASAR were compared file-by-file against final sources. The production package excludes acceptance markers and bundles `electron-updater` production dependencies plus unpacked signature verification scripts.

Update settings add functional controls reusing existing glass components; default white overlay remains 94% with the existing 70-94 slider range. macOS/Windows material configs and window controls follow existing logic. Cloud checks ran with hidden windows and compatible backgrounds; glass appearance over real wallpapers awaits customer desktop inspection.

## Actual Test Results

| Scope | Result |
|---|---|
| Python unit tests | 35 passed, covering Excel/path/lock logic, post-match file changes, and download redirect/digest bounds |
| Source code ZIP | All 168 files verified by per-file digest; extracted into a new path containing non-ASCII characters and spaces, re-passing 35 Python and 19 JS tests |
| JavaScript unit & platform tests | 19 passed, covering permissions, timers, deferred restore, provider switching, digest/signature failures, special-character paths, materials, and contrast |
| Core Photoshop physical tests | 17 passed on Photoshop 2020 (21.2.12) |
| Advanced Photoshop physical tests | 8 passed: PNG/JPG/PSD, rich text, font shrinking, manual mapping, multilingual batch, and Japanese font fallback |
| Live `electron-updater` HTTPS tests | Wrong SHA512, unsigned installer, interrupted download, and HTTP 503 all caught and logged |
| Native signature path handling | Paths with non-ASCII chars, spaces, quotes, `&`, and `$()` handled literally with no stray files created |
| Internal log export | Standard `psdRun` `logs` request rejected; dedicated export passed and ZIP included `update.log` |
| Final Windows installer | Fresh install, migration from 1.2.0 C#, and same-version NSIS overwrite all passed live image and PSD workflows |
| Uninstall and collision protection | All three install paths retained only `personal.txt` after uninstall; non-product non-empty directory and personal-file collision guards passed |
| Frozen macOS PSD backend | Both architectures imported sample XLSX and recognized 3 target languages |
| Legacy macOS image workflow | Both architectures passed real app launch, OCR/translation, edit/re-render, repeated export, and 50-item language list check |

The final Windows acceptance directory is `C:\Users\24782\Documents\Codex\2026-10-24\qi\modules\psd-export\release\nsis-qa-20261113-123002`. QA installed the production installer into an isolated directory, temporarily placed the acceptance marker there to run live UI checks, and removed the marker before uninstalling. Production restrictions inside the installer remain enabled.

Primary evidence resides under `modules/psd-export/release/`: `python-v13.log`, `node-v13.log`, `nsis-production-qa.log`, `acceptance-v13.log`, `legacy-acceptance-v13.log`, `updater-live-test/result.json`, `cloud-latest-*/` outputs, and `release-integrity-v13.json`. Selected logs are also packaged into the matching acceptance logs ZIP.

## Closure of the 8 Audit Findings

- **H01**: Digest re-verification, production signing policy, and Windows publisher validation integrated; unsigned test packages were rejected by the live updater.
- **H02**: Removed log-writing capability from general PSD IPC; input/output paths require registered authorization; dedicated log export channel verified.
- **M01**: Added request schema, total payload size, worker concurrency, and Excel archive limits.
- **M02**: Separated download and install, verified deferred restore and busy-task guards, reused updater instance on provider switch, and shut down legacy macOS local service.
- **M03**: Pinned `minimatch` overrides for affected versions; build lockfile re-audited with 0 vulnerabilities.
- **M04**: Enforced same-origin HTTPS redirects and added digests for the 2 verified Chinese-English archives. The remaining 98 entries still lack verifiable upstream digests and continue HTTPS/structure checks with warnings logged.
- **L01**: DevTools disabled in production packages; test entry requires an isolated acceptance marker or dev mode.
- **L02**: Product and lockfile versions synced; builds use `npm ci`; source archive includes a per-file digest manifest.

## Local Original Installation Recovery Record

During early installer testing, legacy installation path precedence overrode the test directory and wrote a test package into the host's original PicLingo directory. The original 1.1.0 installation, registry entries, and shortcuts were fully restored, exiting with code 0 at version 1.1.0, with original `debug.log` preserved. The migration hook was updated to parse standard `/D` arguments, and final QA also pointed legacy registry paths to isolated folders; all three formal installer tests passed.

Incident and recovery logs are preserved in `restore-original-1.1.log`, `restored-original-check/`, and early `nsis-qa` artifacts.

## Pending Customer Environment Verification

1. Signing/notarization with production certificates, real upgrade from a trusted older version to a newer release, and live update server availability.
2. Exact Photoshop 2024 (25.x) version. Current native Windows tests ran on Windows 11 build 26200 with Photoshop 2020 (21.2.12).
3. macOS Photoshop Automation permissions, customer templates, customer fonts, complex rich text, and experimental RTL (no licensed Photoshop on cloud runners).
4. System glass appearance over dark, light, and busy wallpapers, plus real corporate endpoint policies.
5. Content digest coverage for the remaining 98 model archives. Full vulnerability scanning or fuzz testing across all native dependencies was out of scope for this round.

Acceptance caches remain in the workspace. Recursive deletion of early QA caches was intercepted by automated policy (`blocked by policy`), so subsequent runs used separate directories.

## Legacy Regression Checklist

- [x] Image import, OCR, offline Chinese-English translation, and preview display.
- [x] Translation editing, re-rendering, and collision-free repeated export.
- [x] Language pack list loading, download redirect, and digest branch tests.
- [x] PSD page navigation preserves image workflow state; default overlay and slider bounds verified.
- [x] PSD 3 export formats, font fallback, manual mapping, and multi-job continuation on failure.
- [x] Log export bundles image, PSD, and update logs.
- [x] Windows fresh install, legacy migration, NSIS overwrite, and personal-file retention.
- [x] Dual-architecture macOS legacy image workflow and frozen PSD Excel reading.
- [ ] Production signing, live production updates, customer Photoshop 2024 / macOS Photoshop, and wallpaper visual acceptance.
