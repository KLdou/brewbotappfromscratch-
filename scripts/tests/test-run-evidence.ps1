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
        [AllowNull()][string[]]$PassedNames = $null,
        [AllowNull()][string[]]$FailedNames = $null,
        [AllowNull()][string[]]$SkippedNames = $null,
        [string]$RawResultsXml = '',
        [switch]$OmitResults,
        [switch]$OmitExecuted,
        [switch]$IncludeWorkerCount
    )

    $dir = Split-Path -Parent $Path
    if (-not (Test-Path -LiteralPath $dir)) {
        New-Item -ItemType Directory -Path $dir -Force | Out-Null
    }

    if (-not $PSBoundParameters.ContainsKey('PassedNames')) {
        $pCount = 0
        if ([int]::TryParse($Passed, [ref]$pCount) -and $pCount -gt 0) {
            $PassedNames = @(1..$pCount | ForEach-Object { "Test.Pass$_" })
        }
        else { $PassedNames = @() }
    }
    if (-not $PSBoundParameters.ContainsKey('FailedNames')) {
        $fCount = 0
        if ([int]::TryParse($Failed, [ref]$fCount) -and $fCount -gt 0) {
            $FailedNames = @(1..$fCount | ForEach-Object { "Test.Fail$_" })
        }
        else { $FailedNames = @() }
    }
    if (-not $PSBoundParameters.ContainsKey('SkippedNames')) {
        $tVal = 0; $eVal = 0
        if ([int]::TryParse($Total, [ref]$tVal) -and [int]::TryParse($Executed, [ref]$eVal) -and ($tVal - $eVal) -gt 0) {
            $SkippedNames = @(1..($tVal - $eVal) | ForEach-Object { "Test.Skip$_" })
        }
        else { $SkippedNames = @() }
    }

    $resultsBlock = ''
    if (-not $OmitResults) {
        if (-not [string]::IsNullOrEmpty($RawResultsXml)) {
            $resultsBlock = "  <Results>`n$RawResultsXml`n  </Results>`n"
        }
        else {
            $rows = New-Object System.Collections.Generic.List[string]
            foreach ($n in @($PassedNames)) { $rows.Add("    <UnitTestResult testName=`"$n`" outcome=`"Passed`" />") | Out-Null }
            foreach ($n in @($FailedNames)) { $rows.Add("    <UnitTestResult testName=`"$n`" outcome=`"Failed`" />") | Out-Null }
            foreach ($n in @($SkippedNames)) { $rows.Add("    <UnitTestResult testName=`"$n`" outcome=`"NotExecuted`" />") | Out-Null }
            $resultsBlock = "  <Results>`n$($rows.ToArray() -join "`n")`n  </Results>`n"
        }
    }

    $executedAttr = if ($OmitExecuted) { '' } else { "executed=`"$Executed`" " }
    $stdOutXml = if ($IncludeWorkerCount) { "`n    <StdOut>DOTNET_WORKER_PROCESSOR_COUNT=16</StdOut>" } else { '' }
    $xml = @"
<?xml version="1.0" encoding="utf-8"?>
<TestRun xmlns="http://microsoft.com/schemas/VisualStudio/TeamTest/2010">
$resultsBlock  <ResultSummary outcome="$Outcome">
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

    # 21. #45.1 Counter-only TRX (missing Results/UnitTestResult rows) fails and certifies no passing names
    Invoke-TestCase 'Counter_only_trx_without_result_rows_fails_and_certifies_no_names' {
        $caseDir = Join-Path $syntheticRoot '21-counter-only'
        $trxPath = Join-Path $caseDir 'unit-results/unit.trx'
        New-SyntheticTrx -Path $trxPath -Total '3' -Executed '3' -Passed '3' -Failed '0' -OmitResults
        $ev = Read-TestRunTrxEvidence -TrxPath $trxPath
        Assert-True (-not $ev.Valid) 'Counter-only TRX must fail'
        Assert-True ($ev.FailureReason -match 'missing Results|UnitTestResult') "Expected missing rows reason, got: $($ev.FailureReason)"
        Assert-Equal 0 $ev.PassedTestNames.Count 'Inconsistent TRX must not certify passing names'
    }

    Invoke-TestCase 'Passing_names_remain_arrays_for_empty_and_singleton_results' {
        $trxPath = Join-Path $syntheticRoot 'name-shape/unit.trx'
        New-SyntheticTrx -Path $trxPath -Total '1' -Executed '1' -Passed '1' -Failed '0' -PassedNames @('Solo.Test')
        $ev = Read-TestRunTrxEvidence -TrxPath $trxPath
        Assert-True ($ev.Valid -and $ev.PassedTestNames -is [array]) 'Expected singleton array'
        Assert-Equal 'Solo.Test' $ev.PassedTestNames[0] 'Single name must not be a character'
        New-SyntheticTrx -Path $trxPath -Total '1' -Executed '1' -Passed '1' -Failed '0' -OmitResults
        $ev = Read-TestRunTrxEvidence -TrxPath $trxPath
        Assert-True ($ev.PassedTestNames -is [array] -and $ev.PassedTestNames.Count -eq 0) 'Expected empty array'
    }

    # 22. #45.1 Duplicate display names across two separate passing executions are accepted without lossy dedup
    Invoke-TestCase 'Duplicate_display_names_across_two_passing_executions_succeed' {
        $caseDir = Join-Path $syntheticRoot '22-dup-names'
        $trxPath = Join-Path $caseDir 'unit-results/unit.trx'
        New-SyntheticTrx -Path $trxPath -Total '2' -Executed '2' -Passed '2' -Failed '0' -PassedNames @('Dup.Test', 'Dup.Test')
        $ev = Read-TestRunTrxEvidence -TrxPath $trxPath
        Assert-True $ev.Valid "Duplicate display names must be accepted; reason: $($ev.FailureReason)"
        Assert-Equal 2 $ev.PassedTestNames.Count 'Both passing execution names must be preserved'
    }

    # 23. #45.1 Skipped outcome rows (Skipped and NotExecuted) reconcile cleanly with total - executed
    Invoke-TestCase 'Skipped_and_NotExecuted_rows_reconcile_while_missing_skipped_rows_fail' {
        $caseDir = Join-Path $syntheticRoot '23-skipped-rows'
        $okTrx = Join-Path $caseDir 'ok/unit.trx'
        $rawOk = @(
            '    <UnitTestResult testName="T1" outcome="Passed" />',
            '    <UnitTestResult testName="T2" outcome="NotExecuted" />',
            '    <UnitTestResult testName="T3" outcome="Skipped" />'
        ) -join "`n"
        New-SyntheticTrx -Path $okTrx -Total '3' -Executed '1' -Passed '1' -Failed '0' -NotExecuted '0' -RawResultsXml $rawOk
        $evOk = Read-TestRunTrxEvidence -TrxPath $okTrx
        Assert-True $evOk.Valid "Expected valid mixed Passed + NotExecuted/Skipped; reason: $($evOk.FailureReason)"
        Assert-Equal 1 $evOk.PassedTestNames.Count 'Only passed row should be in PassedTestNames'

        $badTrx = Join-Path $caseDir 'bad/unit.trx'
        New-SyntheticTrx -Path $badTrx -Total '3' -Executed '1' -Passed '1' -Failed '0' -NotExecuted '2' -PassedNames @('T1') -SkippedNames @()
        $evBad = Read-TestRunTrxEvidence -TrxPath $badTrx
        Assert-True (-not $evBad.Valid) 'Missing skipped rows must fail reconciliation'
        Assert-True ($evBad.FailureReason -match 'row count|skipped') "Expected mismatch reason, got: $($evBad.FailureReason)"
        Assert-Equal 0 $evBad.PassedTestNames.Count 'Inconsistent TRX must not certify passing names'
    }

    # 24. #45.1 Extra rows or row-counter mismatch fails and certifies no passing names
    Invoke-TestCase 'Row_count_mismatch_and_extra_rows_fail_without_certifying_names' {
        $caseDir = Join-Path $syntheticRoot '24-row-mismatch'
        $extraTrx = Join-Path $caseDir 'extra/unit.trx'
        New-SyntheticTrx -Path $extraTrx -Total '2' -Executed '2' -Passed '2' -Failed '0' -PassedNames @('T1', 'T2', 'T3')
        $evExtra = Read-TestRunTrxEvidence -TrxPath $extraTrx
        Assert-True (-not $evExtra.Valid) 'Extra UnitTestResult row must fail'
        Assert-True ($evExtra.FailureReason -match 'row count|passed') "Expected row mismatch reason, got: $($evExtra.FailureReason)"
        Assert-Equal 0 $evExtra.PassedTestNames.Count 'Inconsistent TRX must not certify passing names'
    }

    # 25. #45.1 Explicit Failed row under passing counters fails and certifies no passing names
    Invoke-TestCase 'Explicit_failed_row_under_passing_counters_fails_without_certifying_names' {
        $caseDir = Join-Path $syntheticRoot '25-failed-row-passing-counters'
        $trxPath = Join-Path $caseDir 'unit.trx'
        $raw = @(
            '    <UnitTestResult testName="T1" outcome="Passed" />',
            '    <UnitTestResult testName="T2" outcome="Failed" />'
        ) -join "`n"
        New-SyntheticTrx -Path $trxPath -Outcome 'Completed' -Total '2' -Executed '2' -Passed '2' -Failed '0' -RawResultsXml $raw
        $ev = Read-TestRunTrxEvidence -TrxPath $trxPath
        Assert-True (-not $ev.Valid) 'Explicit Failed row under passing counters must fail'
        Assert-True ($ev.FailureReason -match 'failed UnitTestResult|passed UnitTestResult') "Expected row outcome mismatch, got: $($ev.FailureReason)"
        Assert-Equal 0 $ev.PassedTestNames.Count 'Inconsistent TRX must not certify passing names'
    }

    # 26. #45.1 Unsupported nested InnerResults shape is rejected without certifying passing names
    Invoke-TestCase 'Unsupported_nested_InnerResults_shape_fails_without_certifying_names' {
        $caseDir = Join-Path $syntheticRoot '26-nested'
        $trxPath = Join-Path $caseDir 'unit.trx'
        $raw = @(
            '    <UnitTestResult testName="Outer" outcome="Passed">',
            '      <InnerResults>',
            '        <UnitTestResult testName="Inner1" outcome="Passed" />',
            '      </InnerResults>',
            '    </UnitTestResult>'
        ) -join "`n"
        New-SyntheticTrx -Path $trxPath -Total '1' -Executed '1' -Passed '1' -Failed '0' -RawResultsXml $raw
        $ev = Read-TestRunTrxEvidence -TrxPath $trxPath
        Assert-True (-not $ev.Valid) 'Nested InnerResults must be rejected'
        Assert-True ($ev.FailureReason -match 'nested') "Expected nested shape reason, got: $($ev.FailureReason)"
        Assert-Equal 0 $ev.PassedTestNames.Count 'Nested unsupported TRX must not certify passing names'
    }

    # 27. #45.1 Coherent failed run still fails but RETAINS passing test names for proof reports
    Invoke-TestCase 'Coherent_failed_run_fails_but_retains_passing_test_names' {
        $caseDir = Join-Path $syntheticRoot '27-coherent-failed'
        $trxPath = Join-Path $caseDir 'unit.trx'
        New-SyntheticTrx -Path $trxPath -Outcome 'Failed' -Total '3' -Executed '3' -Passed '2' -Failed '1' -PassedNames @('Pass.One', 'Pass.Two') -FailedNames @('Fail.One')
        $ev = Read-TestRunTrxEvidence -TrxPath $trxPath
        Assert-True (-not $ev.Valid) 'Coherent failed run must still fail'
        Assert-Equal 2 $ev.PassedTestNames.Count 'Coherent failed run must retain passing test names'
        Assert-Equal 'Pass.One' $ev.PassedTestNames[0] 'First passing name mismatch'
        Assert-Equal 'Pass.Two' $ev.PassedTestNames[1] 'Second passing name mismatch'
    }

    # 28. #45.3 Isolated negative: Completed with failed > 0 and corresponding rows reports failed tests
    Invoke-TestCase 'Completed_outcome_with_failed_gt_zero_and_matching_rows_reports_failed_tests' {
        $caseDir = Join-Path $syntheticRoot '28-completed-failed'
        $trxPath = Join-Path $caseDir 'unit.trx'
        New-SyntheticTrx -Path $trxPath -Outcome 'Completed' -Total '3' -Executed '3' -Passed '2' -Failed '1' -PassedNames @('P1', 'P2') -FailedNames @('F1')
        $ev = Read-TestRunTrxEvidence -TrxPath $trxPath
        Assert-True (-not $ev.Valid) 'Completed with failed=1 must fail'
        Assert-True ($ev.FailureReason -match 'TRX reported failed tests \(failed=1') "Expected failed tests reason, got: $($ev.FailureReason)"
        Assert-Equal 2 $ev.PassedTestNames.Count 'Coherent failed run retains passing names'
    }

    # 29. #45.3 Isolated negative: total=0 executed=passed=1 with one row fails on executed > total without certifying names
    Invoke-TestCase 'Total_zero_executed_passed_one_with_one_row_fails_executed_gt_total' {
        $caseDir = Join-Path $syntheticRoot '29-total-zero-exec-one'
        $trxPath = Join-Path $caseDir 'unit.trx'
        New-SyntheticTrx -Path $trxPath -Outcome 'Completed' -Total '0' -Executed '1' -Passed '1' -Failed '0' -PassedNames @('P1')
        $ev = Read-TestRunTrxEvidence -TrxPath $trxPath
        Assert-True (-not $ev.Valid) 'total=0 executed=1 passed=1 must fail'
        Assert-True ($ev.FailureReason -match 'executed \(1\) exceeds total \(0\)') "Expected executed > total reason, got: $($ev.FailureReason)"
        Assert-Equal 0 $ev.PassedTestNames.Count 'Inconsistent counters must not certify passing names'
    }

    # 30. ER-TRX-UNKNOWN: unknown outcome row fails without certifying sibling passing names
    Invoke-TestCase 'Unknown_outcome_row_fails_without_certifying_sibling_names' {
        $caseDir = Join-Path $syntheticRoot '30-unknown-row'
        $trxPath = Join-Path $caseDir 'unit.trx'
        $raw = @(
            '    <UnitTestResult testName="Good" outcome="Passed" />',
            '    <UnitTestResult testName="Bad" outcome="Other" />'
        ) -join "`n"
        New-SyntheticTrx -Path $trxPath -Outcome 'Completed' -Total '2' -Executed '2' -Passed '1' -Failed '0' -RawResultsXml $raw
        $ev = Read-TestRunTrxEvidence -TrxPath $trxPath
        Assert-True (-not $ev.Valid) 'Unknown outcome row must fail'
        Assert-True ($ev.FailureReason -match 'non-passing/unexpected outcome') "Expected unexpected outcome reason, got: $($ev.FailureReason)"
        Assert-True ($ev.PassedTestNames -is [array] -and $ev.PassedTestNames.Count -eq 0) "Unknown outcome row must not certify sibling passing names (count=$($ev.PassedTestNames.Count))"
    }

    # 31. ER-TRX-UNKNOWN control: coherent Passed + Failed run with failed=1 still attests Good
    Invoke-TestCase 'Coherent_passed_and_failed_rows_control_still_attests_good' {
        $caseDir = Join-Path $syntheticRoot '31-coherent-passed-failed-control'
        $trxPath = Join-Path $caseDir 'unit.trx'
        New-SyntheticTrx -Path $trxPath -Outcome 'Failed' -Total '2' -Executed '2' -Passed '1' -Failed '1' -PassedNames @('Good') -FailedNames @('Bad')
        $ev = Read-TestRunTrxEvidence -TrxPath $trxPath
        Assert-True (-not $ev.Valid) 'Coherent failed run must fail'
        Assert-True ($ev.PassedTestNames -is [array] -and $ev.PassedTestNames.Count -eq 1 -and $ev.PassedTestNames[0] -eq 'Good') "Coherent failed run must still attest Good (count=$($ev.PassedTestNames.Count))"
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
