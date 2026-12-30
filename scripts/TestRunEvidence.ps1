<#
.SYNOPSIS
Shared per-child test execution and TRX evidence validation helpers (PowerShell 5.1+).

.DESCRIPTION
Dot-source this file and call:
  - Read-TestRunTrxEvidence -TrxPath <exact-trx-path>
  - Test-ExpectedChildTestRuns -ExpectedChildren <array> -ActualResults <array>

Fails closed on missing/duplicate/unexpected children, missing/null/nonzero exit codes,
missing expected named TRX (no sibling substitution), malformed XML, missing/invalid
counters, executed <= 0, failed > 0, non-passing run outcomes, or flat UnitTestResult
row-to-counter reconciliation mismatches (including missing/extra/nested rows).
Note on skipped rows: flat dotnet/VSTest TRX emits skipped tests as top-level
UnitTestResult rows with outcome="NotExecuted" (or "Skipped"); these reconcile against
Counters skipped = (total - executed), allowing runs with executed passes plus skips
while rejecting skipped-only runs (executed == 0) and counter/row mismatches.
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

    # Single-pass O(n) reconciliation of flat top-level Results/UnitTestResult rows against Counters.
    $passedNamesList = New-Object System.Collections.Generic.List[string]
    $resultsElements = New-Object System.Collections.Generic.List[object]
    foreach ($childNode in $testRun.ChildNodes) {
        if ($childNode.NodeType -eq [System.Xml.XmlNodeType]::Element -and [string]::Equals($childNode.LocalName, 'Results', [System.StringComparison]::Ordinal)) {
            $resultsElements.Add($childNode) | Out-Null
        }
    }

    $rowPassed = 0
    $rowFailed = 0
    $rowSkipped = 0
    $rowOther = 0
    $missingOutcomeRows = 0
    $hasUnsupportedChildElement = $false
    $hasNestedResults = $false

    if ($resultsElements.Count -eq 1) {
        foreach ($resChild in $resultsElements[0].ChildNodes) {
            if ($resChild.NodeType -ne [System.Xml.XmlNodeType]::Element) {
                continue
            }
            if (-not [string]::Equals($resChild.LocalName, 'UnitTestResult', [System.StringComparison]::Ordinal)) {
                $hasUnsupportedChildElement = $true
                continue
            }

            foreach ($grandChild in $resChild.ChildNodes) {
                if ($grandChild.NodeType -eq [System.Xml.XmlNodeType]::Element -and (
                        [string]::Equals($grandChild.LocalName, 'InnerResults', [System.StringComparison]::Ordinal) -or
                        [string]::Equals($grandChild.LocalName, 'UnitTestResult', [System.StringComparison]::Ordinal))) {
                    $hasNestedResults = $true
                    break
                }
            }

            $rowOutcomeAttr = $resChild.Attributes['outcome']
            $rowOutcome = if ($null -ne $rowOutcomeAttr) { ([string]$rowOutcomeAttr.Value).Trim() } else { '' }
            if ([string]::IsNullOrEmpty($rowOutcome)) {
                $missingOutcomeRows++
                continue
            }

            if ([string]::Equals($rowOutcome, 'Passed', [System.StringComparison]::Ordinal)) {
                $rowPassed++
                $nameAttr = $resChild.Attributes['testName']
                $passedNamesList.Add($(if ($null -ne $nameAttr) { [string]$nameAttr.Value } else { '' })) | Out-Null
            }
            elseif ([string]::Equals($rowOutcome, 'Failed', [System.StringComparison]::Ordinal)) {
                $rowFailed++
            }
            elseif ([string]::Equals($rowOutcome, 'NotExecuted', [System.StringComparison]::Ordinal) -or
                    [string]::Equals($rowOutcome, 'Skipped', [System.StringComparison]::Ordinal)) {
                $rowSkipped++
            }
            else {
                $rowOther++
            }
        }
    }

    $isDocumentConsistent = $true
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
        $isDocumentConsistent = $false
        $failureReasons += "TRX counters are inconsistent: executed ($executed) exceeds total ($total)."
    }
    if (($passedLong + $failedLong) -gt $executedLong) {
        $isDocumentConsistent = $false
        $failureReasons += "TRX counters are inconsistent: passed ($passed) + failed ($failed) exceeds executed ($executed)."
    }
    if ($hasNotExecuted -and $remainderLong -ge 0L -and ([long]$notExecuted -gt $remainderLong)) {
        $isDocumentConsistent = $false
        $failureReasons += "TRX counters are inconsistent: notExecuted ($notExecuted) exceeds total - executed ($remainderLong)."
    }

    if ($resultsElements.Count -gt 1) {
        $isDocumentConsistent = $false
        $failureReasons += 'TRX file contains multiple Results elements (ambiguous shape).'
    }
    elseif ($resultsElements.Count -eq 0) {
        if ($total -gt 0 -or $executed -gt 0) {
            $isDocumentConsistent = $false
            $failureReasons += "TRX file is missing Results/UnitTestResult rows (expected total=$total)."
        }
    }
    else {
        if ($hasUnsupportedChildElement) {
            $isDocumentConsistent = $false
            $failureReasons += 'TRX Results contains unsupported element type (flat UnitTestResult only).'
        }
        if ($hasNestedResults) {
            $isDocumentConsistent = $false
            $failureReasons += 'TRX contains unsupported nested UnitTestResult/InnerResults shape.'
        }
        if ($missingOutcomeRows -gt 0) {
            $isDocumentConsistent = $false
            $failureReasons += "TRX contains $missingOutcomeRows UnitTestResult row(s) missing outcome attribute."
        }

        $rowTotal = $rowPassed + $rowFailed + $rowSkipped + $rowOther
        $rowExecuted = $rowPassed + $rowFailed + $rowOther
        if ($rowTotal -ne $total) {
            $isDocumentConsistent = $false
            $failureReasons += "TRX UnitTestResult row count ($rowTotal) does not match Counters total ($total)."
        }
        if ($rowExecuted -ne $executed) {
            $isDocumentConsistent = $false
            $failureReasons += "TRX executed UnitTestResult rows ($rowExecuted) do not match Counters executed ($executed)."
        }
        if ($rowPassed -ne $passed) {
            $isDocumentConsistent = $false
            $failureReasons += "TRX passed UnitTestResult rows ($rowPassed) do not match Counters passed ($passed)."
        }
        if ($rowFailed -ne $failed) {
            $isDocumentConsistent = $false
            $failureReasons += "TRX failed UnitTestResult rows ($rowFailed) do not match Counters failed ($failed)."
        }
        if ($rowSkipped -ne $skipped) {
            $isDocumentConsistent = $false
            $failureReasons += "TRX skipped/NotExecuted UnitTestResult rows ($rowSkipped) do not match Counters skipped ($skipped)."
        }
        if ($rowOther -gt 0) {
            $isDocumentConsistent = $false
            $failureReasons += "TRX contains $rowOther UnitTestResult row(s) with non-passing/unexpected outcome."
        }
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

    # Coherent failed runs still fail but retain passing test names; inconsistent documents never certify names.
    if ($isDocumentConsistent) { $baseResult.PassedTestNames = $passedNamesList.ToArray() }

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
