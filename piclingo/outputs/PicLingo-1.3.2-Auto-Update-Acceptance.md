# PicLingo 1.3.2 Auto-Update Acceptance Report

Acceptance date: November 13, 2026. OS: Windows 11 x64.

## Live Release

- Published version: `1.3.2` at https://github.com/Tliam-cmd/PicLingo/releases/tag/v1.3.2 .
- Installer, blockmap, signed update manifest, and SHA256 files are uploaded and published.
- The installer SHA256 served by GitHub matches the locally built artifact.
- Anonymous fetching of the live manifest via the Electron network stack used by the client matched the local manifest byte-for-byte, and Ed25519 signature verification passed.

## Live Online Upgrade Test

1. Installed version 1.3.1 (with auto-update enabled) into an isolated installation folder with an isolated user data directory.
2. The client discovered `1.3.2` from the public GitHub feed and downloaded the real installer in the background.
3. Release signature and SHA512 checks passed, displaying release notes and the "Restart to Update" option.
4. Clicking "Restart to Update" silently installed the real NSIS package and relaunched into `1.3.2`.
5. Confirmed personal files and user data in the isolated test remained intact, and ran live image translation, translation editing, and export workflows after upgrade—all passed.
6. Cleaned up temporary test installs and restored original registry entries and shortcuts from snapshot.

Because the initial 1.3.1 test build had no publicly published blockmap, the updater fell back to a full background download as expected. Version 1.3.2 publishes a blockmap so future releases can use differential downloads.

## Local Machine Installation

The host machine's existing client completed its bootstrap upgrade from 1.1.0 to 1.3.2 in `%LOCALAPPDATA%\Programs\PicLingo`:

- Windows Apps & Features / uninstall entry shows `PicLingo 1.3.2`.
- Desktop shortcut points to the host's production installation directory.
- Temporary acceptance markers have been removed from the production installation directory.
- Post-upgrade image translation, text editing, and export passed on the host installation.
- Normal launch triggered automatic online update check; logs confirmed both current and latest versions are `1.3.2`.

## Auto-Update Behavior

Checks run 30 seconds after launch and every 4 hours afterward. New builds download in the background with progress and release notes. After download, users can restart to update immediately or defer to next launch. Before installing, the client re-checks active export jobs, file digests, and the release signature. Errors are recorded in the log.

Empty update URLs default to the built-in public feed; valid custom URLs and disabled auto-check preferences are preserved.

## Summary of Changes

- Updated the built-in update repository to the confirmed public repository `Tliam-cmd/PicLingo`.
- Switched the Windows release workflow to same-repository authorization for GitHub Actions build, manifest signing, and publishing.
- Added optional local Electron 45.3.1 distribution directory support for Windows builds to recover when downloads are blocked.
- Updated version numbers, lockfile root versions, and release notes to `1.3.2`.
- Preserved image translation, PSD logic, and UI assets; verified packaged HTML, CSS, and renderer scripts match source files byte-for-byte.

## Verification Summary

- Node tests: 23 passed.
- Python tests: 35 passed.
- Live `1.3.1 -> 1.3.2` online download, verification, restart install, data retention, and image workflow passed.
- Host `1.1.0 -> 1.3.2` bootstrap upgrade and image workflow passed.

## Subsequent Releases and Platform Limitations

For future releases, bump the version number, build and sign the update manifest, and publish a GitHub Release to the same repository—clients will detect it automatically.

Windows verifies update release signatures using the bundled public key; the installer remains without a commercial code-signing certificate, so initial manual downloads may show a SmartScreen prompt.

Production macOS auto-install still requires Developer ID signing and notarization. Acceptance of macOS Photoshop, Photoshop 2024, and complex customer PSDs continues on target hardware as planned.

For fully automated GitHub Actions builds and releases, repository administrators must configure the `PICLINGO_UPDATE_PRIVATE_KEY` secret. This release was built, signed, and uploaded locally, with the signing private key stored in the local user's private directory.

Installer SHA256: `c5ddfad8fbb12a8a3e8a2dcef7545aacb9933341fe6399876495c3b77f5441c3`.
