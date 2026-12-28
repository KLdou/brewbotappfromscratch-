param(
    [switch]$FixStaged,
    [Parameter(ValueFromRemainingArguments = $true)]
    [string[]]$Files
)
$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path -Parent $PSScriptRoot
Set-Location -LiteralPath $repoRoot

& dotnet tool restore
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

$style = @('format', 'style', 'server/BrewBotApp.slnx', '--diagnostics', 'IDE0011', 'IDE0009', 'IDE1006', '--no-restore')
if ($FixStaged) {
    if (!$Files) { throw 'Expected staged C# paths.' }
    $style += @('--include') + $Files
    & dotnet @style
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
    & dotnet csharpier format @Files
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
}
else {
    $Files = @('.')
}

& dotnet @style --verify-no-changes
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

& dotnet csharpier check @Files
exit $LASTEXITCODE
