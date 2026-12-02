#!/bin/bash
# [Pending macOS hardware verification] Double-click diagnostic tool; prints hardware, Photoshop version, Apple Events permission, and script probe results.
set -u
module_dir="$(cd "$(dirname "$0")" && pwd)"
report="$module_dir/mac-diagnose-$(date +%Y%m%d-%H%M%S).txt"
{
    echo '[Pending macOS hardware verification] PicLingo Photoshop Automation Diagnostics'
    date
    /usr/bin/sw_vers
    /usr/bin/uname -m
    /usr/sbin/sysctl -n machdep.cpu.brand_string 2>/dev/null || true
    echo 'Photoshop Installation Info'
    found=0
    while IFS= read -r -d '' app_path; do
        found=1
        echo "$app_path"
        /usr/libexec/PlistBuddy -c 'Print :CFBundleShortVersionString' "$app_path/Contents/Info.plist" 2>&1
    done < <(/usr/bin/find /Applications "$HOME/Applications" -maxdepth 3 -iname '*Photoshop*.app' -print0 2>/dev/null)
    if [ "$found" -eq 0 ]; then echo 'Photoshop not found; please verify the installation path.'; fi
    echo 'Automation Permission & Read-Only Script Probe'
    echo 'If macOS prompts to allow Terminal to control Photoshop, choose according to your organization policy. Denying records -1743.'
    app_target="${1:-/Applications/Adobe Photoshop 2024/Adobe Photoshop 2024.app}"
    if [ ! -d "$app_target" ]; then
        echo "Target application not found: $app_target"
        echo 'Run in Terminal: bash diagnose-mac.command /actual/path/to/Photoshop.app'
    else
        # Probe with a read-only script to avoid false positives when the TCC database is unreadable.
        /usr/bin/osascript "$module_dir/adapters/macos.applescript" "$app_target" \
          '"PICLINGO_PROBE:" + app.version + ":documents=" + app.documents.length;' 15 0 1
        result=$?
        echo "Exit code: $result"
        if [ "$result" -eq 0 ]; then
            echo 'Automation permission and read-only script probe passed for the current host app.'
        else
            echo 'See full error above. -1743 means automation permission denied; -1712 means busy, modal dialog, or timeout.'
            echo 'Manage permissions at: System Settings -> Privacy & Security -> Automation -> Terminal -> Adobe Photoshop.'
        fi
    fi
    echo 'Python Environment (does not affect the standalone permission probe above)'
    if [ -x "$module_dir/.venv/bin/python" ]; then
        "$module_dir/.venv/bin/python" --version
    elif command -v python3 >/dev/null 2>&1; then
        python3 --version
    else
        echo 'Python 3 not found; CLI export requires Python 3.10 or later.'
    fi
    echo 'This diagnostic did not modify any PSD files, Photoshop settings, or system permissions. Authorization prompts are controlled by the user.'
} > "$report" 2>&1
/bin/cat "$report"
echo "Diagnostic report: $report"
if [ -t 0 ]; then read -r -p 'Press Enter to exit'; fi
