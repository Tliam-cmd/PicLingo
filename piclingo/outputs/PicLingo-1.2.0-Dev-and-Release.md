# PicLingo 1.2.0 Development and Release Guide

## Code Structure and Module Boundaries

```text
piclingo/
|- modules/psd-export/
|  |- cli.py, excel_map.py, config.json      CLI, Excel parsing, and defaults
|  |- service.py, fonts.py                   Batch scheduling and glyph coverage checks
|  |- electron.cjs                           Standalone desktop process controller
|  |- adapters/                              Windows COM and macOS Apple Events bridges
|  |- photoshop/shared.jsx                   Shared Photoshop ES3 script
|  |- renderer/                              PSD page UI and settings integration
|  |- packaging/                             Windows/macOS build, update, and signing scripts
|  |- samples/                               Editable PSD and Excel samples
|  |- tests/                                 Unit, platform, Photoshop, and installer tests
|  |- diagnose-mac.command                   One-click macOS diagnostics
|  `- selftest-mac.command, MAC-selftest.md  10-minute macOS Photoshop acceptance test
|- outputs/PicLingo-Liquid-Glass/            Existing Electron client
|- work/app/engine.py, worker.py             Legacy OCR/translation engine
|- work/PicLingoWorker.spec                  Legacy worker PyInstaller spec
`- .github/workflows/piclingo-macos.yml      Dual-architecture macOS cloud build
```

PSD mode reads translations from Excel and runs with its own isolated process, job directory, and Photoshop lock. Image translation continues to invoke the existing Python engine. Individual PSD export failures are recorded in the report while the batch continues to the next item.

The complete code archive starts with a directory tree followed by full file contents. Icons, PSDs, XLSX files, and local dependency wheels are included in the source archive alongside a per-file SHA256 manifest. Large OCR models are downloaded from fixed URLs by the build script and digest-verified.

## Reproducible Builds

Run the commands below from the extracted `piclingo` root directory. Installing dependencies and downloading Electron/models require network access. Windows requires Python 3.12, Node.js 22, and the system .NET Framework compiler. macOS requires target-architecture Python 3.11, Node.js 22, and Xcode Command Line Tools.

### Windows

```powershell
& .\modules\psd-export\packaging\build-all-windows.ps1
```

This script installs dependencies, fetches and verifies the Chinese-English models, freezes both the OCR and PSD backends, copies Electron and existing icons, and compiles the installer. Existing build directories are renamed as backups in the same workspace. Both the clean-directory rebuild script and incremental build evidence are documented; refer to the verification report for actual test results.

The output is `outputs/PicLingo-Setup-1.2.0.exe`. Before packaging, `electron.cjs`, `renderer/`, `packaging/updates.cjs`, and `packaging/smoke.cjs` from the standalone module are synced into `modules/psd-export/` under the UI directory. The source delivery package is already synced.

### macOS

```bash
python3.11 modules/psd-export/packaging/build-mac.py --arch arm64
python3.11 modules/psd-export/packaging/build-mac.py --arch x64
```

Run each command on a Mac of the corresponding architecture. The script validates Python and CPU architecture, builds both native backends, verifies sample Excel parsing, generates the DMG, runs strict code-signature verification, executes the legacy image translation UI check, and writes SHA256 hashes. Output directories are `outputs/mac-arm64` and `outputs/mac-x64`, with minimum OS configured as macOS 13.

In GitHub, the source resides in the `piclingo/` subdirectory and the workflow switches into it automatically. Pushes to `codex/piclingo-mac-*` trigger native dual-architecture builds, and the workflow can also be triggered manually via Actions. Artifacts and diagnostic logs are stored in Actions artifacts and require repository access permissions.

## Stage 2 Core Capabilities

Reads the text layer tree, groups, visibility, fonts, sizes, group paths, and embedded PSD/PSB smart objects. Linked and other smart object formats are reported as unprocessed. All three matching modes share the same matching function. Replacements use native Photoshop text descriptors, mapping rich-text styles by relative character ranges.

Glyph coverage is checked per target language with fallback to locally installed fonts. Export supports PNG/JPG/PSD, custom naming templates, automatic collision numbering, source hash verification, and per-item failure reporting. Overflow defaults to warnings, with optional font shrinking and minimum size floor. RTL must be explicitly enabled and is tagged as experimental in reports.

### Running and Testing

```powershell
& modules/psd-export/.venv/Scripts/python.exe -X utf8 -m unittest discover -s modules/psd-export/tests -v
& modules/psd-export/.venv/Scripts/python.exe -X utf8 modules/psd-export/tests/windows_acceptance.py
& modules/psd-export/.venv/Scripts/python.exe -X utf8 modules/psd-export/tests/acceptance_v12.py
```

The last two commands require Photoshop. Minimal CLI check (ensure the output path does not already exist):

```powershell
& modules/psd-export/.venv/Scripts/python.exe modules/psd-export/cli.py --psd 'modules/psd-export/samples/test-samples/minimal-test-1layer.psd' --excel 'modules/psd-export/samples/test-samples/translation-template.xlsx' --lang de --out 'modules/psd-export/results/minimal-test_de.png'
```

### Acceptance Checklist

- [ ] 1-layer sample outputs `Sommeraktion`, 3-layer sample outputs all three German strings, dimensions remain 1200 x 800.
- [ ] All three matching modes, header aliases, hidden-layer policy, and embedded smart objects match configuration.
- [ ] Empty values, duplicate entries, missing fonts, and unmatched layers generate report entries.
- [ ] PNG/JPG/PSD export, rich text, font shrinking, and Japanese font fallback match sample expectations.
- [ ] Multi-file x multi-language batch continues past single-item failures; source hashes, user documents, and settings are restored.
- [ ] Modifying PSD or Excel after confirming matches forces reload or explicitly rejects stale matches.

### Top 5 Potential Failure Points

1. COM registration points to a different Photoshop version, or the macOS app path differs from installation location.
2. Pre-existing modal dialogs, script busy states, or timeouts require inspecting Photoshop first.
3. Ambiguous headers, formula cells, or duplicate entries lead to unexpected matches.
4. Insufficient font glyph metadata, missing source fonts, or uninstalled target fonts.
5. Rich text, smart-object transforms, RTL, or specialized typography require validation on customer samples.

### Changes, Limitations, and Legacy Regression

All Stage 2 business logic lives in the standalone module. Legacy OCR/translation code keeps its original files and algorithms. Rich text maps emphasis ranges proportionally; point text uses original bounds as the target box, and paragraph text measures using an expanded copy. Complex warps, extreme text expansion, and non-PSD/PSB smart objects require manual review. Pre-existing user modal dialogs must be closed by the user; suppressible prompts during execution are silenced via `DialogModes.NO`.

- [ ] Image import, OCR, offline translation, edit/re-render, and export work properly.
- [ ] Language pack list and existing download entry work properly.
- [ ] Original image job status, source/target comparison, and error messages remain functional.

## Stage 3 UI Integration

Added the PSD Export entry to the sidebar. The page flows sequentially through selecting PSDs, importing Excel, confirming matches, configuring output settings, and starting export, reusing existing glass UI components. Original page DOM is preserved so switching back restores the prior image workflow state.

The default and initial white overlay opacity is set to 94%, preserving the 70%-94% range and saved user preference. The only semantic change to the original stylesheet is the default overlay variable. New module styles live in `renderer/page.css`, using readable dark red indicators for errors and overflow.

### 8 Modified Existing Files

| File (relative to UI directory) | Reason |
|---|---|
| `index.html` | PSD entry, settings wiring, default 94%, and three user-approved functional labels |
| `styles.css` | Default overlay updated from `.74` to `.94` |
| `desktop-bridge.js` | Default value and initialization while preserving user manual selection |
| `package.json` | Product version updated to 1.2.0 |
| `electron/main.cjs` | Isolated PSD IPC, update/log endpoints, macOS resource paths, acceptance hook, lifecycle |
| `electron/preload.cjs` | Scoped PSD, update, log, and platform capabilities |
| `electron/backend.cjs` | macOS user data path and optional child-process environment |
| `electron/material.cjs` | Native macOS left traffic-light buttons and vibrancy; Windows custom buttons retained |

`app.js`, `work/app/engine.py`, and `work/app/worker.py` remain unchanged verbatim. The three approved labels are `"Local Processing"`, `"Local Files"`, and `"Current User"`.

### Testing and Acceptance

```powershell
node --test modules/psd-export/tests/platform.test.cjs modules/psd-export/tests/updates.test.cjs outputs/PicLingo-Liquid-Glass/tests/material.test.cjs outputs/PicLingo-Liquid-Glass/tests/contrast.test.cjs
```

- [ ] Default overlay is 94%, slider bounds and preference persistence work.
- [ ] PSD selection, drag-and-drop, worksheet picker, manual matching, progress, failure list, and folder opening work.
- [ ] Log ZIP includes both image and PSD logs.
- [ ] Native left buttons on macOS; custom right buttons and drag regions on Windows.
- [ ] macOS vibrancy works; Windows falls back cleanly when transparency effects are disabled.

### Top 5 Potential Failure Points

1. Out-of-sync packaged versions across preload, standalone module, and native backend.
2. Restricted permissions or network-drive paths causing drag-and-drop, read, or export failures.
3. Source files edited externally after manual matching, requiring re-confirmation.
4. Existing overlay preference in local storage overrides default on startup as intended.
5. OS transparency effects, accessibility settings, or remote desktop sessions affect materials and require checking the fallback background.

### Known Limitations and Legacy Regression

Cross-OS visual verification of glass materials and titlebars still requires physical customer desktops. Dark, light, and busy wallpapers share the same white overlay and translucent panels to keep dark text readable, with the 94% default prioritizing legibility. Automated contrast tests cover both ends of the slider and extreme wallpaper brightness; see the verification report for manual observations.

- [ ] Image page imports and job state are preserved when switching to/from the PSD page.
- [ ] Offline language packs and legacy settings entries work properly.
- [ ] Image import, OCR, translation, editing, re-rendering, and repeated exports do not overwrite previous files.

## Stage 4 Installation and Release

The Windows installer preserves the original app identity and icon, provides a desktop shortcut option, and preserves user files during in-place upgrades. Isolated installer QA intentionally disables system registration and desktop shortcuts to avoid modifying the developer's desktop; interactive installs retain the option.

```powershell
& modules/psd-export/packaging/test-installer.ps1
```

Checks embedded payload integrity, fresh installation, upgrade from 1.1, both live UI workflows, and preservation of user files after uninstall.

### macOS Developer ID Signing and Notarization

Requires an active Apple Developer Program account, corresponding Team ID, and a Developer ID Application certificate with its private key. See the verification report for the actual credential/certificate status of this release.

1. Create a Developer ID Application certificate in your developer account and export it with its private key from Keychain Access as a password-protected P12 file.
2. Base64-encode the P12 into a single line and store it in repository Actions secret `MAC_CERTIFICATE_P12_BASE64`; store its password in `MAC_CERTIFICATE_PASSWORD`.
3. Configure `APPLE_ID`, `APPLE_TEAM_ID`, and `APPLE_APP_SPECIFIC_PASSWORD` (generated from Apple ID security settings). Store these values exclusively in repository Secrets.
4. In Actions, select the release branch, manually trigger `Build PicLingo macOS`, and check `signed`.
5. The build loads the P12, enables hardened runtime, applies normalized entitlements declaring Photoshop Automation usage, and signs the native backends.
6. `electron-builder` notarizes the app, followed by strict signature and Gatekeeper checks, then `notarytool submit`, `staple`, and `validate` on the final DMG.
7. Download the final DMG and its SHA256 file, install on a separate Mac, and verify Automation permissions, legacy translation, and PSD export.

For local signed builds, export the same environment variables and run `python3.11 modules/psd-export/packaging/build-mac.py --arch arm64 --signed` (or `--arch x64` for Intel). Local `CSC_LINK` accepts either an absolute path to the P12 or Base64 data. Failure logs avoid echoing commands containing notarization passwords.

Without a developer certificate, builds use local ad-hoc signing and macOS may block first launch. After verifying source and checksum, use System Settings -> Privacy & Security to allow opening. Corporate policies must be handled by administrators.

### Windows Code Signing

Requires an Authenticode certificate from a trusted CA and `signtool` from the Windows SDK. Enterprise certificates or hosted signing services follow their provider's instructions. Example using a certificate installed in the user store:

```powershell
signtool sign /sha1 YOUR_CERTIFICATE_THUMBPRINT /fd SHA256 /tr https://timestamp.digicert.com /td SHA256 outputs/PicLingo-Setup-1.2.0.exe
signtool verify /pa /v outputs/PicLingo-Setup-1.2.0.exe
```

Before release, sign the client and uninstaller first, rebuild payload and setup installer, then sign the final installer and recompute its SHA256 digest. Certificate trust and reputation affect SmartScreen prompts; see the verification report for current signing status.

### Update Strategy

The client can be configured with an anonymously accessible GitHub Releases repository. On startup it checks for stable semantic versions, selects the matching OS/architecture asset, verifies the accompanying `.sha256.txt` after download, and launches the installer.

Upload the following assets to each Release:

```text
PicLingo-Setup-1.2.0.exe
PicLingo-Setup-1.2.0.exe.sha256.txt
PicLingo-1.2.0-arm64.dmg
PicLingo-1.2.0-arm64.dmg.sha256.txt
PicLingo-1.2.0-x64.dmg
PicLingo-1.2.0-x64.dmg.sha256.txt
```

Use tags formatted as `v1.2.0`. After publishing, enter `owner/repo` in Settings and enable auto-check. Because the source repo is private at this stage, anonymous client checks against private Releases will fail; a public release feed must be configured separately and its status is recorded in the verification report. Downloads and installations execute on user confirmation.

### Logs and Configuration

User data defaults to `%APPDATA%\piclingo-system-glass` on Windows and `~/Library/Application Support/piclingo-system-glass` on macOS. PSD `jobs/`, `runs/`, font index, and `config.json` reside under `psd/`. Image processing errors log to `worker.log` at the user data root. Update config and downloads reside under `updates/`.

The user PSD `config.json` starts as `{}` and merges with module defaults per request. Explicit UI settings take priority; language aliases, header names, source language, font paths, smart-object depth, and Photoshop timeouts can be customized here. Invalid configs fail explicitly. See the module's `config.json` for all default fields.

"Settings -> Export Logs" or "Export Logs" on the PSD page produces a shareable ZIP. Logs contain file paths, layer texts, and translations—review them per company policy before sending externally.

For timeout recovery, confirm Photoshop has finished running and check the job output and source files. Once idle, rename `psd/runs/RECOVERY_REQUIRED.json` to an archive name and run diagnostics. Avoid re-sending scripts immediately after a timeout. Jobs make a best effort to restore the active document, dialog modes, and ruler units while keeping failure logs.

### Acceptance Checklist

- [ ] Payload check, fresh install, upgrade, dual-workflow UI, and uninstall user-file preservation pass.
- [ ] ARM and Intel build on native macOS runners and pass real OCR/translation checks.
- [ ] macOS client passes 1-layer, 3-layer, font, permission, and export checks on customer Photoshop 2024.
- [ ] Code signing, notarization status, and installer SHA256 hashes match.
- [ ] Update discovery, download, digest verification, and install validated after configuring a production feed.

### Top 5 Potential Failure Points

1. Missing native wheels for the target architecture—builds require pinned dependencies and matching-arch Python.
2. Mismatched Apple certificate, private key, password, or Team ID causing signing or notarization failures.
3. SmartScreen, Gatekeeper, or corporate endpoint policy blocking initial installation.
4. Private update repo, missing architecture asset, or missing checksum file causing update check failures.
5. Protected install directory, locked files from a running process, or low disk space breaking upgrades.

### Known Limitations and Legacy Regression

Final acceptance of Photoshop 2024, macOS Photoshop, complex customer templates, and RTL depends on customer environments. See the standalone verification report for packaging and fixture test coverage.

- [ ] Post-install Chinese-English offline image translation, editing/re-rendering, and export work.
- [ ] Existing model list loads and language pack entry works.
- [ ] Upgrades preserve personal files; uninstall removes only app-managed files.
- [ ] Window controls, default overlay, and navigation state work properly.
