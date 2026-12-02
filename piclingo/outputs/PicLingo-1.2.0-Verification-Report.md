# PicLingo 1.2.0 Verification Report

Verification date: November 13, 2026. Cloud build commit: `38adf43a8b2e7361340a9a11a754c690cf995421`.

## Installers and Actual Checks

| Deliverable | Actual Result |
|---|---|
| Windows x64 EXE | Final installer generated; passed embedded payload check, fresh install, 1.1 upgrade, both functional workflows, and user-file preservation on uninstall |
| Mac Apple Silicon DMG | Built on native `macos-15` ARM runner; strict code-signing verification, frozen backend Excel import, and real app image workflow passed |
| Mac Intel DMG | Built on native `macos-15-intel` x64 runner; strict code-signing verification, frozen backend Excel import, and real app image workflow passed |
| Mac Photoshop export | Pending verification on customer device; cloud runners do not have licensed Photoshop installed |
| Photoshop 2024 (25.x) | Pending verification in customer environment; local Windows test used Photoshop 2020 (21.2.12) |

macOS launch and workflow checks ran with a hidden window. When cloud transparency effects are disabled, the compatible background is selected; vibrancy and window button appearance on customer desktops still require on-site inspection. The local Windows test machine also had OS transparency disabled, so the compatible background was verified while leaving user OS settings untouched.

Build runs, source code, and the draft PR are available in the authorized repository:

- [Cloud Dual-Arch Build](https://github.com/Tliam-cmd/PicLingo/actions/runs/43284627771)
- [Source Commit](https://github.com/Tliam-cmd/PicLingo/commit/38adf43a8b2e7361340a9a11a754c690cf995421)
- [Draft PR](https://github.com/Tliam-cmd/PicLingo/pull/1)

## Windows Test Environment

Windows 11 25H2 (build 26200), x64. Python 3.12.10, Electron 45.3.1, Photoshop 2020 (21.2.12). Photoshop version differences are logged; setting `photoshop.strict_version=true` enforces major version 25.

## Test Results

| Check | Result and Evidence |
|---|---|
| Python unit tests | 32 passed, including rejection when Excel/PSD changes after match confirmation. `modules/psd-export/release/unit-v1.2.log` |
| Node platform, material, contrast, and updater tests | 10 passed. `release/node-tests.log` |
| Core Photoshop physical tests | 17 passed. `tests/acceptance-20261113-021316/acceptance.json` and `release/legacy-psd-regression.log` |
| Advanced Photoshop physical tests | 8 passed, re-run on final source. `release/acceptance-v12-20261113-025918/summary.json` |
| Final Windows installer | Both fresh install and 1.1 upgrade passed legacy image UI and new PSD UI; uninstall preserved personal files. `release/installer-qa-20261113-025701` |
| Model source and integrity | Downloaded from official pinned Argos URLs; archive and model digests verified. `release/models-probe.log` |
| Module copy consistency | UI module copy matches standalone controller, renderer, updater, and smoke entry file-by-file |
| Scope of existing file changes | 8 baseline files modified; hashes of original `app.js`, `engine.py`, and `worker.py` remain identical |
| Log export | Real ZIP generated containing PSD and image worker logs. `release/logs-smoke/diagnostic-logs.zip` |
| Update check and digest logic | Passed against local controlled HTTP mock; production remote release feed pending configuration |

The 17 core tests cover 1-layer, 3-layer, English-first-column variant, alternate-header variant (`alt-headers-variant.xlsx`), Key matching, hidden skip/include, embedded smart-object text, missing font skip/error, duplicate/empty/unmatched handling, corrupt PSD, strict version rejection, open-document protection, state restoration, real busy timeout, and pre/post document protection.

The 8 advanced tests cover PNG, JPG, editable PSD, rich-text font/size/color preservation, point-text and paragraph-text shrinking, manual mapping, multi-file x multi-language with single-item failure continuation, and Japanese glyph coverage with font fallback.

Installer QA validated live UI import, offline OCR/translation, translation editing and re-rendering, collision-free repeated export, 50-item language list, plus PSD selection, Excel import, matching, German export, 94% overlay default, and image-page state preservation. Tests ran in an isolated installation directory with system registration and desktop shortcut creation disabled by test flags; interactive installs retain the desktop shortcut option.

## macOS Build Evidence

Both architectures used Python 3.11 with separate natively frozen backends and pinned dependency versions. Logs confirm `codesign --verify --deep --strict` passed for both, with each app `valid on disk` and satisfying its Designated Requirement.

Both builds launched the packaged app after packaging, completing Chinese OCR, Chinese-English offline translation, UI image decoding, edit/re-render, and two non-overwriting exports. The frozen PSD backend also imported the sample XLSX and detected three target languages. Results, console logs, and screenshots are saved in the corresponding Actions artifacts.

Successful native macOS builds confirm that the backends and client run in the cloud environment. Photoshop Apple Events authorization, PS 25 text descriptor behavior, customer fonts, real wallpaper appearance, and customer originals still require physical Mac self-testing. Delivered macOS scripts retain the `[Pending macOS verification]` label to indicate Photoshop acceptance status.

## Signing and Release Status

- The Windows installer currently has no commercial Authenticode signature and may trigger Unknown Publisher or SmartScreen warnings.
- macOS apps use ad-hoc signing; signature integrity checks passed. Developer ID signing and Apple notarization have not yet been run and require customer Apple Developer credentials.
- Auto-update code supports version discovery, architecture-matched download, and SHA256 verification against public GitHub Releases. The current repository is private and a production update feed has not yet been configured or published.
- A complete Windows from-source build script is provided; this installer was built incrementally reusing the existing native OCR backend and a freshly frozen PSD backend. A clean-directory end-to-end rebuild remains to be run separately.

## Known Limitations and Customer Acceptance

1. Customer-provided real PSDs, Excel workbooks, exact Photoshop 25 version, and macOS/chip specs have not yet been supplied; current fixtures are internally authored editable text PSDs.
2. Existing OCR language capabilities remain unchanged (Chinese-English OCR sources, with other target languages served by language packs). PSD translations come from Excel.
3. Rich-text styles map by relative character spans; emphasis alignment across languages requires manual review.
4. Overflow detection is geometric. Point text uses original layer bounds as reference; special warps and complex layouts require designer inspection.
5. Embedded PSD/PSB smart objects are handled recursively; linked and other formats are logged as unprocessed.
6. Experimental RTL support has been added; Arabic/Hebrew ligatures, mixed punctuation, numerals, and customer fonts await proof verification.
7. Pre-existing user modal dialogs require user interaction; suppressible prompts are silenced during execution. After a timeout, synchronous Photoshop tasks may continue running—check the recovery marker and job results.

## Legacy Regression Checklist

- [x] Legacy Python engine, worker, and original `app.js` preserved verbatim.
- [x] Image UI import, OCR, offline Chinese-English translation, and translated preview display.
- [x] Re-rendering image after editing translation text.
- [x] Repeated exports generate distinct filenames.
- [x] Language list loads 50 entries.
- [x] Switching to PSD page and back preserves image page state.
- [x] Both entry workflows work after fresh Windows install and upgrade.
- [x] Uninstall preserves test user files.
- [x] Legacy image workflow passed cloud checks on both macOS architectures.
- [ ] Customer manual inspection of system glass, window dragging, and titlebar buttons across wallpapers.
- [ ] Customer Photoshop 2024 acceptance on macOS and Windows with templates, complex originals, and RTL proofs.
- [ ] Production code signing, notarization, and live update feed release acceptance.

See `PicLingo-1.2.0-Dev-and-Release.md` for per-stage runbooks, acceptance checklists, and top 5 failure modes. Installer checksums are located in their accompanying `.sha256.txt` files.
