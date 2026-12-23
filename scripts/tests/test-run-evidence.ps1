<#
.SYNOPSIS
Synthetic verification tests for scripts/TestRunEvidence.ps1 (PowerShell 5.1+).

.DESCRIPTION
Creates temporary synthetic TRX files under .artifacts/runner-485/synthetic/ and exercises
all pass/fail gates without invoking dotnet or touching any database.
#>

$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
. (Join-Path $repoRoot 'scripts/TestRunEvidence.ps1')

$syntheticBaseDir = Join-Path $repoRoot '.artifacts/runner-489/synthetic'
New-Item -ItemType Directory -Path $syntheticBaseDir -Force | Out-Null
$syntheticBaseFull = (Resolve-Path -LiteralPath $syntheticBaseDir).Path
$syntheticRoot = Join-Path $syntheticBaseFull ([Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $syntheticRoot -Force | Out-Null

$totalCases = 0
$passedCases = 0
$failedCases = @()

function New-SyntheticTrx {
    param(
        [string]$Path,
        [string]$Outcome = 'Completed',
        [string]$Total = '3',
        [string]$Executed = '3',
        [string]$Passed = '3',
        [string]$Failed = '0',
        [string]$NotExecuted = '0',
        [string]$ErrorCount = '0',
        [string]$TimeoutCount = '0',
        [string]$AbortedCount = '0',
        [string[]]$PassedNames = @('Test.A', 'Test.B', 'Test.C'),
        [switch]$OmitExecuted,
        [switch]$IncludeWorkerCount
    )

    $dir = Split-Path -Parent $Path
    if (-not (Test-Path -LiteralPath $dir)) {
        New-Item -ItemType Directory -Path $dir -Force | Out-Null
    }

    $resultsXml = ($PassedNames | ForEach-Object { "    <UnitTestResult testName=`"$_`" outcome=`"Passed`" />" }) -join "`n"
    $executedAttr = if ($OmitExecuted) { '' } else { "executed=`"$Executed`" " }
    $stdOutXml = if ($IncludeWorkerCount) { "`n    <StdOut>DOTNET_WORKER_PROCESSOR_COUNT=16</StdOut>" } else { '' }
    $xml = @"
<?xml version="1.0" encoding="utf-8"?>
<TestRun xmlns="http://microsoft.com/schemas/VisualStudio/TeamTest/2010">
  <Results>
$resultsXml
  </Results>
  <ResultSummary outcome="$Outcome">
    <Counters total="$Total" ${executedAttr}passed="$Passed" failed="$Failed" error="$ErrorCount" timeout="$TimeoutCount" aborted="$AbortedCount" notExecuted="$NotExecuted" />$stdOutXml
  </ResultSummary>
</TestRun>
"@
    Set-Content -LiteralPath $Path -Value $xml -Encoding UTF8
}

function Invoke-TestCase {
    param(
        [string]$Name,
        [scriptblock]$Body
    )

    $script:totalCases++
    try {
        & $Body
        $script:passedCases++
        Write-Output "PASS | $Name"
    }
    catch {
        $msg = ($_.Exception.Message -replace '\r?\n', ' ').Trim()
        $script:failedCases += "$Name :: $msg"
        Write-Output "FAIL | $Name :: $msg"
    }
}

function Assert-True([bool]$Condition, [string]$Message) {
    if (-not $Condition) { throw $Message }
}

function Assert-Equal($Expected, $Actual, [string]$Message) {
    if ($Expected -ne $Actual) { throw "$Message (expected='$Expected', actual='$Actual')" }
}

try {
    # 1. Three successful children
    Invoke-TestCase 'Three_successful_children_pass_with_exact_counters' {
        $caseDir = Join-Path $syntheticRoot '01-three-ok'
        $expected = @(
            [pscustomobject]@{ Name = 'unit'; ResultsDirectory = (Join-Path $caseDir 'unit-results') },
            [pscustomobject]@{ Name = 'postgres'; ResultsDirectory = (Join-Path $caseDir 'postgres-results') },
            [pscustomobject]@{ Name = 'roundtrip'; ResultsDirectory = (Join-Path $caseDir 'roundtrip-results') }
        )
        New-SyntheticTrx -Path (Join-Path $caseDir 'unit-results/unit.trx') -Total '10' -Executed '10' -Passed '10' -IncludeWorkerCount
        New-SyntheticTrx -Path (Join-Path $caseDir 'postgres-results/postgres.trx') -Total '5' -Executed '5' -Passed '5'
        New-SyntheticTrx -Path (Join-Path $caseDir 'roundtrip-results/roundtrip.trx') -Total '7' -Executed '7' -Passed '7'
        $actual = @(
            [pscustomobject]@{ Name = 'unit'; ExitCode = 0; Log = 'unit.log' },
            [pscustomobject]@{ Name = 'postgres'; ExitCode = 0; Log = 'postgres.log' },
            [pscustomobject]@{ Name = 'roundtrip'; ExitCode = 0; Log = 'roundtrip.log' }
        )
        $res = Test-ExpectedChildTestRuns -ExpectedChildren $expected -ActualResults $actual
        Assert-True $res.Passed "Expected Passed=true, errors: $($res.GlobalErrors -join '; ')"
        Assert-Equal '16' $res.WorkerProcessorCount 'Worker processor count mismatch'
        Assert-Equal 3 $res.Children.Count 'Expected 3 children'
        Assert-Equal 10 $res.Children[0].Executed 'unit executed mismatch'
        Assert-Equal 5 $res.Children[1].Executed 'postgres executed mismatch'
        Assert-Equal 7 $res.Children[2].Executed 'roundtrip executed mismatch'
    }

    # 2. Absent child result
    Invoke-TestCase 'Absent_child_result_fails' {
        $caseDir = Join-Path $syntheticRoot '02-absent'
        $expected = @(
            [pscustomobject]@{ Name = 'unit'; ResultsDirectory = (Join-Path $caseDir 'unit-results') },
            [pscustomobject]@{ Name = 'postgres'; ResultsDirectory = (Join-Path $caseDir 'postgres-results') }
        )
        New-SyntheticTrx -Path (Join-Path $caseDir 'unit-results/unit.trx')
        New-SyntheticTrx -Path (Join-Path $caseDir 'postgres-results/postgres.trx')
        $actual = @([pscustomobject]@{ Name = 'unit'; ExitCode = 0 })
        $res = Test-ExpectedChildTestRuns -ExpectedChildren $expected -ActualResults $actual
        Assert-True (-not $res.Passed) 'Expected failure when a child result is absent'
    }

    # 3. Duplicate child result masking missing child
    Invoke-TestCase 'Duplicate_child_masking_missing_child_fails' {
        $caseDir = Join-Path $syntheticRoot '03-duplicate'
        $expected = @(
            [pscustomobject]@{ Name = 'unit'; ResultsDirectory = (Join-Path $caseDir 'unit-results') },
            [pscustomobject]@{ Name = 'postgres'; ResultsDirectory = (Join-Path $caseDir 'postgres-results') }
        )
        New-SyntheticTrx -Path (Join-Path $caseDir 'unit-results/unit.trx')
        New-SyntheticTrx -Path (Join-Path $caseDir 'postgres-results/postgres.trx')
        $actual = @(
            [pscustomobject]@{ Name = 'unit'; ExitCode = 0 },
            [pscustomobject]@{ Name = 'unit'; ExitCode = 0 }
        )
        $res = Test-ExpectedChildTestRuns -ExpectedChildren $expected -ActualResults $actual
        Assert-True (-not $res.Passed) 'Expected failure when duplicate child masks missing child'
        Assert-True ($res.GlobalErrors.Count -gt 0) 'Expected global error for duplicate child'
    }

    # 4. Unexpected extra child result
    Invoke-TestCase 'Unexpected_child_result_fails' {
        $caseDir = Join-Path $syntheticRoot '04-unexpected'
        $expected = @([pscustomobject]@{ Name = 'unit'; ResultsDirectory = (Join-Path $caseDir 'unit-results') })
        New-SyntheticTrx -Path (Join-Path $caseDir 'unit-results/unit.trx')
        $actual = @(
            [pscustomobject]@{ Name = 'unit'; ExitCode = 0 },
            [pscustomobject]@{ Name = 'rogue'; ExitCode = 0 }
        )
        $res = Test-ExpectedChildTestRuns -ExpectedChildren $expected -ActualResults $actual
        Assert-True (-not $res.Passed) 'Expected failure on unexpected child'
        Assert-True ($res.GlobalErrors.Count -gt 0) 'Expected global error for unexpected child'
    }

    # 5. Missing/null exit code
    Invoke-TestCase 'Null_exit_code_fails' {
        $caseDir = Join-Path $syntheticRoot '05-null-exit'
        $expected = @([pscustomobject]@{ Name = 'unit'; ResultsDirectory = (Join-Path $caseDir 'unit-results') })
        New-SyntheticTrx -Path (Join-Path $caseDir 'unit-results/unit.trx')
        $actual = @([pscustomobject]@{ Name = 'unit'; ExitCode = $null })
        $res = Test-ExpectedChildTestRuns -ExpectedChildren $expected -ActualResults $actual
        Assert-True (-not $res.Passed) 'Expected failure when ExitCode is null'
    }

    # 6. Missing expected named TRX
    Invoke-TestCase 'Missing_expected_trx_fails' {
        $caseDir = Join-Path $syntheticRoot '06-missing-trx'
        $dir = Join-Path $caseDir 'unit-results'
        New-Item -ItemType Directory -Path $dir -Force | Out-Null
        $expected = @([pscustomobject]@{ Name = 'unit'; ResultsDirectory = $dir })
        $actual = @([pscustomobject]@{ Name = 'unit'; ExitCode = 0 })
        $res = Test-ExpectedChildTestRuns -ExpectedChildren $expected -ActualResults $actual
        Assert-True (-not $res.Passed) 'Expected failure when TRX file is missing'
    }

    # 7. Sibling TRX cannot substitute for expected named TRX
    Invoke-TestCase 'Sibling_trx_cannot_substitute_expected_named_trx' {
        $caseDir = Join-Path $syntheticRoot '07-sibling-trx'
        $dir = Join-Path $caseDir 'unit-results'
        New-SyntheticTrx -Path (Join-Path $dir 'other.trx')
        $expected = @([pscustomobject]@{ Name = 'unit'; ResultsDirectory = $dir })
        $actual = @([pscustomobject]@{ Name = 'unit'; ExitCode = 0 })
        $res = Test-ExpectedChildTestRuns -ExpectedChildren $expected -ActualResults $actual
        Assert-True (-not $res.Passed) 'Expected failure when only sibling TRX exists'
    }

    # 8. Invalid XML TRX fails safely without dumping secrets
    Invoke-TestCase 'Invalid_xml_trx_fails_without_dumping_secrets' {
        $caseDir = Join-Path $syntheticRoot '08-bad-xml'
        $trxPath = Join-Path $caseDir 'unit-results/unit.trx'
        New-Item -ItemType Directory -Path (Split-Path -Parent $trxPath) -Force | Out-Null
        Set-Content -LiteralPath $trxPath -Value '<TestRun><Secret>Password=SuperSecretValue123!</Secret>' -Encoding UTF8
        $expected = @([pscustomobject]@{ Name = 'unit'; ResultsDirectory = (Split-Path -Parent $trxPath) })
        $actual = @([pscustomobject]@{ Name = 'unit'; ExitCode = 0 })
        $res = Test-ExpectedChildTestRuns -ExpectedChildren $expected -ActualResults $actual
        Assert-True (-not $res.Passed) 'Expected failure on malformed XML'
        $joinedReasons = ($res.Children[0].FailureReasons -join ' ')
        Assert-True (-not $joinedReasons.Contains('SuperSecretValue123!')) 'Malformed TRX reason leaked secret content'
    }

    # 9. Missing executed counter attribute fails
    Invoke-TestCase 'Missing_executed_counter_fails' {
        $caseDir = Join-Path $syntheticRoot '09-missing-counter'
        $trxPath = Join-Path $caseDir 'unit-results/unit.trx'
        New-SyntheticTrx -Path $trxPath -Total '5' -Passed '5' -OmitExecuted
        $expected = @([pscustomobject]@{ Name = 'unit'; ResultsDirectory = (Split-Path -Parent $trxPath) })
        $actual = @([pscustomobject]@{ Name = 'unit'; ExitCode = 0 })
        $res = Test-ExpectedChildTestRuns -ExpectedChildren $expected -ActualResults $actual
        Assert-True (-not $res.Passed) 'Expected failure when executed counter attribute is missing'
    }

    # 10. Skipped-only run (total positive, executed zero) fails
    Invoke-TestCase 'Skipped_only_run_with_positive_total_fails' {
        $caseDir = Join-Path $syntheticRoot '10-skipped-only'
        $trxPath = Join-Path $caseDir 'unit-results/unit.trx'
        New-SyntheticTrx -Path $trxPath -Total '5' -Executed '0' -Passed '0' -Failed '0' -NotExecuted '5' -PassedNames @()
        $expected = @([pscustomobject]@{ Name = 'unit'; ResultsDirectory = (Split-Path -Parent $trxPath) })
        $actual = @([pscustomobject]@{ Name = 'unit'; ExitCode = 0 })
        $res = Test-ExpectedChildTestRuns -ExpectedChildren $expected -ActualResults $actual
        Assert-True (-not $res.Passed) 'Expected failure when total > 0 but executed == 0'
        Assert-Equal 0 $res.Children[0].Executed 'Executed must be 0, not total'
        Assert-Equal 5 $res.Children[0].Skipped 'Skipped must be 5'
    }

    # 11. Failed tests in TRX with exit code 0 fails
    Invoke-TestCase 'Failed_tests_with_zero_exit_code_fails' {
        $caseDir = Join-Path $syntheticRoot '11-failed-zero-exit'
        $trxPath = Join-Path $caseDir 'unit-results/unit.trx'
        New-SyntheticTrx -Path $trxPath -Outcome 'Failed' -Total '5' -Executed '5' -Passed '4' -Failed '1'
        $expected = @([pscustomobject]@{ Name = 'unit'; ResultsDirectory = (Split-Path -Parent $trxPath) })
        $actual = @([pscustomobject]@{ Name = 'unit'; ExitCode = 0 })
        $res = Test-ExpectedChildTestRuns -ExpectedChildren $expected -ActualResults $actual
        Assert-True (-not $res.Passed) 'Expected failure when TRX reports failed > 0 even with exit 0'
        Assert-Equal 1 $res.Children[0].Failed 'Failed count should be preserved'
    }

    # 12. Aborted run outcome with zero failed count fails
    Invoke-TestCase 'Aborted_outcome_with_zero_failed_fails' {
        $caseDir = Join-Path $syntheticRoot '12-aborted-outcome'
        $trxPath = Join-Path $caseDir 'unit-results/unit.trx'
        New-SyntheticTrx -Path $trxPath -Outcome 'Aborted' -Total '5' -Executed '5' -Passed '5' -Failed '0'
        $expected = @([pscustomobject]@{ Name = 'unit'; ResultsDirectory = (Split-Path -Parent $trxPath) })
        $actual = @([pscustomobject]@{ Name = 'unit'; ExitCode = 0 })
        $res = Test-ExpectedChildTestRuns -ExpectedChildren $expected -ActualResults $actual
        Assert-True (-not $res.Passed) 'Expected failure when TRX outcome is Aborted'
    }

    # 13. Nonzero exit code with good TRX fails
    Invoke-TestCase 'Nonzero_exit_with_good_trx_fails' {
        $caseDir = Join-Path $syntheticRoot '13-nonzero-exit'
        $trxPath = Join-Path $caseDir 'unit-results/unit.trx'
        New-SyntheticTrx -Path $trxPath -Total '5' -Executed '5' -Passed '5' -Failed '0'
        $expected = @([pscustomobject]@{ Name = 'unit'; ResultsDirectory = (Split-Path -Parent $trxPath) })
        $actual = @([pscustomobject]@{ Name = 'unit'; ExitCode = 1 })
        $res = Test-ExpectedChildTestRuns -ExpectedChildren $expected -ActualResults $actual
        Assert-True (-not $res.Passed) 'Expected failure on nonzero exit code even with good TRX'
        Assert-Equal 5 $res.Children[0].Executed 'Good TRX counters should still be surfaced for diagnostics'
    }

    # 14. Legitimate success with skips passes and reports accurate executed/skipped counts
    Invoke-TestCase 'Success_with_legitimate_skips_passes_with_accurate_executed_and_skipped' {
        $caseDir = Join-Path $syntheticRoot '14-ok-with-skips'
        $trxPath = Join-Path $caseDir 'get-results/get-tests.trx'
        New-SyntheticTrx -Path $trxPath -Total '5' -Executed '3' -Passed '3' -Failed '0' -NotExecuted '2' -PassedNames @('T1', 'T2', 'T3')
        $expected = @([pscustomobject]@{ Name = 'get'; ResultsDirectory = (Split-Path -Parent $trxPath); TrxFileName = 'get-tests.trx' })
        $actual = @([pscustomobject]@{ Name = 'get'; ExitCode = 0 })
        $res = Test-ExpectedChildTestRuns -ExpectedChildren $expected -ActualResults $actual
        Assert-True $res.Passed "Expected pass when executed=3, skipped=2, failed=0; reasons: $($res.Children[0].FailureReasons -join '; ')"
        Assert-Equal 5 $res.Children[0].Total 'Total should be 5'
        Assert-Equal 3 $res.Children[0].Executed 'Executed should be 3'
        Assert-Equal 3 $res.Children[0].PassedCount 'PassedCount should be 3'
        Assert-Equal 0 $res.Children[0].Failed 'Failed should be 0'
        Assert-Equal 2 $res.Children[0].Skipped 'Skipped should be 2'
    }

    # 15. Impossible counter: executed > total (Codex repro #488)
    Invoke-TestCase 'Impossible_executed_greater_than_total_fails' {
        $caseDir = Join-Path $syntheticRoot '15-exec-gt-total'
        $trxPath = Join-Path $caseDir 'unit-results/unit.trx'
        New-SyntheticTrx -Path $trxPath -Total '0' -Executed '1' -Passed '0' -Failed '0' -NotExecuted '0' -PassedNames @()
        $expected = @([pscustomobject]@{ Name = 'unit'; ResultsDirectory = (Split-Path -Parent $trxPath) })
        $actual = @([pscustomobject]@{ Name = 'unit'; ExitCode = 0 })
        $res = Test-ExpectedChildTestRuns -ExpectedChildren $expected -ActualResults $actual
        Assert-True (-not $res.Passed) 'Expected failure when executed > total'
    }

    # 16. Impossible counter: passed + failed > executed
    Invoke-TestCase 'Impossible_passed_plus_failed_greater_than_executed_fails' {
        $caseDir = Join-Path $syntheticRoot '16-sum-gt-exec'
        $trxPath = Join-Path $caseDir 'unit-results/unit.trx'
        New-SyntheticTrx -Path $trxPath -Total '5' -Executed '2' -Passed '3' -Failed '0' -NotExecuted '0'
        $expected = @([pscustomobject]@{ Name = 'unit'; ResultsDirectory = (Split-Path -Parent $trxPath) })
        $actual = @([pscustomobject]@{ Name = 'unit'; ExitCode = 0 })
        $res = Test-ExpectedChildTestRuns -ExpectedChildren $expected -ActualResults $actual
        Assert-True (-not $res.Passed) 'Expected failure when passed + failed > executed'
    }

    # 17. Incomplete passes on supposedly successful execution (passed < executed with failed == 0)
    Invoke-TestCase 'Incomplete_passes_on_zero_failed_execution_fails' {
        $caseDir = Join-Path $syntheticRoot '17-incomplete-pass'
        $trxPath = Join-Path $caseDir 'unit-results/unit.trx'
        New-SyntheticTrx -Path $trxPath -Total '3' -Executed '3' -Passed '2' -Failed '0' -NotExecuted '0' -PassedNames @('T1', 'T2')
        $expected = @([pscustomobject]@{ Name = 'unit'; ResultsDirectory = (Split-Path -Parent $trxPath) })
        $actual = @([pscustomobject]@{ Name = 'unit'; ExitCode = 0 })
        $res = Test-ExpectedChildTestRuns -ExpectedChildren $expected -ActualResults $actual
        Assert-True (-not $res.Passed) 'Expected failure when passed < executed on a zero-failure run'
    }

    # 18. Unknown outcome sentinel must fail and must NOT be echoed in Outcome or failure reasons
    Invoke-TestCase 'Unknown_outcome_sentinel_fails_without_echoing_value' {
        $caseDir = Join-Path $syntheticRoot '18-unknown-outcome'
        $trxPath = Join-Path $caseDir 'unit-results/unit.trx'
        New-SyntheticTrx -Path $trxPath -Outcome 'SENSITIVE_SENTINEL' -Total '3' -Executed '3' -Passed '3' -Failed '0'
        $expected = @([pscustomobject]@{ Name = 'unit'; ResultsDirectory = (Split-Path -Parent $trxPath) })
        $actual = @([pscustomobject]@{ Name = 'unit'; ExitCode = 0 })
        $res = Test-ExpectedChildTestRuns -ExpectedChildren $expected -ActualResults $actual
        Assert-True (-not $res.Passed) 'Expected failure on unknown outcome'
        Assert-Equal 'Unknown' $res.Children[0].Outcome 'Unknown outcome must be normalized to Unknown'
        $joinedReasons = ($res.Children[0].FailureReasons -join ' ')
        Assert-True (-not $joinedReasons.Contains('SENSITIVE_SENTINEL')) 'Unknown outcome sentinel must not be echoed in failure reasons'
    }

    # 19. Legitimate mixed result with skips where VSTest leaves notExecuted=0
    Invoke-TestCase 'Success_with_skips_and_notExecuted_zero_passes_using_total_minus_executed' {
        $caseDir = Join-Path $syntheticRoot '19-skips-notexec-zero'
        $trxPath = Join-Path $caseDir 'unit-results/unit.trx'
        New-SyntheticTrx -Path $trxPath -Total '5' -Executed '3' -Passed '3' -Failed '0' -NotExecuted '0' -PassedNames @('T1', 'T2', 'T3')
        $expected = @([pscustomobject]@{ Name = 'unit'; ResultsDirectory = (Split-Path -Parent $trxPath) })
        $actual = @([pscustomobject]@{ Name = 'unit'; ExitCode = 0 })
        $res = Test-ExpectedChildTestRuns -ExpectedChildren $expected -ActualResults $actual
        Assert-True $res.Passed "Expected pass when total=5, executed=3, passed=3, notExecuted=0; reasons: $($res.Children[0].FailureReasons -join '; ')"
        Assert-Equal 3 $res.Children[0].Executed 'Executed should be 3'
        Assert-Equal 2 $res.Children[0].Skipped 'Skipped should be total - executed = 2'
    }

    # 20. Reject notExecuted exceeding remainder (total - executed)
    Invoke-TestCase 'NotExecuted_exceeding_total_minus_executed_fails' {
        $caseDir = Join-Path $syntheticRoot '20-notexec-gt-rem'
        $trxPath = Join-Path $caseDir 'unit-results/unit.trx'
        New-SyntheticTrx -Path $trxPath -Total '5' -Executed '3' -Passed '3' -Failed '0' -NotExecuted '3' -PassedNames @('T1', 'T2', 'T3')
        $expected = @([pscustomobject]@{ Name = 'unit'; ResultsDirectory = (Split-Path -Parent $trxPath) })
        $actual = @([pscustomobject]@{ Name = 'unit'; ExitCode = 0 })
        $res = Test-ExpectedChildTestRuns -ExpectedChildren $expected -ActualResults $actual
        Assert-True (-not $res.Passed) 'Expected failure when notExecuted exceeds total - executed'
    }
}
finally {
    if (Test-Path -LiteralPath $syntheticRoot) {
        $resolvedTarget = (Resolve-Path -LiteralPath $syntheticRoot).Path
        $expectedPrefix = $syntheticBaseFull.TrimEnd('\', '/') + [System.IO.Path]::DirectorySeparatorChar
        if (-not $resolvedTarget.StartsWith($expectedPrefix, [System.StringComparison]::OrdinalIgnoreCase)) {
            throw "Refusing recursive cleanup outside intended synthetic root: $resolvedTarget"
        }
        Remove-Item -LiteralPath $resolvedTarget -Recurse -Force -ErrorAction Stop
    }
}

$failedCount = $failedCases.Count
Write-Output "SUMMARY | total=$totalCases passed=$passedCases failed=$failedCount"
if ($failedCount -gt 0) {
    exit 1
}
exit 0
