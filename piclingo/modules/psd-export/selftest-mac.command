#!/bin/bash
# [Pending macOS hardware verification] Requires Python 3.10+, Photoshop 2024, and granted Automation permission.
set -euo pipefail
module_dir="$(cd "$(dirname "$0")" && pwd)"
cd "$module_dir"
target_dir="$module_dir/tests/mac-selftest-$(date +%Y%m%d-%H%M%S)"
mkdir -p "$target_dir"
exec > >(/usr/bin/tee "$target_dir/selftest.txt") 2>&1
trap 'status=$?; if [ "$status" -ne 0 ]; then echo "Self-test failed with exit code $status. Please share this folder and the latest run logs under runs/."; fi' EXIT
echo '[Pending macOS hardware verification] Starting macOS minimal pipeline self-test'
/usr/bin/sw_vers
/usr/bin/uname -m
if [ ! -x .venv/bin/python ]; then
    if ! command -v python3 >/dev/null 2>&1; then
        echo 'Please install Python 3.10 or later and run again.'
        exit 1
    fi
    python3 -m venv .venv
fi
.venv/bin/python -c 'import sys; assert sys.version_info >= (3,10), "Python 3.10+ required"'
if [ -d dependencies ]; then
    .venv/bin/python -m pip install --no-index --find-links dependencies -r requirements.txt
else
    .venv/bin/python -m pip install -r requirements.txt
fi
.venv/bin/python cli.py --diagnose
.venv/bin/python cli.py --psd 'samples/test-samples/minimal-test-1layer.psd' \
  --excel 'samples/test-samples/translation-template.xlsx' --lang de --out "$target_dir/single-layer_de.png"
.venv/bin/python cli.py --psd 'samples/test-samples/multi-layer-test-3layers.psd' \
  --excel 'samples/test-samples/english-first-col-variant.xlsx' --lang de --out "$target_dir/three-layer_de.png"
echo "Both commands completed. Check the rendered text and replacements in the report per MAC-selftest.md. Output directory: $target_dir"
if [ -t 0 ]; then read -r -p 'Press Enter to exit'; fi
