# Synthetic runner checks: no SDK, database or Git changes required.
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$runner = Join-Path $root 'scripts/run-task-gates.ps1'
$base = Join-Path $root ".artifacts/gate-review/$([guid]::NewGuid())"
$failures = @()
$unexpected = [System.Collections.Generic.List[string]]::new()

function git { $global:LASTEXITCODE = 0 } # clean checkout
function dotnet {
    if ($args[0] -notin 'build', 'test') { $unexpected.Add($args[0]) }
    if ($args[0] -eq 'build' -and $args -notcontains '-p:EnforceCodeStyleInBuild=false') {
        $unexpected.Add('build-style')
    }
    if ($case -eq 'interrupted') {
        # Make creation of the focused results directory fail after a successful build.
        Set-Content -LiteralPath (Join-Path $destination 'trx-focused') -Value 'occupied'
    }
    $global:LASTEXITCODE = 0
    if ($case -eq 'interrupted') { $ok = $ok -and $caught -and !$summary.tests }
    if ($case -eq 'build-failure') { $global:LASTEXITCODE = 7 }
}

foreach ($case in 'no-op', 'interrupted', 'build-failure', 'missing-trx', 'clean') {
    $destination = Join-Path $base $case
    $options = @{ OutDir = $destination; SkipStyle = $true; SkipFull = $true }
    if ($case -eq 'no-op') { $options.SkipBuild = $true }
    else { $options.FocusedFilter = 'Name=Example' }
    if ($case -eq 'clean') { $options.Remove('SkipStyle'); $options.Format = $true }
    $caught = $false
    try {
        & $runner @options
        $code = $LASTEXITCODE
    }
    catch {
        $caught = $true
        $code = 1
    }
    $summaryPath = Join-Path $destination 'summary.json'
    $summary = if (Test-Path -LiteralPath $summaryPath) {
        Get-Content -LiteralPath $summaryPath -Encoding UTF8 -Raw | ConvertFrom-Json
    }
    $ok = $code -ne 0 -and !$summary.all_passed
    if ($case -ne 'no-op') {
        $ok = $ok -and $null -ne $summary -and (Test-Path -LiteralPath (Join-Path $destination 'git-status.txt'))
    }
    if ($case -eq 'interrupted') { $ok = $ok -and $caught -and !$summary.tests }
    if ($case -eq 'build-failure') { $ok = $ok -and $code -eq 7 }
    if ($case -in 'missing-trx', 'clean') {
        $ok = $ok -and $summary.tests.Count -eq 1 -and !$summary.tests[0].passed
    }
    if (!$ok) { $failures += $case }
}
$rejected = $false
try { & $runner @options }
catch { $rejected = $true }
if (!$rejected) { $failures += 'reuse' }
if ($unexpected.Count) { throw "Unexpected gate steps: $unexpected" }
if ($failures.Count) { throw "Failed cases: $failures" }
Write-Output 'Passed: 6 runner checks'
