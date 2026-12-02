# PSD Export - 1.3.0

Version 1.3.0 completed desktop request authorization, log-saving boundaries, update signing policy, and the NSIS migration. See `outputs/PicLingo-1.3.0-Update-and-Security.md` and the corresponding verification report (`outputs/PicLingo-1.3.0-Verification-Report.md`) for current security, build, release, and limitation details. Run `packaging/build-all-windows.ps1` or `packaging/build-mac.py` for full builds.

The 1.2.0 and Stage 1 sections below are retained as historical documentation.

## Current Version

Version 1.2.0 added a dedicated desktop PSD entry point, text-layer and Excel matching, batch multilingual export, font fallback, overflow checks, PNG/JPG/PSD export, and experimental RTL support. The original image translation engine retains its original files and processing algorithms.

For complete usage, build, release, and acceptance status, see `PicLingo-1.2.0-User-Guide.md`, `PicLingo-1.2.0-Dev-and-Release.md`, and `PicLingo-1.2.0-Verification-Report.md` under `outputs/`. Stage 1 delivery records (full source archive and verification report) are kept as historical reference.

The Photoshop version actually verified on Windows is Photoshop 2020 (21.2.12). Exact compatibility with Photoshop 2024 and macOS Photoshop requires verification on customer hardware. See the verification report for actual cloud results of the dual-architecture macOS builds and the legacy image workflow.

Desktop user configuration is stored at `psd/config.json` inside the user data directory and starts as `{}`. Page settings take precedence; other fields merge with the default `config.json` in this directory. macOS application path, language aliases, fonts, timeouts, and nesting depth are all configurable. After matching is confirmed, PSD and Excel digests are re-verified before export.

If a timeout or unexpected exit occurs, inspect Photoshop, the job logs, and `runs/RECOVERY_REQUIRED.json` first. Once you confirm Photoshop has finished running the script, rename and archive the recovery marker, then run diagnostics. Keep the corresponding run folder for troubleshooting.

## Stage 1 Historical Delivery Record

A standalone CLI module that takes a PSD file, an XLSX workbook, and a target language, and exports an original-size PNG using native local Photoshop rendering.

All files added in this stage reside under `modules/psd-export/`. Existing application source code, UI, stylesheets, and installers remained untouched. The default 94% overlay change was scheduled for Stage 3.

The physical Windows environment was Windows 11 25H2 (build 26200) with Photoshop 2020 (21.2.12) installed. Photoshop 2024 (25.x) remains pending physical testing. macOS adaptation, self-test scripts, and diagnostics are all marked as pending physical macOS verification.

## Directory Structure

```text
psd-export/
|- cli.py                       CLI entry point, isolated jobs, logging, and timeouts
|- excel_map.py                 Excel detection and entry matching
|- config.json                  Default configuration
|- requirements.txt             Pinned dependency versions
|- adapters/
|  |- windows.ps1               Windows COM bridge (UTF-8 with BOM)
|  `- macos.applescript         [Pending macOS verification] Apple Events bridge
|- photoshop/
|  `- shared.jsx                Shared ES3 business script (macOS verification pending)
|- diagnose-mac.command         [Pending macOS verification] Standalone diagnostics
|- selftest-mac.command         [Pending macOS verification] Minimal pipeline self-test
|- MAC-selftest.md              10-minute macOS self-test and feedback form
|- samples/
|  |- make_excel.py             Generates three Excel template variants
|  `- test-samples/             1-layer/3-layer PSDs, Excel files, generated PNGs
|- dependencies/                Offline universal Python wheels
|- tests/
|  |- test_core.py              Excel and core validation tests
|  |- windows_acceptance.py     Physical Photoshop acceptance tests on Windows
|  `- legacy-baseline.json      Legacy source hash baseline
|- runs/                        Per-job isolated logs and reports
|- stage1-full-code.md          Historical Stage 1 file tree and full source listing
`- stage1-verification.md       Historical Stage 1 verification results and open items
```

## Windows Dependency Setup

Requires Python 3.10+ and a licensed, interactively runnable installation of Photoshop. Open PowerShell in this module directory and run the following commands. A `.venv` environment is already prepared on the local development machine and can be used directly.

```powershell
python -m venv .venv
& .\.venv\Scripts\python.exe -m pip install --no-index --find-links .\dependencies -r .\requirements.txt
& .\.venv\Scripts\python.exe .\cli.py --diagnose
```

If Photoshop is not installed, install and sign in to Photoshop 2024 via Adobe Creative Cloud, launch it manually once to finish first-run setup, and then run diagnostics. If only another Photoshop version is available, you can run a compatibility pre-check first; version differences are recorded in the log. To restrict acceptance strictly to 25.x, set `photoshop.strict_version=true`.

When multiple versions coexist, the default COM registration may point to a different version. Diagnostics print the actual version detected, and you can specify a registered `windows_progid` in config. Installing this module alone does not provide Photoshop rendering capabilities.

## Single-Command Export

Run the following commands from this module directory. `--out` must point to a file that does not yet exist; parent directories are created automatically.

```powershell
& .\.venv\Scripts\python.exe .\cli.py --psd '.\samples\test-samples\minimal-test-1layer.psd' --excel '.\samples\test-samples\translation-template.xlsx' --lang de --out '.\results\minimal-test_de.png'
```

Verify the single-layer sample first, then run the 3-layer sample:

```powershell
& .\.venv\Scripts\python.exe .\cli.py --psd '.\samples\test-samples\multi-layer-test-3layers.psd' --excel '.\samples\test-samples\english-first-col-variant.xlsx' --lang de --out '.\results\multi-layer-test_de.png'
```

## macOS Usage

[Pending physical macOS verification] Read `MAC-selftest.md`. The invocation layer uses `/usr/bin/osascript` to send JavaScript source text to the target application via AppleScript, then loads the shared ExtendScript file using `$.evalFile(File(...))`. This avoids mixing HFS file paths and POSIX file aliases.

```bash
python3 -m venv .venv
.venv/bin/python -m pip install --no-index --find-links dependencies -r requirements.txt
.venv/bin/python cli.py --psd 'samples/test-samples/minimal-test-1layer.psd' --excel 'samples/test-samples/translation-template.xlsx' --lang de --out 'results/minimal-test_de.png'
```

## Creating Test Fixtures

The delivery package includes editable PSDs and matching Excel files. To regenerate them, output to a new directory to avoid overwriting existing samples.

```powershell
& .\.venv\Scripts\python.exe .\samples\make_excel.py --out-dir '.\samples\new-test-dir'
& .\.venv\Scripts\python.exe .\cli.py --make-fixture '.\samples\new-test-dir'
```

The PSDs are generated by Photoshop with 1 and 3 English text layers respectively, named `headline`, `discount`, and `button`. Dimensions are 1200 x 800, using `ArialMT` by default (falling back to an available Photoshop font if missing). The Excel rows match the layer texts one-to-one.

You can also create fixtures manually by making an RGB document, adding those layers with the texts `Summer Sale`, `Save up to 50%`, and `Shop Now`, and saving as an editable PSD. Testing with non-ASCII characters and spaces in directory/file names is useful for path validation.

## Excel Auto-Detection Rules

1. Headers default to row 1 and can be configured via `header_row`. A workbook with a single sheet is selected automatically; multi-sheet workbooks require setting `worksheet` to avoid ambiguity.
2. Language headers are trimmed, matched case-insensitively, have underscores normalized to hyphens, and are resolved via `language_aliases` (for example, `en`, `EN`, `English`, and configured localized aliases all map to `en`).
3. Unconfigured headers are treated as language columns only if they match a two-letter language code or a code with region tag (e.g., `it`, `pt-BR`). Notes and other columns are ignored.
4. `Key` and configured layer-name header aliases are recognized via `key_headers`. Configured source-text header aliases are recognized via `source_headers`; otherwise the column resolved as the source language is used.
5. If neither a Key column nor a known source column exists, an unrecognized first column is treated as source text with a warning. Inference is rejected if the first column is already recognized as another language.
6. Explicit errors are raised when multiple columns map to the same language, or when both a dedicated source header column and a source-language column exist simultaneously.
7. By default, matching uses English source text with trimmed leading/trailing whitespace, normalized line endings, and case sensitivity. Switching to `match_by=key` matches layer names against the `Key` column.
8. Duplicate keys or duplicate source entries keep the first entry and emit a warning by default. Duplicate detection uses the same text normalization rules.
9. Empty translations retain the source text and emit a warning. Unmatched layers retain the source text and are recorded in the report. Excel formulas and error values must be pasted as plain values beforehand.

`run.jsonl` records the worksheet name, raw headers, language-to-column mapping, matching mode, duplicate and empty-value warnings, matched row numbers, and replacement strings.

## Configuration Options and Defaults

Edit `config.json` or copy it and pass `--config <path>`. Unknown enum values or options not yet implemented in Stage 1 raise explicit errors.

| Option | Default | Stage 1 Behavior |
|---|---|---|
| `hidden_layers` | `skip` | Skips hidden layers and text inside hidden groups; can be set to `include` |
| `smart_objects.embedded` | `process` | Processes text inside embedded PSD/PSB objects; can be set to `skip` |
| `smart_objects.linked` | `report` | Leaves linked objects untouched and reports them as unprocessed |
| `smart_objects.max_depth` | `5` | Leaves objects beyond the limit untouched and reports them |
| `duplicates` | `first_warn` | Keeps the first valid entry and warns; can be set to `error` |
| `empty_translation` | `keep_warn` | Keeps source text and warns; can be set to `error` |
| `unmatched` | `keep_report` | Keeps source text and reports; can be set to `error` |
| `missing_font` | `skip_report` | Logs missing font PostScript name and skips; can be set to `error` |
| `output.format` | `png` | Stage 1 supports PNG only; JPG/PSD added in Stage 2 |
| `output.size` | `original` | Preserves original dimensions |
| `output.color_profile` | `sRGB IEC61966-2.1` | Converts color on the render copy and outputs RGB 8-bit |
| `output.jpg_quality` | `90` | Reserved for Stage 2 JPG export |
| `output.overwrite` | `false` | Refuses to overwrite existing output files |
| `overflow.strategy` | `warn` | Reserved; reliable detection and highlighting added in Stage 2 |
| `overflow.minimum_font_size` | `8` | Reserved for Stage 2 |
| `font_fallbacks` | `{}` | Reserved for Stage 2 |
| `rtl_enabled` | `false` | Stage 1 rejects RTL export pending requirements confirmation |
| `language_aliases` / `language_names` | Configured mappings | Extensible codes, header aliases, and display names |
| `photoshop.expected_major` | `25` | Logs version mismatch |
| `photoshop.strict_version` | `false` | Set `true` to require the expected major version |
| `photoshop.busy_retries` | `3` | Initial attempt plus up to 3 retries |
| `photoshop.retry_delay_seconds` | `2` | Delay between busy retries |
| `photoshop.probe_timeout_seconds` | `30` | Overall process deadline for a single probe call |
| `photoshop.task_timeout_seconds` | `180` | Overall process deadline for a job invocation |
| `photoshop.suppress_dialogs` | `true` | Temporarily sets `DialogModes.NO` and restores on exit |

Options not yet wired up are listed under `stage2_pending` in the job report. Stage 1 does not auto-resize fonts or substitute fonts. Mixed-style rich text retains the original text and is tagged `rich_text_pending_stage2`, requiring dedicated Stage 2 handling and sample verification.

## Photoshop 2024 Compatibility Strategy

- Business scripts use ES3 syntax with built-in JSON serialization to avoid modern Node APIs absent in ExtendScript.
- Uses native `app.open`, `Document.duplicate`, and `PNGSaveOptions`. Does not invoke UXP, avoiding UXP plugin permissions, file tokens, or minor-version `executeAsModal` dependencies.
- Windows accesses COM via a standalone STA PowerShell process. Script files use UTF-8 with BOM so Windows PowerShell 5.1 does not misdecode non-ASCII paths using local ANSI code pages.
- Paths are passed via argument arrays and JSON string literals so non-ASCII characters, spaces, and quotes are never interpreted as shell syntax.
- macOS resolves the Photoshop AppleScript dictionary via the configured application path, sends JavaScript text, and delegates file-path handling to the shared script.
- Suppressible prompts are silenced with `DialogModes.NO` and restored when the job finishes. Modifications happen on an in-memory duplicate; color conversion applies only to the render copy.
- Exported PNG files have their CRC and dimensions verified. For PNGs converted to standard sRGB but saved without ICC/sRGB chunks, a standard sRGB chunk is injected while leaving compressed pixel data intact.
- Fonts are checked per layer via `textStyleRange`, `fontPostScriptName`, and `fontAvailable`, cross-referenced against the Photoshop font list.
- Embedded objects create an independent content copy, saving edits only for embedded documents newly opened by the current job. Non-PSD/PSB objects and objects of unknown type are left untouched and reported.

The above describes the strategy targeting 25.x. Local execution evidence comes from 21.2.12; exact 25.x API, font, and smart-object behaviors must be verified against the customer's exact version.

## Dialogs, Busy States, and Timeouts

On Windows, bounded retries are performed only for `80010001` and `8001010A`, which explicitly indicate the call was not accepted for execution. On macOS, bounded retries apply only to `-1708` (unhandled event). Each script job carries a launch marker to prevent duplicate execution.

A read-only pre-run probe checks whether the scripting endpoint is responsive. Once a job begins, suppressible prompts (including missing font and color profile dialogs) are temporarily disabled and logged. Pre-existing modal dialogs opened by the user may block script entry; in that case the user is prompted to close the dialog or wait until Photoshop is idle. Pre-existing confirmation dialogs require user action and cannot be dismissed by a blocked script.

On timeout or interruption, only the bridge process is terminated. Synchronous operations inside Photoshop may still be running, so `runs/RECOVERY_REQUIRED.json` is kept in place to block subsequent jobs.

Recovery procedure:

1. Inspect the job directory and logs referenced in `RECOVERY_REQUIRED.json`.
2. Check Photoshop, wait for any running script to finish, and handle open dialogs.
3. Inspect `result.json`, active documents, and dialog settings. If no result was written, close any temporary duplicate whose name starts with `PicLingo-` confirmed to belong to the aborted job without saving. If Photoshop is completely unresponsive, save/handle user work first and let the user decide whether to restart it.
4. Once confirmed that no script is running, rename `RECOVERY_REQUIRED.json` to an archive name such as `RECOVERY_ACK-<date>.json`, then start new jobs.

All internal temporary documents are closed on normal completion, pre-existing user documents remain open, and the original active document is restored. If the input PSD is already open with unsaved changes, the job fails explicitly and asks the user to save or close it first.

## Logs and Reports

Every job prints its own `runs/<date>-<random-id>/` path.

- `run.jsonl`: Combined Python, bridge, and Photoshop logs with per-step durations.
- `photoshop.jsonl`: Per-layer matching, replacement, and error records from inside Photoshop.
- `transport.jsonl`: COM version, retries, HRESULT codes, and full exceptions.
- `bridge-output.txt` / `probe-output.txt`: Raw bridge stdout/stderr, including macOS AppleEvent errors.
- `result.json`: Photoshop-side success status, layer outcomes, and cleanup state.
- `report.json`: Final output metadata, source integrity verification, matches, and unprocessed items.
- `failure.json`: Failing step, full Python stack trace, and error message.

macOS permission error `-1743` points to the Automation authorization entry; `-1712` warns about timeouts and possible ongoing execution. Logs contain text layers and file paths—review before sharing externally.

## Running Tests

```powershell
& .\.venv\Scripts\python.exe -m unittest discover -s .\tests -v
& .\.venv\Scripts\python.exe .\tests\windows_acceptance.py
```

Physical acceptance uses the module's built-in samples, requires Photoshop to be available, and takes about two minutes. Results are saved under `tests/acceptance-<timestamp>/acceptance.json`, retaining full CLI logs and job reports for each case.

## Stage 1 Acceptance Checklist

- [ ] Single-layer sample passes first, followed by 3-layer sample, with 1 and 3 replacements respectively.
- [ ] Output is a 1200 x 800 PNG with visible German copy and sRGB output profile recorded.
- [ ] Paths containing non-ASCII characters and spaces succeed.
- [ ] Standard Excel template, English-first-column variant, and alternate-header variant (`alt-headers-variant.xlsx`) pass.
- [ ] Duplicate, empty translation, unmatched, hidden layer, and missing font behaviors follow configuration.
- [ ] Errors pinpoint the failing step with full exception details, likely cause, and elapsed time.
- [ ] Source PSD hash remains unchanged; pre-existing documents, active document, and temporary settings are restored.
- [ ] Verified on the customer's exact Photoshop 2024 version.
- [ ] macOS self-test and diagnostics completed with feedback from an actual designer.

## Top 5 Potential Failure Points

1. COM registration still points to an older Photoshop version, or Photoshop and the caller run at different privilege levels.
2. Photoshop has an open modal dialog, another automation running, or a long synchronous operation, triggering busy/timeout errors.
3. Real-world Excel files have multiple sheets, formulas, ambiguous headers, or duplicate entries, causing rejection or first-entry selection.
4. Customer fonts, mixed styles, or external-format smart objects differ from built-in samples and require extra verification.
5. macOS application path, Automation permissions, or exact 25.x behavior differ and currently lack physical Mac test evidence.

## Legacy Regression Checklist

- [ ] Verify legacy source hashes match `tests/legacy-baseline.json`.
- [ ] Image/folder/drag-and-drop import and existing batch behavior.
- [ ] OCR, Chinese-English offline translation, and language pack management.
- [ ] Translation editing, re-rendering, source/target comparison, and export.
- [ ] Per-item failure continuation and stop controls.
- [ ] Existing window buttons, system material, fallback background, and manual overlay adjustment.

Stage 1 automatically checks legacy source hash consistency. Manual UI regression and macOS image-translation regression remain to be executed in subsequent stages. This module was not integrated into the existing client during Stage 1 pending confirmation before Stage 2.
