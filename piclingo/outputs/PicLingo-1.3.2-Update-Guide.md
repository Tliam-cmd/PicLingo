# PicLingo 1.3.2 Update Guide

## Everyday Usage

The app automatically checks for updates 30 seconds after startup and every 4 hours thereafter. New versions download in the background; once complete, release notes are displayed and you can click "Restart to Update" to install immediately or "Update on Next Launch" to defer. Installation is refused while an export job is running and can be triggered again once the job finishes.

In Settings, you can manually check for updates, monitor download progress, and export logs. Update failures are recorded in `updates/update.log` inside the user data directory while image translation and PSD export continue working normally.

The built-in update repository is `Tliam-cmd/PicLingo` (the public project repository). Legacy installs with an empty update URL automatically adopt the built-in feed, while preserving any valid custom URL and the user's opt-out of automatic checks.

Existing 1.1.0 clients need a one-time manual upgrade to a newer build to enable in-app updates. Latest releases are published at https://github.com/Tliam-cmd/PicLingo/releases/latest .

## Changes in This Release

- Updated `release-channel.json` to use the public repository `Tliam-cmd/PicLingo`, so clients require no manual update URL setup.
- Updated the Windows release workflow to upload assets using the repository's own `GITHUB_TOKEN`, eliminating cross-repository token configuration.
- Added optional `PICLINGO_ELECTRON_DIST` support in `build-nsis.cjs` so builds can use a verified local Electron distribution directory when downloads are blocked.
- Synced app version and lockfile root versions to `1.3.2` and updated release notes.

UI visuals, image translation, and PSD business code remain unchanged.

## Publishing Future Releases

Bump the app version and update release notes, build the installer, and generate an Ed25519 signature over the real installer digest in `latest.yml`. Upload the installer, blockmap, and signed manifest to a new GitHub Release, and publish only after all assets finish uploading.

The public repository distributes binaries while the client's bundled public key verifies release signatures. The signing private key stays locally at `%LOCALAPPDATA%\PicLingoReleaseKeys\update-ed25519.pem` and must be backed up securely; never distribute the private key to clients.

For fully automated cloud releases, a repository administrator must configure `PICLINGO_UPDATE_PRIVATE_KEY` in GitHub Actions Secrets with the signing private key above. The `Release PicLingo Windows` workflow checks that it matches the client's public key. Never commit private keys or access tokens to the repository or share them in chat.

Clients forbid automatic downgrades. To roll back code changes, publish the restored business code under a higher version number.

## Signing and Platform Status

Windows verifies update payloads with Ed25519 release signatures and SHA512 digests. The installer is not currently commercially code-signed, so initial manual installation may trigger a SmartScreen warning.

Production macOS auto-install still requires Developer ID signing and notarization. macOS Photoshop and experimental RTL typography also remain pending verification on target hardware with customer samples.

## Legacy Regression Checks

- Image import, OCR, translation, text editing, and export.
- Offline language packs and download digest verification.
- PSD and Excel import, matching, export, and failure reports.
- Default overlay opacity, manual adjustment, and existing glass visuals.
- User files, preferences, and desktop shortcuts.

## Live Release Acceptance

Version 1.3.2 is live and has passed real online restart-to-update verification from 1.3.1 to 1.3.2. The local host's existing 1.1.0 installation also completed its one-time bootstrap upgrade and now checks for updates automatically on launch. See `PicLingo-1.3.2-Auto-Update-Acceptance.md` in this directory for detailed results.
