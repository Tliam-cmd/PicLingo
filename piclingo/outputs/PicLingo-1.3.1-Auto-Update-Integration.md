# PicLingo 1.3.1 Auto-Update Integration

## Client Workflow

The app checks for updates 30 seconds after startup and every 4 hours thereafter. When a newer version is found, it downloads in the background, displays release notes upon completion, and offers "Restart to Update" or "Update on Next Launch". Installation is blocked while an image or PSD job is running. Network and verification failures are logged while normal app features continue working.

Version 1.3.1 embeds the target release repository `Tliam-cmd/PicLingo-Releases`. New installations use this built-in feed. Empty feed settings from older installs automatically migrate to the built-in feed while preserving the user's opt-out of auto-check and any valid custom URL.

At the time of 1.3.1, the public release repository was not yet reachable; live online publishing and cross-version online installs remained pending verification. The existence of this document and local installers does not indicate that live online updates are active. Legacy 1.1.0 clients require a one-time bootstrap upgrade to gain this auto-update capability.

## Changes and Rationale

| File | Change and Rationale |
|---|---|
| `modules/psd-export/packaging/updates.cjs` & UI copy | Loads built-in feed URL and migrates empty update settings; adds Windows release-signature verification while retaining background download, job guards, digest re-checks, and Authenticode verification |
| `release-signature.cjs` & UI copy | Uses Node's native `crypto` module to verify Ed25519 signatures binding version, platform, architecture, and SHA512 digest |
| `release-channel.json`, `update-public-key.pem` | Stores the target release repository and trusted public key; client needs no repository token |
| `after-pack.cjs` | Writes the built-in feed and public key into the app's packaged release policy |
| `sign-release.cjs` | Verifies real installer digest and file size before signing the update manifest prior to release |
| `build-nsis.cjs`, `build-mac.py` | Switches update feed config to `release-channel.json`, supporting HTTPS URL override via environment variable |
| `build-all-windows.ps1` | Syncs the new signature verification module to keep full builds reproducible |
| `windows-release.yml` | Provides cloud build, manifest signing, draft upload, and publish workflow; refuses to overwrite existing versions |
| `package.json`, `package-lock.json` (UI & build) | Unified version to `1.3.1` with dependency versions unchanged |
| `release-notes.md` | Documents user-facing changes for this release |
| `tests/release-signature.test.cjs` | Tests signing, cache tampering detection, default feed migration, and release CLI |

UI HTML, CSS, icons, image translation code, and PSD business logic were not modified.

## One-Time Pre-Release Setup

1. Create a public binary release repository `Tliam-cmd/PicLingo-Releases` and confirm anonymous access works.
2. Place `windows-release.yml` at `.github/workflows/piclingo-windows-release.yml` on the source repository's default branch. Both `piclingo/` subdirectory and repo-root layouts are supported.
3. In the private source repository's Settings -> Secrets and variables -> Actions, add `PICLINGO_RELEASE_TOKEN` using a fine-grained token scoped solely to the public release repo with Contents read/write permissions. The token is used only by CI to upload release assets.
4. Add `PICLINGO_UPDATE_PRIVATE_KEY`. The private key is stored locally at `%LOCALAPPDATA%\PicLingoReleaseKeys\update-ed25519.pem`; paste its contents only into the GitHub Secret. Back up this private key securely—clients bundle only the matching public key. Never commit private keys or tokens to source control, public repos, or chat.
5. If using a commercial Windows code-signing certificate, also configure `WIN_CSC_LINK`, `WIN_CSC_KEY_PASSWORD`, and variable `PICLINGO_PUBLISHER`, keeping a consistent publisher identity.

On Windows, release-signature verification validates update payloads published by this toolchain. Without a commercial certificate, installers may still trigger SmartScreen or endpoint security prompts; release signatures do not substitute for OS certificate reputation.

macOS automatic installation still requires a stable Developer ID signing identity and notarization. Existing macOS workflows and signing configs remain applicable; production macOS auto-install cannot be guaranteed until Apple Developer credentials are supplied.

## Per-Release Steps

1. Bump the app version, sync root package versions in lockfiles, and update `release-notes.md`.
2. Commit source changes and confirm automated tests pass.
3. Push a `piclingo-v<version>` tag or manually trigger `Release PicLingo Windows` in Actions.
4. CI verifies that the release repo is publicly downloadable, the private key matches the bundled public key, and the tag matches the app version, then builds and tests.
5. CI signs the files referenced in `latest.yml`, uploads the installer, blockmap, and manifest to a draft Release for that version, and publishes once all uploads succeed.
6. Check for updates from an older client; confirm download reaches 100%, release notes appear, and restart installs the new version. Verify user settings, image translation, PSD export, and desktop shortcuts.

If a local build environment is ready, run `build-nsis.cjs`, set `PICLINGO_UPDATE_PRIVATE_KEY_FILE` to the private key above, and run `sign-release.cjs outputs/windows-<version>`. Upload only the signed manifest and its matching files.

To roll back a release, publish the fixed older application code under a higher version number. Clients forbid automatic downgrades, so pointing the remote manifest to an older version will not roll back installs.

## Acceptance and Limitations

- Auto-check schedule, progress, logs, deferred choice, and busy-task guards are covered by tests.
- Live `electron-updater` downloaded the real installer over isolated local HTTPS and verified the release signature; tampered signatures were rejected.
- Certificate exemption in isolated network tests exists strictly inside the test process; production clients enforce HTTPS.
- Live GitHub publishing, cross-version online install, and production macOS auto-install await external publishing setup.
- Logs reside at `updates/update.log` in the user data directory and can be exported from Settings.

## Legacy Regression Checks

- Image import, OCR, translation, editing, and export.
- Offline language pack listing and download digest verification.
- PSD and Excel import, matching, batch export, and failure reports.
- Default 94% overlay, manual slider range, and glass styling.
- Install path, personal files, user preferences, and desktop shortcuts.

## Top 5 Potential Failure Points

1. Release repository does not exist, remains private, or has no published Release, causing client checks to fail and log errors.
2. CI private key does not match the client's bundled public key, causing build preflight or client verification to reject the release.
3. Installer and manifest come from different builds, causing release-tool or client SHA512 verification failure.
4. Mismatch among git tag, app version, and manifest version, causing CI to abort or clients to skip the update.
5. Missing signing credentials, OS security software blocks, or unnotarized macOS builds blocking installation—troubleshoot via logs and OS prompts.
