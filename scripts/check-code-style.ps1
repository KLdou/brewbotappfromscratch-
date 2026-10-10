$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path -Parent $PSScriptRoot
Set-Location -LiteralPath $repoRoot

& dotnet tool restore
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

& dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --verify-no-changes --no-restore
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

& dotnet csharpier check .
exit $LASTEXITCODE
