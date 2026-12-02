# PicLingo 1.2.0 User Guide

## Installation and Launch

On Windows, double-click `PicLingo-Setup-1.2.0.exe`, choose an installation folder, keep the "Desktop Shortcut" option checked, and launch from the desktop icon once finished. The installer bundles both processing engines and the offline Chinese-English models.

The Windows installer does not currently use a commercial code-signing certificate. If Windows SmartScreen displays an "Unknown publisher" warning, verify the SHA256 hash for this release first, confirm the file origin, and proceed via "More info -> Run anyway". If corporate policy blocks installation, contact your IT administrator.

On macOS, select the package matching your processor: Apple Silicon for M-series chips, Intel for Intel Macs. The minimum configured OS version is macOS 13. Open the DMG, drag PicLingo into Applications, and launch it from Applications. See the verification report for current Developer ID signing and Apple notarization status.

Before using the PSD module for the first time, install and launch Photoshop 2024, sign in, and complete its initial setup.

## Image Translation

The "Image Translation" tab in the sidebar continues to provide batch import, OCR, offline translation, translation proofreading, and export. Chinese-English models are bundled with the installer; other target languages can be downloaded under "Offline Language Packs".

The default white overlay opacity is 94%. You can still adjust it manually within the existing 70%-94% range in Settings. System translucent materials depend on OS transparency and accessibility settings; when unsupported, the compatible fallback background is used.

## PSD Export

1. Click "PSD Export" in the sidebar and select one or more PSD files, or drag and drop them into the window.
2. Import an XLSX workbook; if multiple worksheets exist, select the target worksheet.
3. Choose matching by English source text, by layer Key, or manual mapping, then click "Load Matches".
4. Review match status, translations per language, layer metadata, and unused entries.
5. Select target output languages, pick PNG, JPG, or PSD format, and configure naming rules and destination folder.
6. Click "Start Export", review any failed items or font/overflow warnings after completion, and click "Open Folder" to inspect results.

This mode uses Excel translations directly on editable Photoshop text layers. Translations are never machine-generated in PSD mode.

## Excel Format

| Key | en | de | fr | es |
|---|---|---|---|---|
| headline | Summer Sale | Sommeraktion | Soldes d'ete | Ofertas de verano |
| discount | Save up to 50% | Bis zu 50% sparen | Jusqu'a 50 % de reduction | Ahorra hasta un 50% |
| button | Shop Now | Jetzt einkaufen | Acheter | Compra ahora |

Language columns recognize aliases such as `en`, `EN`, `English`, and localized aliases defined in config. By default, matching runs on English source text; you can also name layers using `Key` values and switch to Key matching. Workbooks whose first column contains English source text are also supported.

Duplicate keys or source entries use the first occurrence with a warning. Empty translations and unmatched layers keep the original text. Formulas and error cells must be pasted as plain text before import.

## Fonts and Typography

- Hidden layers are skipped by default; you can opt to process hidden text in output settings, and original layer visibility is preserved.
- Layers whose original font is missing are skipped, with the missing font name recorded in the report.
- When the original font lacks glyphs for the target language, the module tries installed fallback fonts configured for that language. Expand "Font Settings" to edit fallback PostScript font names.
- When glyph coverage cannot be confirmed and no suitable fallback font is available, the original text is preserved and the reason is logged.
- Overflow defaults to warning ("Possible overflow"). Selecting "Shrink font size" attempts to fit text within the original text bounds or paragraph box; items still at risk at the minimum font size remain flagged.
- Complex mixed-style rich text is mapped by relative character spans, while Photoshop preserves original font, size, color, and alignment. Cross-language emphasis alignment should be verified manually.
- Embedded PSD/PSB smart objects are processed recursively; linked objects and other formats are reported as unprocessed.
- Arabic and Hebrew require enabling "Experimental RTL". Directionality, ligatures, punctuation, numerals, and customer fonts still require proof verification.

Original PSD hashes are verified before and after processing. If an input PSD is open with unsaved changes, the app prompts you to save or close it first. Processing happens on an in-memory copy, and duplicate output filenames are automatically numbered.

## Reports and Logs

The export folder contains the exported images/PSDs and `export-report_<job-id>.json`, which records successes, failures, text replacements, font fallbacks, unprocessed objects, and overflow check results.

Use "PSD Export -> View Logs" to open the run directory. Both "Settings -> Export Logs" and "Export Logs" on the PSD page create a ZIP archive containing image-translation error logs, PSD logs, and environment diagnostics.

On Windows, the default PSD log directory is `%APPDATA%\piclingo-system-glass\psd`, and the image translation log is `worker.log` in the parent folder. On macOS, the default location is `~/Library/Application Support/piclingo-system-glass/psd`. Development or test builds may use an isolated data directory; "View Logs" always opens the active directory.

After a timeout, check whether Photoshop is still executing or showing a dialog. `RECOVERY_REQUIRED.json` in the logs prevents further uncertain jobs from launching. Follow the recovery steps in the Dev and Release guide to avoid duplicate calls.

## Updates

You can configure a GitHub repository in Settings and enable update checks on startup. When a new release is found, "Download & Install" downloads the platform-specific installer, verifies its SHA256 hash, and launches the installer.

The current updater reads anonymously accessible GitHub Releases. Access to a private build repository and the client update feed must be configured separately; see the verification report for the current release feed status.
