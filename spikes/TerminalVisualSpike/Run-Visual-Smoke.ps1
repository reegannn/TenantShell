param(
    [string]$ResultDirectory = (Join-Path $PSScriptRoot 'local-results')
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

$exe = Join-Path $PSScriptRoot 'bin/Release/net10.0-windows/TerminalVisualSpike.exe'
if (!(Test-Path $exe)) { throw "Build the visual spike first: $exe" }
New-Item -ItemType Directory -Path $ResultDirectory -Force | Out-Null
$log = Join-Path $ResultDirectory ("visual-smoke-{0}.txt" -f (Get-Date -Format 'yyyyMMdd-HHmmss'))

$start = [System.Diagnostics.ProcessStartInfo]::new($exe)
$start.ArgumentList.Add('--smoke-result')
$start.ArgumentList.Add($log)
$process = [System.Diagnostics.Process]::Start($start)
if ($null -eq $process) { throw 'Could not start the WPF visual probe.' }
try {
    if (!$process.WaitForExit(90000)) {
        $process.Kill($true)
        throw 'The WPF visual probe timed out after 90 seconds.'
    }
    if (Test-Path $log) { Get-Content $log }
    if ($process.ExitCode -ne 0) { throw "WPF visual probe exited with code $($process.ExitCode)." }
    $result = Get-Content $log -Raw
    foreach ($marker in @('wpf_webview_conpty_roundtrip=pass', 'accessibility_dom=pass', 'wpf_resize=pass', 'window_close_cleanup=pass')) {
        if (!$result.Contains($marker)) { throw "WPF visual probe did not report $marker" }
    }
    Write-Host "WPF visual smoke passed. Result: $log"
}
finally {
    $process.Dispose()
}
