# [Pending Physical macOS Verification] 10-Minute Self-Test

## Prerequisites

The Mac must have Photoshop 2024 and Python 3.10+ installed, with an active desktop session logged in. The delivery package includes minimal PSD fixtures, Excel templates, and universal Python dependency wheels. Initial installation of Python, Photoshop, or corporate permission approvals require additional time.

All macOS code still requires physical verification. A Windows Python virtual environment cannot be copied to macOS and is excluded from the delivery ZIP.

## 0-2 Minutes: Diagnostics

1. Extract the package to a writable directory, such as `PicLingo-PSD-Stage1` on the Desktop.
2. Open Terminal, type `cd `, drag the extracted `psd-export` folder into the Terminal window, and press Enter.
3. Run `bash diagnose-mac.command`. The default target is `/Applications/Adobe Photoshop 2024/Adobe Photoshop 2024.app`.
4. When the Automation permission prompt appears for the first time, grant authorization.
5. Inspect the generated `Mac-diagnose-<timestamp>.txt` to confirm OS version, architecture, Photoshop version, and read-only script probe status.

If Photoshop is installed in a different location, pass the path as shown below and update `photoshop.mac_application` in `config.json` accordingly:

```bash
bash diagnose-mac.command '/path/to/Adobe Photoshop 2024.app'
```

If permission is denied, open System Settings -> Privacy & Security -> Automation, enable Adobe Photoshop under the launching app (usually Terminal), and re-run diagnostics. When switching to the desktop client later, Automation permissions must be verified again for the client app.

If the launching app does not appear in the list, trigger a call from that app once to surface the authorization prompt, then revisit System Settings. Passing diagnostics confirms that an actual call from the current process succeeded.

## 2-5 Minutes: Execution

```bash
bash selftest-mac.command
```

This script creates an isolated `.venv` inside the module, installs pinned dependencies from local `dependencies/`, runs diagnostics, and then generates single-layer and 3-layer German PNGs in sequence. Full output stays in Terminal and is also saved to `tests/Mac-selftest-<timestamp>/selftest.txt`.

To allow double-clicking the scripts in Finder, grant execute permissions first:

```bash
chmod +x diagnose-mac.command selftest-mac.command
```

## 5-8 Minutes: Verification

- [ ] Single-layer PNG displays `Sommeraktion`.
- [ ] Three-layer PNG displays `Sommeraktion`, `Bis zu 50% sparen`, and `Jetzt einkaufen`.
- [ ] Both images are 1200 x 800 with backgrounds matching the samples.
- [ ] `source_unchanged` is `true` in `report.json` for both jobs.
- [ ] `photoshop.replacements` equals `1` and `3` for the two jobs respectively.
- [ ] Pre-existing documents open in Photoshop remain open, and the active document and dialog settings are restored.
- [ ] Paths containing non-ASCII characters and spaces log cleanly and produce valid, openable output images.

If `ArialMT` is missing, text layers are skipped by default and the missing font name is logged. That produces an output image retaining the original English copy, so always evaluate acceptance using the replacement count in `report.json`.

## 8-10 Minutes: Feedback

Send the following items for troubleshooting:

1. `Mac-diagnose-<timestamp>.txt`.
2. Output images and `selftest.txt` from `tests/Mac-selftest-<timestamp>/`.
3. The full run folders under `runs/` for both translation jobs.
4. The completed feedback table below.

| Item | Details |
|---|---|
| macOS version / chip | |
| Exact Photoshop version | |
| Diagnostics passed (Y/N) | |
| 1-layer replacements / 3-layer replacements | |
| Font warnings and other errors | |
| Source files, open documents, and settings intact | |

## Timeout Recovery

If you encounter `-1712` or `RECOVERY_REQUIRED.json`, first check whether Photoshop is still executing the job or displaying a dialog, and wait for it to finish. Inspect the corresponding `result.json` and logs. Once confirmed that no script is still running, follow the timeout recovery steps in `README.md`.

The script suppresses dismissible prompts while running. Any modal dialog already open before invocation must be handled by the user; otherwise the script will time out explicitly.
