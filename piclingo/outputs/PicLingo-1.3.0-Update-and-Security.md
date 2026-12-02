# PicLingo 1.3.0 Update and Security Hardening Notes

## Installation and Features

Windows uses `PicLingo-Setup-1.3.0.exe`. The installer has been migrated to NSIS while retaining custom install directory selection, desktop shortcuts, and per-user installation. Upgrading from legacy C# installer versions reads the previous installation path and migrates app-managed files. Uninstallation removes app files based on the file manifest while preserving personal files in the same directory and the user data directory.

Windows shortcuts retain the original main-process AppUserModelID (`PicLingo.Desktop`) to preserve taskbar grouping identity. The new NSIS installation registers a fixed dedicated GUID and cleans up legacy uninstall registry entries after migration.

Before installation, the installer inspects the target directory and legacy product identity, refuses to write into non-empty directories without a recognized product manifest, and checks for filename collisions between new app files and personal files, preserving legacy file-protection guarantees.

On macOS, choose the matching 1.3.0 DMG for Apple Silicon or Intel and drag PicLingo into Applications. Update ZIPs, blockmaps, and `latest-mac.yml` are published for the update server. Update metadata for the two architectures is stored in separate directories to avoid overwriting each other.

Image translation, OCR, offline language packs, translation proofreading, and PSD export entries are preserved. Default white overlay opacity remains 94%, with the existing slider range and saved user selection intact. Original CSS, icons, and image processing algorithms remain unchanged. Update settings add provider selection, progress display, release notes, and install timing options using existing UI components.

## Resolution of the 8 Audit Findings

| Finding | What Changed | Why |
|---|---|---|
| H01 Update publisher verification | Integrated `electron-updater` 6.8.12 bound to the bundled signing policy, re-verifying SHA512 before install. Windows validates Authenticode status and publisher with literal encoded arguments | Prevents execution after tampering with files and co-located digests. Explicitly disables auto-install when no production signing policy is present |
| H02 PSD file permissions | Main process registers picked/real dropped files and output folders, re-verifying real paths before processing. Standard PSD requests reject `logs`; log export uses a dedicated save dialog and internal authorization | Prevents bypassing file-picker and log-save dialogs |
| M01 Request boundaries | Action/field allowlists, validation of paths, types, languages, manual mappings, and total sizes; max 4 PSD service processes; 8 MB request limit; Excel archive entry count and decompressed size caps | Prevents oversized or abusive requests from exhausting main-process resources |
| M02 Update lifecycle | Separated check, download, and install; re-checks active image/PSD tasks before install and blocks new tasks while preparing install. Errors write to a rotating log | Keeps current work usable during background downloads and failures |
| M03 Build dependencies | Overrode affected `minimatch` 7-10 instances to `11.0.1` while keeping other major versions; committed build lockfile | Fixes advisory-affected build dependencies while maintaining call compatibility |
| M04 Language pack sources | Manually handles up to 5 same-origin HTTPS redirects with size limits; added SHA256 hashes for verified Chinese-English archives. Remaining entries keep structure validation and log missing digests | Strengthens source security and integrity of verified models while keeping the legacy language-pack flow |
| L01 Production debug surface | Disables DevTools in production launches; smoke test flags require development mode or an isolated acceptance marker | Narrows test/debug entry points in production builds |
| L02 Dependency and version pinning | Unified app and lockfile versions to `1.3.0`; Windows/macOS builds use committed npm lockfiles and `npm ci` | Ensures reproducible dependency graphs |

The language pack index contains 100 entries, of which 2 have verified archive digests in this release. The remaining 98 continue to use same-origin HTTPS downloads and archive structure validation; full content digests depend on verifiable upstream checksums.

## Modified Files and Rationale

| File or Directory | Purpose |
|---|---|
| `outputs/PicLingo-Liquid-Glass/electron/main.cjs` | File authorization, scoped IPC, startup checks, update lifecycle, and production debug guards |
| `electron/preload.cjs` | Real drag-and-drop registration, restricted update APIs, status subscriptions, and callback validation |
| `electron/backend.cjs` | Validation of proofread data types and total payload bounds |
| `index.html` | Functional update controls and update modal using existing styles only |
| `package.json`, `package-lock.json` | Pinned production update dependencies and version |
| `modules/psd-export/security.cjs` | Centralized PSD request and file authorization checks |
| `modules/psd-export/electron.cjs`, `service.py` | Concurrency caps, internal log authorization, Excel size bounds, and update log export |
| `modules/psd-export/renderer/settings.js` | Update feed config, status, progress, plain-text release notes, and immediate/deferred install |
| `modules/psd-export/packaging/updates.cjs` | Scheduled checks, controlled downloads, signing checks, cache re-verification, error logs, deferred state |
| `packaging/verify-signature.cjs`, `.ps1` | Windows signature verification using encoded literal arguments for paths and publisher without shell interpolation |
| `packaging/build-nsis.cjs`, `after-pack.cjs`, `migration.nsh`, `Maintenance.cs` | NSIS packaging, legacy install migration, manifest-based uninstall, and user-file preservation |
| `packaging/build-all-windows.ps1` | Builds both native backends and the NSIS installer from source |
| `packaging/build-mac.py`, npm build config/lock, `macos-release.yml` | Native dual-architecture builds, update ZIP/metadata, signing config, and cloud acceptance |
| `work/app/worker.py`, `work/assets/language-index.json` | Model download origin and digest checks |
| New or updated tests | Cover IPC authorization, special-character signature paths, update states, and language pack downloads |

The desktop controller, security, renderer, updater, and signature scripts from the standalone module are synced to the UI module copy. Original `app.js`, `styles.css`, PSD page CSS, icons, and `work/app/engine.py` remain untouched.

## Using Auto-Update

In Settings, choose GitHub Releases or an HTTPS URL and enter the update source. Clicking "Check for Updates" saves the configuration and runs an immediate check. When auto-check is enabled, the first check runs 30 seconds after startup and repeats every 4 hours.

Production-signed builds download new versions in the background and display progress plus plain-text release notes in Settings. Once downloaded, "Restart to Update" and "Update on Next Launch" options appear.

Choosing "Restart to Update" re-checks running tasks, cached digest, and signature, stops backends, runs a silent install, and launches the new version. If an image or PSD job is running, it prompts you to wait.

Choosing "Update on Next Launch" keeps the current session running. On the next startup check, the deferred version is restored, its cache and signature are re-verified, and installation proceeds. If offline or a job is already running, the current version continues running and the deferred record is kept for the next launch. Subsequent scheduled checks during a normal session keep downloading/displaying status while honoring the deferred choice.

Update checks, interrupted downloads, digest mismatches, and signature failures are logged to `updates/update.log` in the user data directory, rotating once the log exceeds 2 MB. Exported diagnostic ZIPs include update logs. Failure states appear in the existing status area.

## Update Feed Configuration

For GitHub feeds, enter `owner/repo` using stable release tags such as `v1.3.1`. The client checks anonymously accessible Releases; a private source repository can be paired with a separate public release repository or controlled update service. Never embed repository management tokens in client config.

For HTTPS feeds, enter a directory URL such as `https://updates.example.com/piclingo/stable/win-x64/` (replace this example domain with your actual release host). Separate `win-x64`, `mac-arm64`, and `mac-x64` directories are recommended. Only HTTPS URLs are accepted; embedded credentials, query strings, and fragments are rejected, and redirects must remain HTTPS.

Builds can bake in a default URL via `PICLINGO_UPDATE_URL`. Runtime settings allow switching providers. Regardless of download location, publisher verification continues to enforce the signing policy bundled inside the installed app.

## Windows Build, Signing, and Release

Run from the `piclingo` directory of the source archive. Requires Python 3.12, Node.js 22.12+, network access, and the Windows .NET Framework compiler.

```powershell
& modules/psd-export/packaging/build-all-windows.ps1
```

Outputs are written to `outputs/windows-1.3.0/`, including the NSIS installer, `.exe.blockmap`, and `latest.yml`. Archive the final installer alongside these metadata files.

For signed builds, set `WIN_CSC_LINK` (or `CSC_LINK`), certificate password `WIN_CSC_KEY_PASSWORD` (or `CSC_KEY_PASSWORD`), and `PICLINGO_PUBLISHER` matching the certificate's publisher name. Supply a P12 path/Base64 or integrate with an enterprise signing service, keeping private keys in a restricted environment.

Unsigned installers can usually be installed manually, though SmartScreen or Unknown Publisher prompts (or corporate policy blocks) may appear. The signing policy in this unsigned build explicitly blocks automatic download/install of updates while keeping update checks and normal app features operational. Only production-signed builds activate the full auto-install chain.

## macOS Cloud Build, Signing, and Notarization

GitHub Actions builds separately on native `macos-15` (ARM64) and `macos-15-intel` (x64) runners. Windows users can trigger workflows and download artifacts from the Actions page while GitHub supplies the macOS environment.

The active development branch `codex/piclingo-mac-1.2.0` has been updated to version 1.3.0; pushing to it triggers automated builds. Before using manual `Run workflow`, commit or merge the code and workflow into the default `main` branch, then select the target branch. Builds can also be produced directly from the delivered source ZIP.

Push builds produce ad-hoc signed DMGs/ZIPs, update metadata, and checksums. Production signed builds require an Apple Developer Program account, a Developer ID Application certificate, and its private key. macOS auto-update requires a consistent production signing identity, and customer distribution requires Apple notarization.

Configure these repository Actions Secrets, then manually run `Build PicLingo macOS` with `signed` enabled:

| Secret | Value |
|---|---|
| `MAC_CERTIFICATE_P12_BASE64` | Base64-encoded Developer ID Application P12 with private key |
| `MAC_CERTIFICATE_PASSWORD` | P12 password |
| `APPLE_ID` | Apple ID for notarization |
| `APPLE_TEAM_ID` | Apple Team ID |
| `APPLE_APP_SPECIFIC_PASSWORD` | Apple app-specific password |

The build script verifies credentials, enables hardened runtime, signs native backends and the app bundle, notarizes the app, then submits, staples, and validates the final DMG. The ZIP contains the signed app bundle. Final checksums are computed after signing and notarization finish.

Cloud verification covers Excel import via the frozen PSD backend, the legacy image UI workflow, and strict code-signing verification. Final distributables enforce production restrictions; an isolated acceptance copy preserving framework symlinks is created, tagged with the test marker, and re-signed solely for workflow verification.

See `PicLingo-1.3.0-Verification-Report.md` for actual signing, notarization, and cloud results. Cloud runners have no licensed Photoshop, so Photoshop 2024 and macOS Photoshop permissions, customer fonts, and real PSDs still require verification on customer hardware.

## Complete Release Process

1. Bump app and build package versions, update lockfiles, commit changes, and write release notes.
2. Run Python, Node, signature-path, and download/install boundary tests, and re-run `npm audit` across UI, runtime, and build lockfiles.
3. Build NSIS on Windows and DMGs/ZIPs on both macOS runners; verify signatures, notarization, versions, and manifests.
4. Validate image translation, language packs, proofreading, PSD export, window behavior, and user-file preservation; run update acceptance from an installed older version.
5. Upload binaries, blockmaps, and `latest` metadata to a staging HTTPS directory or controlled test release repo. Note that GitHub Draft Releases are invisible to standard clients.
6. Verify startup delay, scheduled checks, progress, logs, deferred install, restart install, offline handling, corrupt cache, bad digest, invalid signature, and busy-task guards.
7. Once verified, publish the production tag/Release, or upload versioned HTTPS assets first and switch `latest.yml`/`latest-mac.yml` last.
8. Archive the source commit, complete lockfiles, SHA256/SHA512 digests, signing identities, and acceptance report. Publish multi-arch macOS metadata to separate directories; a single GitHub Release requires merged architecture metadata or a verified Universal package.

## Rollback Procedure

The client enforces a strict no-downgrade policy. Standard recovery rebuilds the last known-good code under a higher version number signed with the same publisher identity (e.g., publishing `1.3.2` after reverting faulty code).

If an incident occurs, pause or withdraw the faulty update metadata/Release first to halt further downloads. Clients that already cached the pending update must be handled separately, as remote removal does not clear local caches.

For emergency manual rollback, stop active jobs, back up user data, and restore using archived installers. Because the legacy 1.2.0 C# installer uses a different identity from NSIS, uninstall NSIS first, confirm personal files are preserved, and install the legacy package into a clean or separate app folder. Restore the matching user config backup while keeping images, PSDs, and export folders intact.

User data lives at `%APPDATA%\piclingo-system-glass` on Windows and `~/Library/Application Support/piclingo-system-glass` on macOS. The actual update cache path is logged in `updates/update.log`, and deferred state is stored in `updates/deferred.json`.

## Current Limitations

Signing credentials and a production release URL are not configured in this release. The Windows package has no commercial code signature and macOS builds are ad-hoc signed without Apple notarization, so auto-install is explicitly disabled. Full auto-update activates once production signing is configured and end-to-end upgrade acceptance is completed.

The remaining 98 language packs lack verifiable upstream digests. Photoshop 2024, macOS Photoshop, complex rich text, and experimental RTL remain subject to customer sample verification.

## Top 5 Potential Failure Points

1. Missing update metadata on the server, mixed architecture directories, or stale CDN caches preventing version discovery.
2. Mismatched Windows publisher name, macOS Team ID, certificate, or notarization credentials causing signature rejection.
3. Network interruptions, rewriting proxies, or storage servers lacking required download features triggering update errors.
4. Photoshop, image jobs, or antivirus software locking application files during installation or native worker shutdown.
5. Differences in legacy installer migration, manual downgrade paths, or corporate endpoint policies requiring verification of install paths and personal-file retention.
