# Verify NSIS clean install, legacy installation migration, and personal-file preservation in an isolated directory, restoring registry keys and shortcuts afterward.
$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..\..'))
$version = (Get-Content -LiteralPath (Join-Path $root 'outputs\PicLingo-Liquid-Glass\package.json') -Raw | ConvertFrom-Json).version
$report = Join-Path $root ('modules\psd-export\release\nsis-qa-' + (Get-Date -Format 'yyyyMMdd-HHmmss'))
[IO.Directory]::CreateDirectory($report) | Out-Null
$guid = & node -e 'const {UUID}=require("./modules/psd-export/packaging/node_modules/builder-util-runtime");process.stdout.write(UUID.v5("com.piclingo.desktop",UUID.parse("50e065bc-3134-11e6-9bab-38c9862bdaf3")))'
$keys = @('Software\Microsoft\Windows\CurrentVersion\Uninstall\PicLingo', ('Software\Microsoft\Windows\CurrentVersion\Uninstall\' + $guid), ('Software\' + $guid))
$savedKeys = @{}
foreach ($key in $keys) {
    $file = Join-Path $report ('registry-' + $savedKeys.Count + '.reg')
    & reg.exe export ('HKCU\' + $key) $file /y 2>$null | Out-Null
    $savedKeys[$key] = @{ existed = ($LASTEXITCODE -eq 0); file = $file }
}
$links = @((Join-Path ([Environment]::GetFolderPath('Desktop')) 'PicLingo.lnk'), (Join-Path ([Environment]::GetFolderPath('Programs')) 'PicLingo\PicLingo.lnk'))
$savedLinks = @{}
foreach ($link in $links) { $savedLinks[$link] = if (Test-Path -LiteralPath $link) { [IO.File]::ReadAllBytes($link) } else { $null } }
$env:ELECTRON_RUN_AS_NODE = $null
function Run([string]$file, [string[]]$arguments, [string]$label) {
    $proc = Start-Process -FilePath $file -ArgumentList $arguments -WindowStyle Hidden -PassThru -Wait -RedirectStandardOutput (Join-Path $report ($label + '.stdout.log')) -RedirectStandardError (Join-Path $report ($label + '.stderr.log'))
    if ($proc.ExitCode -ne 0) { throw ($label + ' failed with exit code ' + $proc.ExitCode) }
    Write-Output ($label + ' PASS')
}
try {
    $foreign = Join-Path $report 'foreign\PicLingo'
    [IO.Directory]::CreateDirectory($foreign) | Out-Null
    $foreignFile = Join-Path $foreign 'PicLingo.exe'
    [IO.File]::WriteAllText($foreignFile, 'personal executable placeholder')
    $negative = Start-Process -FilePath (Join-Path $root ('outputs\windows-' + $version + '\PicLingo-Setup-' + $version + '.exe')) -ArgumentList @('/S',('/D=' + $foreign)) -PassThru -Wait -WindowStyle Hidden
    if ($negative.ExitCode -eq 0 -or [IO.File]::ReadAllText($foreignFile) -ne 'personal executable placeholder') { throw 'Unmanaged directory protection failed' }
    Write-Output 'unmanaged directory and collision protection PASS'
    foreach ($mode in @('clean','migration','nsis-upgrade')) {
        $install = Join-Path $report ($mode + '\PicLingo')
        $legacyKey = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\PicLingo'
        New-Item -Path $legacyKey -Force | Out-Null
        Set-ItemProperty -LiteralPath $legacyKey -Name InstallLocation -Value $install
        if ($mode -eq 'migration') {
            Run (Join-Path $root 'outputs\PicLingo-Setup-1.2.0.exe') @('--silent','--no-launch','--no-register','--no-shortcuts','--dir',('"' + $install + '"')) 'legacy-install'
            $legacyKey = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\PicLingo'
            New-Item -Path $legacyKey -Force | Out-Null
            Set-ItemProperty -LiteralPath $legacyKey -Name InstallLocation -Value $install
            [IO.File]::WriteAllText((Join-Path $install 'personal.txt'), 'keep personal content')
        }
        $installer = Join-Path $root ('outputs\windows-' + $version + '\PicLingo-Setup-' + $version + '.exe')
        $installArguments = if ($mode -eq 'migration') { @('/S') } else { @('/S', ('/D=' + $install)) }
        if ($mode -eq 'nsis-upgrade') {
            Run $installer $installArguments 'nsis-first-install'
            [IO.File]::WriteAllText((Join-Path $install 'personal.txt'), 'keep personal content')
        }
        Run $installer $installArguments ($mode + '-install')
        if (-not (Test-Path -LiteralPath (Join-Path $install 'PicLingo.exe'))) { throw 'Installation path mismatch' }
        $testMarker = Join-Path $install 'resources\piclingo-test-build.json'
        if (Test-Path -LiteralPath $testMarker) { throw 'Release installation contains test marker' }
        [IO.File]::WriteAllText($testMarker, '{}')
        $image = Join-Path $report ($mode + '-image\result.json')
        Run (Join-Path $install 'PicLingo.exe') @(('"--app-smoke=' + $image + '"')) ($mode + '-image')
        $imageResult = Get-Content -LiteralPath $image -Raw | ConvertFrom-Json
        if ($imageResult.version -ne $version -or -not $imageResult.workflow.editedImageChanged) { throw 'Image regression check failed' }
        $scenario = @{ files=@((Join-Path $root 'modules\psd-export\samples\test-samples\multi-layer-test-3layers.psd')); excel=Join-Path $root 'modules\psd-export\samples\test-samples\translation-template.xlsx'; output=Join-Path $report ($mode + '-psd\output'); result=Join-Path $report ($mode + '-psd\result.json') }
        $scenarioFile = Join-Path $report ($mode + '-scenario.json')
        [IO.File]::WriteAllText($scenarioFile, ($scenario | ConvertTo-Json -Depth 4))
        Run (Join-Path $install 'PicLingo.exe') @(('"--psd-smoke=' + $scenarioFile + '"')) ($mode + '-psd')
        $psd = Get-Content -LiteralPath $scenario.result -Raw | ConvertFrom-Json
        if ($psd.status -notlike '*Succeeded 1*Failed 0*' -or -not $psd.imagePageRestored) { throw 'PSD regression check failed' }
        Remove-Item -LiteralPath $testMarker
        [IO.File]::WriteAllText((Join-Path $install 'personal.txt'), 'keep personal content')
        Run (Join-Path $install 'Uninstall PicLingo.exe') @('/S') ($mode + '-uninstall')
        $deadline = [DateTime]::UtcNow.AddSeconds(20)
        while ((Test-Path -LiteralPath (Join-Path $install 'Uninstall PicLingo.exe')) -and [DateTime]::UtcNow -lt $deadline) { Start-Sleep -Milliseconds 200 }
        $remaining = @(Get-ChildItem -LiteralPath $install -Force)
        if ($remaining.Count -ne 1 -or $remaining[0].Name -ne 'personal.txt') { throw ('Uninstall leftovers found: ' + ($remaining.Name -join ', ')) }
        if ([IO.File]::ReadAllText((Join-Path $install 'personal.txt')) -ne 'keep personal content') { throw 'Personal file was modified' }
        Write-Output ($mode + ' personal-file preservation PASS')
    }
    Write-Output ('ALL_NSIS_CHECKS_PASSED ' + $report)
} finally {
    foreach ($key in $keys) {
        & reg.exe delete ('HKCU\' + $key) /f 2>$null | Out-Null
        if ($savedKeys[$key].existed) { & reg.exe import $savedKeys[$key].file | Out-Null }
    }
    foreach ($link in $links) {
        if ($null -ne $savedLinks[$link]) { [IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($link)) | Out-Null; [IO.File]::WriteAllBytes($link, $savedLinks[$link]) }
        elseif (Test-Path -LiteralPath $link) { Remove-Item -LiteralPath $link }
    }
}

