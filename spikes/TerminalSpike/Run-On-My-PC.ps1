param(
    [string]$ResultDirectory = (Join-Path $PSScriptRoot 'local-results')
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot '../..')).Path
$project = Join-Path $PSScriptRoot 'TerminalSpike.csproj'
if (!$env:TS_SPIKE_PWSH_PATH) {
    $currentPwsh = Join-Path $PSHOME 'pwsh.exe'
    if (Test-Path $currentPwsh) { $env:TS_SPIKE_PWSH_PATH = $currentPwsh }
}
New-Item -ItemType Directory -Path $ResultDirectory -Force | Out-Null
$log = Join-Path $ResultDirectory ("headless-{0}.txt" -f (Get-Date -Format 'yyyyMMdd-HHmmss'))

$header = @(
    'TS-SPIKE-001 local headless probe'
    "Date: $((Get-Date).ToString('o'))"
    "OS: $([Environment]::OSVersion.VersionString)"
    "Architecture: $([System.Runtime.InteropServices.RuntimeInformation]::OSArchitecture)"
    "PowerShell host: $($PSVersionTable.PSVersion)"
    "Git revision: $(git -C $repoRoot rev-parse HEAD)"
    "dotnet SDK: $(dotnet --version)"
    "Probe project: $project"
    ''
)
$header | Tee-Object -FilePath $log

dotnet run --project $project --configuration Release 2>&1 | Tee-Object -FilePath $log -Append
$probeExit = $LASTEXITCODE
"Probe exit code: $probeExit" | Tee-Object -FilePath $log -Append
Write-Host "Result: $log"
exit $probeExit
