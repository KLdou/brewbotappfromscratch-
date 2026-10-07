param([string]$EnvFile)

$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path -Parent $PSScriptRoot
Set-Location -LiteralPath $repoRoot
$env:BREWBOT_TEST_OWNERSHIP_DIR = Join-Path $repoRoot '.artifacts/owned-test-databases'
if (-not [string]::IsNullOrWhiteSpace($EnvFile)) {
    $env:BREWBOT_TEST_ENV_FILE = (Resolve-Path -LiteralPath $EnvFile).Path
}

$supportDll = Join-Path $repoRoot 'server/tests/BrewBotApp.TestSupport/bin/Release/net10.0/BrewBotApp.TestSupport.dll'
if (-not (Test-Path -LiteralPath $supportDll)) {
    throw 'Build the solution before running owned PostgreSQL cleanup.'
}

New-Item -ItemType Directory -Path (Join-Path $repoRoot '.artifacts/postgres-cleanup') -Force | Out-Null
$report = Join-Path $repoRoot ".artifacts/postgres-cleanup/cleanup-$([Guid]::NewGuid().ToString('N')).json"
& dotnet $supportDll cleanup --report $report
exit $LASTEXITCODE
