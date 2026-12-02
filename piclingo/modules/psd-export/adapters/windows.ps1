# Windows COM bridge. Only retries calls explicitly rejected by Photoshop; stops when execution state is uncertain.
param(
    [Parameter(Mandatory=$true)][string]$Driver,
    [Parameter(Mandatory=$true)][string]$TransportLog,
    [string]$ProgId = 'Photoshop.Application',
    [int]$Retries = 3,
    [int]$DelaySeconds = 2,
    [switch]$Probe
)
$ErrorActionPreference = 'Stop'
$utf8 = New-Object System.Text.UTF8Encoding($false)
[Console]::OutputEncoding = $utf8
$photoshop = $null

function Write-Transport($level, $step, $message, $details) {
    $event = @{time=(Get-Date).ToString('o'); level=$level; step=$step; message=$message; details=$details}
    [IO.File]::AppendAllText($TransportLog, (($event | ConvertTo-Json -Depth 8 -Compress) + "`n"), $utf8)
}

try {
    for ($attempt = 0; $attempt -le $Retries; $attempt++) {
        try {
            if ($null -eq $photoshop) {
                $photoshop = New-Object -ComObject $ProgId
            }
            $version = $photoshop.Version
            Write-Transport 'info' 'Connect Photoshop' 'COM connection succeeded' @{version=$version; attempt=$attempt + 1; progid=$ProgId}
            if ($Probe) {
                # Read-only script probe to verify scripting engine access without modifying documents or settings.
                $answer = $photoshop.DoJavaScript('"PICLINGO_PROBE:" + app.version + ":documents=" + app.documents.length;')
            } else {
                $answer = $photoshop.DoJavaScriptFile($Driver)
            }
            Write-Transport 'info' 'Script Return' 'Photoshop call finished' @{result=[string]$answer}
            exit 0
        } catch {
            $failure = $_.Exception
            while ($null -ne $failure.InnerException) { $failure = $failure.InnerException }
            $code = $failure.HResult.ToString('X8')
            # RPC_E_CALL_REJECTED / RPC_E_SERVERCALL_RETRYLATER indicate the call was not accepted for execution.
            $busy = $code -eq '80010001' -or $code -eq '8001010A'
            Write-Transport 'error' 'Invoke Photoshop' $failure.Message @{
                hresult=$code; attempt=$attempt + 1; full_error=$_.ToString();
                cause='Check Photoshop dialogs, active operations, COM registration, and privilege level'
            }
            if (-not $busy -or $attempt -ge $Retries) { throw }
            Write-Transport 'warning' 'Busy Retry' 'Photoshop rejected call; waiting before retry' @{delay_seconds=$DelaySeconds}
            Start-Sleep -Seconds $DelaySeconds
        }
    }
} catch {
    Write-Transport 'error' 'Windows Bridge' $_.ToString() @{stack=$_.ScriptStackTrace}
    exit 2
} finally {
    if ($null -ne $photoshop) {
        [void][Runtime.InteropServices.Marshal]::ReleaseComObject($photoshop)
    }
}
