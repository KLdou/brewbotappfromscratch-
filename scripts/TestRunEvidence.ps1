<#
.SYNOPSIS
Shared per-child test execution and TRX evidence validation helpers (PowerShell 5.1+).

.DESCRIPTION
Dot-source this file and call:
  - Read-TestRunTrxEvidence -TrxPath <exact-trx-path>
  - Test-ExpectedChildTestRuns -ExpectedChildren <array> -ActualResults <array>

Fails closed on missing/duplicate/unexpected children, missing/null/nonzero exit codes,
missing expected named TRX (no sibling substitution), malformed XML, missing/invalid
counters, executed <= 0, failed > 0, or non-passing run outcomes.
#>

function ConvertTo-NonNegativeInt {
    param(
        [AllowNull()]
        [object]$Value,
        [ref]$Result
    )

    if ($null -eq $Value) {
        return $false
    }

    $text = ([string]$Value).Trim()
    if ([string]::IsNullOrEmpty($text)) {
        return $false
    }

    $parsed = 0
    if (-not [int]::TryParse($text, [System.Globalization.NumberStyles]::None, [System.Globalization.CultureInfo]::InvariantCulture, [ref]$parsed)) {
        return $false
    }

    if ($parsed -lt 0) {
        return $false
    }

    $Result.Value = $parsed
    return $true
}

function Read-TestRunTrxEvidence {
    param(
        [Parameter(Mandatory = $true)]
        [string]$TrxPath
    )

    $baseResult = [ordered]@{
        Valid                = $false
        FailureReason        = $null
        TrxPath              = $TrxPath
        Outcome              = $null
        Total                = 0
        Executed             = 0
        Passed               = 0
        Failed               = 0
        Skipped              = 0
        WorkerProcessorCount = 'not recorded'
        PassedTestNames      = @()
    }

    if ([string]::IsNullOrWhiteSpace($TrxPath) -or -not (Test-Path -LiteralPath $TrxPath -PathType Leaf)) {
        $baseResult.FailureReason = "Expected TRX file was not found: $TrxPath"
        return [pscustomobject]$baseResult
    }

    $xmlDoc = New-Object System.Xml.XmlDocument
    $readerSettings = New-Object System.Xml.XmlReaderSettings
    $readerSettings.DtdProcessing = [System.Xml.DtdProcessing]::Prohibit
    $readerSettings.XmlResolver = $null

    $fileStream = $null
    $xmlReader = $null
    try {
        $fileStream = [System.IO.File]::OpenRead($TrxPath)
        $xmlReader = [System.Xml.XmlReader]::Create($fileStream, $readerSettings)
        $xmlDoc.Load($xmlReader)
    }
    catch {
        $baseResult.FailureReason = "Expected TRX file is not valid XML: $TrxPath"
        return [pscustomobject]$baseResult
    }
    finally {
        if ($null -ne $xmlReader) { $xmlReader.Dispose() }
        if ($null -ne $fileStream) { $fileStream.Dispose() }
    }

    $testRun = $xmlDoc.TestRun
    if ($null -eq $testRun -or $null -eq $testRun.ResultSummary) {
        $baseResult.FailureReason = "TRX file is missing TestRun/ResultSummary: $TrxPath"
        return [pscustomobject]$baseResult
    }

    $summaryNode = $testRun.ResultSummary
    $outcomeAttr = $summaryNode.Attributes['outcome']
    $rawOutcome = if ($null -ne $outcomeAttr) { ([string]$outcomeAttr.Value).Trim() } else { '' }
    $knownPassingOutcomes = @('Completed', 'Passed')
    $knownDiagnosticOutcomes = @('Failed', 'Aborted', 'Error', 'Timeout', 'Inconclusive', 'NotExecuted', 'NotRunnable', 'Pending', 'InProgress', 'Disconnected', 'Warning')
    $normalizedOutcome = 'Unknown'
    $isKnownPassingOutcome = $false
    if ([string]::IsNullOrEmpty($rawOutcome)) {
        $normalizedOutcome = 'Missing'
    }
    else {
        foreach ($candidate in $knownPassingOutcomes) {
            if ([string]::Equals($rawOutcome, $candidate, [System.StringComparison]::Ordinal)) {
                $normalizedOutcome = $candidate
                $isKnownPassingOutcome = $true
                break
            }
        }
        if (-not $isKnownPassingOutcome) {
            foreach ($candidate in $knownDiagnosticOutcomes) {
                if ([string]::Equals($rawOutcome, $candidate, [System.StringComparison]::Ordinal)) {
                    $normalizedOutcome = $candidate
                    break
                }
            }
        }
    }
    $baseResult.Outcome = $normalizedOutcome

    $counterNode = $summaryNode.Counters
    if ($null -eq $counterNode) {
        $baseResult.FailureReason = "TRX file is missing ResultSummary/Counters: $TrxPath"
        return [pscustomobject]$baseResult
    }

    $total = 0
    $executed = 0
    $passed = 0
    $failed = 0

    $totalAttr = $counterNode.Attributes['total']
    $executedAttr = $counterNode.Attributes['executed']
    $passedAttr = $counterNode.Attributes['passed']
    $failedAttr = $counterNode.Attributes['failed']

    if ($null -eq $totalAttr -or -not (ConvertTo-NonNegativeInt -Value $totalAttr.Value -Result ([ref]$total)) -or
        $null -eq $executedAttr -or -not (ConvertTo-NonNegativeInt -Value $executedAttr.Value -Result ([ref]$executed)) -or
        $null -eq $passedAttr -or -not (ConvertTo-NonNegativeInt -Value $passedAttr.Value -Result ([ref]$passed)) -or
        $null -eq $failedAttr -or -not (ConvertTo-NonNegativeInt -Value $failedAttr.Value -Result ([ref]$failed))) {
        $baseResult.FailureReason = "TRX file has missing or malformed required counters (total/executed/passed/failed): $TrxPath"
        return [pscustomobject]$baseResult
    }

    $hasNotExecuted = $false
    $notExecuted = 0
    $notExecutedAttr = $counterNode.Attributes['notExecuted']
    if ($null -ne $notExecutedAttr) {
        if (-not (ConvertTo-NonNegativeInt -Value $notExecutedAttr.Value -Result ([ref]$notExecuted))) {
            $baseResult.FailureReason = "TRX file has malformed notExecuted counter: $TrxPath"
            return [pscustomobject]$baseResult
        }
        $hasNotExecuted = $true
    }

    $problemCounters = @()
    foreach ($badAttrName in @('error', 'timeout', 'aborted', 'inconclusive', 'passedButRunAborted')) {
        $attr = $counterNode.Attributes[$badAttrName]
        if ($null -ne $attr) {
            $attrVal = 0
            if (-not (ConvertTo-NonNegativeInt -Value $attr.Value -Result ([ref]$attrVal))) {
                $baseResult.FailureReason = "TRX file has malformed $badAttrName counter: $TrxPath"
                return [pscustomobject]$baseResult
            }
            if ($attrVal -gt 0) {
                $problemCounters += "$badAttrName=$attrVal"
            }
        }
    }

    $passedNames = @()
    if ($null -ne $testRun.Results -and $null -ne $testRun.Results.UnitTestResult) {
        $passedNames = @($testRun.Results.UnitTestResult | Where-Object { $_.outcome -eq 'Passed' } | ForEach-Object { [string]$_.testName })
    }

    $workerMatch = [regex]::Match($xmlDoc.OuterXml, 'DOTNET_WORKER_PROCESSOR_COUNT=(\d+)')
    if ($workerMatch.Success) {
        $baseResult.WorkerProcessorCount = $workerMatch.Groups[1].Value
    }

    $totalLong = [long]$total
    $executedLong = [long]$executed
    $passedLong = [long]$passed
    $failedLong = [long]$failed
    $remainderLong = $totalLong - $executedLong
    $skipped = if ($remainderLong -ge 0L) { [int]$remainderLong } else { 0 }

    $baseResult.Total = $total
    $baseResult.Executed = $executed
    $baseResult.Passed = $passed
    $baseResult.Failed = $failed
    $baseResult.Skipped = $skipped
    $baseResult.PassedTestNames = $passedNames

    $failureReasons = @()
    if (-not $isKnownPassingOutcome) {
        if ($normalizedOutcome -eq 'Missing') {
            $failureReasons += 'TRX run outcome is missing.'
        }
        elseif ($normalizedOutcome -eq 'Unknown') {
            $failureReasons += 'TRX run outcome is unrecognized.'
        }
        else {
            $failureReasons += "TRX run outcome '$normalizedOutcome' does not indicate a passing completed run."
        }
    }
    if ($executedLong -gt $totalLong) {
        $failureReasons += "TRX counters are inconsistent: executed ($executed) exceeds total ($total)."
    }
    if (($passedLong + $failedLong) -gt $executedLong) {
        $failureReasons += "TRX counters are inconsistent: passed ($passed) + failed ($failed) exceeds executed ($executed)."
    }
    if ($hasNotExecuted -and $remainderLong -ge 0L -and ([long]$notExecuted -gt $remainderLong)) {
        $failureReasons += "TRX counters are inconsistent: notExecuted ($notExecuted) exceeds total - executed ($remainderLong)."
    }
    if ($executed -le 0) {
        $failureReasons += "Zero tests were executed (total=$total, executed=$executed, skipped=$skipped)."
    }
    if ($failed -gt 0) {
        $failureReasons += "TRX reported failed tests (failed=$failed, executed=$executed, passed=$passed)."
    }
    elseif ($executed -gt 0 -and $passedLong -ne $executedLong) {
        $failureReasons += "TRX reported incomplete passing executions (passed=$passed, executed=$executed, failed=$failed)."
    }
    if ($problemCounters.Count -gt 0) {
        $failureReasons += "TRX reported non-zero error/abort counters ($($problemCounters -join ', '))."
    }

    if ($failureReasons.Count -eq 0) {
        $baseResult.Valid = $true
    }
    else {
        $baseResult.FailureReason = ($failureReasons -join ' ')
    }

    return [pscustomobject]$baseResult
}

function Test-ExpectedChildTestRuns {
    param(
        [Parameter(Mandatory = $true)]
        [object[]]$ExpectedChildren,
        [Parameter(Mandatory = $false)]
        [AllowEmptyCollection()]
        [object[]]$ActualResults = @()
    )

    $globalErrors = @()
    $expectedByName = @{}
    $orderedExpectedNames = @()

    foreach ($child in $ExpectedChildren) {
        if ($null -eq $child -or [string]::IsNullOrWhiteSpace([string]$child.Name)) {
            $globalErrors += 'Expected child definition is missing Name.'
            continue
        }

        $key = ([string]$child.Name).Trim().ToLowerInvariant()
        if ($expectedByName.ContainsKey($key)) {
            $globalErrors += "Duplicate expected child definition '$($child.Name)'."
            continue
        }

        $expectedByName[$key] = $child
        $orderedExpectedNames += $key
    }

    if ($orderedExpectedNames.Count -eq 0) {
        $globalErrors += 'No expected child test runs were defined.'
    }

    $actualByName = @{}
    foreach ($actual in $ActualResults) {
        if ($null -eq $actual -or -not ($actual.PSObject.Properties.Name -contains 'Name') -or [string]::IsNullOrWhiteSpace([string]$actual.Name)) {
            $globalErrors += 'Actual child result is missing Name.'
            continue
        }

        $key = ([string]$actual.Name).Trim().ToLowerInvariant()
        if (-not $expectedByName.ContainsKey($key)) {
            $globalErrors += "Unexpected child result '$($actual.Name)'."
            continue
        }

        if (-not $actualByName.ContainsKey($key)) {
            $actualByName[$key] = @()
        }
        $actualByName[$key] += $actual
        if ($actualByName[$key].Count -eq 2) {
            $globalErrors += "Duplicate child result for '$($actual.Name)'."
        }
    }

    $children = @()
    $allChildrenPassed = ($orderedExpectedNames.Count -gt 0)
    $workerProcessorCount = 'not recorded'

    foreach ($key in $orderedExpectedNames) {
        $child = $expectedByName[$key]
        $name = [string]$child.Name
        $trxFileName = if ($child.PSObject.Properties.Name -contains 'TrxFileName' -and -not [string]::IsNullOrWhiteSpace([string]$child.TrxFileName)) {
            [string]$child.TrxFileName
        }
        else {
            "$name.trx"
        }

        $expectedTrxPath = Join-Path ([string]$child.ResultsDirectory) $trxFileName
        $evidence = Read-TestRunTrxEvidence -TrxPath $expectedTrxPath
        if ($evidence.WorkerProcessorCount -ne 'not recorded' -and $workerProcessorCount -eq 'not recorded') {
            $workerProcessorCount = $evidence.WorkerProcessorCount
        }

        $matchingActuals = if ($actualByName.ContainsKey($key)) { @($actualByName[$key]) } else { @() }
        $childFailureReasons = @()
        $exitCode = $null
        $logPath = $null

        if ($matchingActuals.Count -eq 0) {
            $childFailureReasons += "Missing child result for '$name'."
        }
        else {
            if ($matchingActuals.Count -gt 1) {
                $childFailureReasons += "Duplicate child results ($($matchingActuals.Count)) recorded for '$name'."
            }

            $actual = $matchingActuals[0]
            if ($actual.PSObject.Properties.Name -contains 'Log') {
                $logPath = $actual.Log
            }

            $hasExitProp = $actual.PSObject.Properties.Name -contains 'ExitCode'
            $rawExit = if ($hasExitProp) { $actual.ExitCode } else { $null }
            $parsedExit = 0
            if ($null -eq $rawExit -or -not [int]::TryParse(([string]$rawExit).Trim(), [System.Globalization.NumberStyles]::Integer, [System.Globalization.CultureInfo]::InvariantCulture, [ref]$parsedExit)) {
                $childFailureReasons += "Missing or non-numeric exit code for '$name'."
            }
            else {
                $exitCode = $parsedExit
                if ($exitCode -ne 0) {
                    $childFailureReasons += "Child '$name' exited with code $exitCode."
                }
            }
        }

        if (-not $evidence.Valid -and -not [string]::IsNullOrWhiteSpace([string]$evidence.FailureReason)) {
            $childFailureReasons += [string]$evidence.FailureReason
        }

        $childPassed = ($childFailureReasons.Count -eq 0) -and $evidence.Valid
        if (-not $childPassed) {
            $allChildrenPassed = $false
        }

        $children += [pscustomobject]@{
            Name                 = $name
            Passed               = $childPassed
            ExitCode             = $exitCode
            TrxPath              = $expectedTrxPath
            Outcome              = $evidence.Outcome
            Total                = $evidence.Total
            Executed             = $evidence.Executed
            PassedCount          = $evidence.Passed
            Failed               = $evidence.Failed
            Skipped              = $evidence.Skipped
            FailureReasons       = $childFailureReasons
            PassedTestNames      = $evidence.PassedTestNames
            WorkerProcessorCount = $evidence.WorkerProcessorCount
            Log                  = $logPath
        }
    }

    return [pscustomobject]@{
        Passed               = ($globalErrors.Count -eq 0 -and $allChildrenPassed)
        GlobalErrors         = $globalErrors
        Children             = $children
        WorkerProcessorCount = $workerProcessorCount
    }
}
