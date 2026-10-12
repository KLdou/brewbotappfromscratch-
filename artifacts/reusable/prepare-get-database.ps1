param(
    [Alias('AdminEnvFile')]
    [string]$EnvFile,
    [string]$SettingsFile,
    [string]$Configuration = 'Release',
    [switch]$Refresh,
    [switch]$NoBuild
)

$ErrorActionPreference = 'Stop'
$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot '../..')).Path
Set-Location -LiteralPath $repoRoot

$resolvedSettingsFile = if (-not [string]::IsNullOrWhiteSpace($SettingsFile)) {
    [System.IO.Path]::GetFullPath($SettingsFile)
} else {
    Join-Path $repoRoot '.env.get-tests.local'
}

$resolvedEnvFile = $null
if (-not [string]::IsNullOrWhiteSpace($EnvFile)) {
    if (Test-Path -LiteralPath $EnvFile) {
        $resolvedEnvFile = (Resolve-Path -LiteralPath $EnvFile).Path
    } else {
        $resolvedEnvFile = [System.IO.Path]::GetFullPath($EnvFile)
    }
} elseif (Test-Path -LiteralPath (Join-Path $repoRoot '.env')) {
    $resolvedEnvFile = Join-Path $repoRoot '.env'
}

if (-not $NoBuild) {
    Write-Host "Building TestSupport project in $Configuration mode..."
    & dotnet build server/tests/BrewBotApp.TestSupport/BrewBotApp.TestSupport.csproj -c $Configuration -m
    if ($LASTEXITCODE -ne 0) {
        throw "Failed to build BrewBotApp.TestSupport (exit code: $LASTEXITCODE)."
    }
}

$supportDll = Join-Path $repoRoot "server/tests/BrewBotApp.TestSupport/bin/$Configuration/net10.0/BrewBotApp.TestSupport.dll"
if (-not (Test-Path -LiteralPath $supportDll)) {
    throw "BrewBotApp.TestSupport binary not found at $supportDll. Please build the project first."
}

$cmdArgs = @('exec', $supportDll, 'prepare-get-database', '--settings-file', $resolvedSettingsFile)
if ($Refresh) {
    $cmdArgs += '--refresh'
}
if (-not [string]::IsNullOrWhiteSpace($resolvedEnvFile)) {
    $cmdArgs += @('--env-file', $resolvedEnvFile)
}

Write-Host "Executing prepare-get-database with settings target: $resolvedSettingsFile"
& dotnet @cmdArgs
$exitCode = $LASTEXITCODE

if ($exitCode -ne 0) {
    throw "prepare-get-database failed with exit code $exitCode."
}
