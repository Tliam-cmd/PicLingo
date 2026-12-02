# Verify installer integrity, clean install, upgrade, both feature entry points, and personal-file preservation on uninstall.
$ErrorActionPreference = 'Stop'
$workspace = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..\..'))
$stamp = Get-Date -Format 'yyyyMMdd-HHmmss'
$report = Join-Path $workspace ('modules\psd-export\release\installer-qa-' + $stamp)
[IO.Directory]::CreateDirectory($report) | Out-Null
$setup = Join-Path $workspace 'outputs\PicLingo-Setup-1.2.0.exe'
$oldSetup = Join-Path $workspace 'outputs\PicLingo-Setup-1.1.0.exe'
$env:ELECTRON_RUN_AS_NODE = $null

function Invoke-Checked([string]$Executable, [string[]]$Arguments, [string]$Name) {
    $process = Start-Process -FilePath $Executable -ArgumentList $Arguments -WindowStyle Hidden -PassThru -Wait -RedirectStandardOutput (Join-Path $report ($Name + '-stdout.log')) -RedirectStandardError (Join-Path $report ($Name + '-stderr.log'))
    if ($process.ExitCode -ne 0) { throw ($Name + ' failed with exit code ' + $process.ExitCode) }
    Write-Output ($Name + ' PASS')
}

Invoke-Checked $setup @('--verify-payload', '--log', ('"' + (Join-Path $report 'payload.log') + '"')) 'payload'
foreach ($mode in @('clean', 'upgrade')) {
    $install = [IO.Path]::GetFullPath((Join-Path $workspace ('work\install-v1.2-' + $mode + '-' + $stamp)))
    $allowed = [IO.Path]::GetFullPath((Join-Path $workspace 'work')) + [IO.Path]::DirectorySeparatorChar
    if (-not $install.StartsWith($allowed, [StringComparison]::OrdinalIgnoreCase)) { throw 'Test installation path escapes workspace' }
    if (Test-Path -LiteralPath $install) { throw 'Test directory already exists' }
    $arguments = @('--silent', '--no-launch', '--no-register', '--no-shortcuts', '--dir', ('"' + $install + '"'))
    if ($mode -eq 'upgrade') {
        Invoke-Checked $oldSetup $arguments ($mode + '-old-install')
        [IO.File]::WriteAllText((Join-Path $install 'keep-personal.txt'), 'retain personal file')
    }
    Invoke-Checked $setup $arguments ($mode + '-install')
    $manifest = Get-Content -LiteralPath (Join-Path $install '.piclingo-install.json') -Raw -Encoding UTF8 | ConvertFrom-Json
    if ($manifest.Version -ne '1.2.0' -or $manifest.Registered -or $manifest.DesktopShortcut) { throw 'Installation manifest does not match isolated test requirements' }
    foreach ($relative in @('PicLingo.exe', 'resources\backend\PicLingoWorker.exe', 'resources\psd\PicLingoPSD.exe', 'assets\app.ico')) {
        if (-not (Test-Path -LiteralPath (Join-Path $install $relative))) { throw ('Missing installed file: ' + $relative) }
    }
    $imageResult = Join-Path $report ($mode + '-image\result.json')
    Invoke-Checked (Join-Path $install 'PicLingo.exe') @(('"--app-smoke=' + $imageResult + '"')) ($mode + '-image')
    $image = Get-Content -LiteralPath $imageResult -Raw -Encoding UTF8 | ConvertFrom-Json
    if ($image.version -ne '1.2.0' -or -not $image.workflow.editedImageChanged -or $image.workflow.modelCount -lt 40) { throw 'Image translation regression check failed' }
    $psdRoot = Join-Path $report ($mode + '-psd')
    [IO.Directory]::CreateDirectory($psdRoot) | Out-Null
    $scenario = @{
        files = @((Join-Path $workspace 'modules\psd-export\samples\test-samples\multi-layer-test-3layers.psd'))
        excel = Join-Path $workspace 'modules\psd-export\samples\test-samples\translation-template.xlsx'
        output = Join-Path $psdRoot 'output'
        result = Join-Path $psdRoot 'result.json'
    }
    $scenarioPath = Join-Path $psdRoot 'scenario.json'
    [IO.File]::WriteAllText($scenarioPath, ($scenario | ConvertTo-Json -Depth 5), (New-Object Text.UTF8Encoding($false)))
    Invoke-Checked (Join-Path $install 'PicLingo.exe') @(('"--psd-smoke=' + $scenarioPath + '"')) ($mode + '-psd')
    $psd = Get-Content -LiteralPath $scenario.result -Raw -Encoding UTF8 | ConvertFrom-Json
    if ($psd.veil -ne '94' -or -not $psd.imagePageRestored -or $psd.status -notlike '*Succeeded 1*Failed 0*') { throw 'PSD page regression check failed' }
    [IO.File]::WriteAllText((Join-Path $install 'keep-personal.txt'), 'retain personal file')
    Invoke-Checked (Join-Path $install 'Uninstall.exe') @('--silent', '--log', ('"' + (Join-Path $report ($mode + '-uninstall.log')) + '"')) ($mode + '-uninstall')
    $deadline = [DateTime]::UtcNow.AddSeconds(15)
    while ((Test-Path -LiteralPath (Join-Path $install 'Uninstall.exe')) -and [DateTime]::UtcNow -lt $deadline) { Start-Sleep -Milliseconds 200 }
    $remaining = @(Get-ChildItem -LiteralPath $install -Force)
    if ($remaining.Count -ne 1 -or $remaining[0].Name -ne 'keep-personal.txt') { throw 'Uninstall leftover detected or personal file missing' }
    if ([IO.File]::ReadAllText((Join-Path $install 'keep-personal.txt')) -ne 'retain personal file') { throw 'Personal file content was modified' }
    Write-Output ($mode + ' uninstall and personal-file preservation PASS')
}
Write-Output ('ALL_INSTALLER_CHECKS_PASSED ' + $report)
