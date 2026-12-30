<#
.SYNOPSIS
Synthetic regression test for scripts/verify-persistence.ps1 failure reporting and coverage validation (PowerShell 5.1+).

.DESCRIPTION
Extracts the child-reporting loop and round-trip coverage try/catch block directly from
scripts/verify-persistence.ps1 via the PowerShell AST and executes them against synthetic inputs
under the exact [ValidateSet] $Reason parameter contract, without invoking dotnet or touching any database.
#>

$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$scriptPath = Join-Path $repoRoot 'scripts/verify-persistence.ps1'

$tokens = $null
$parseErrors = $null
$ast = [System.Management.Automation.Language.Parser]::ParseFile($scriptPath, [ref]$tokens, [ref]$parseErrors)
if ($null -ne $parseErrors -and $parseErrors.Count -gt 0) {
    throw "Failed to parse ${scriptPath}: $($parseErrors[0].Message)"
}

$childLoop = $ast.Find({
    param($node)
    $node -is [System.Management.Automation.Language.ForEachStatementAst] -and
    $node.Variable.VariablePath.UserPath -eq 'child' -and
    $node.Condition.Extent.Text -eq '$verification.Children'
}, $true)

if ($null -eq $childLoop) {
    throw "Could not locate foreach (`$child in `$verification.Children) loop in $scriptPath."
}

$coverageTry = $ast.Find({
    param($node)
    $node -is [System.Management.Automation.Language.TryStatementAst] -and
    $node.Extent.Text -match 'missingPassingProofTables'
}, $true)

if ($null -eq $coverageTry) {
    throw "Could not locate round-trip coverage validation try/catch block in $scriptPath."
}

$loopSource = $childLoop.Extent.Text
$wrapperSource = @"
param(
    [ValidateSet('UserRequested', 'SchemaChanged')]
    [string]`$Reason,
    `$verification
)
`$ErrorActionPreference = 'Stop'
function Write-RedactedLog { param([string]`$Path) }
$loopSource
[pscustomobject]@{
    RetainedReason = `$Reason
}
"@

$syntheticReason = 'SchemaChanged'
$syntheticFailureText = 'postgres exited with 1'
$syntheticVerification = [pscustomobject]@{
    Children = @(
        [pscustomobject]@{
            Name           = 'postgres'
            ExitCode       = 1
            Total          = 194
            Executed       = 194
            PassedCount    = 189
            Failed         = 5
            Skipped        = 0
            Outcome        = 'Failed'
            FailureReasons = @($syntheticFailureText)
            Log            = ''
        }
    )
}

$scriptBlock = [scriptblock]::Create($wrapperSource)
$output = @(& $scriptBlock -Reason $syntheticReason -verification $syntheticVerification)

$textLines = @($output | Where-Object { $_ -is [string] })
$summaryObj = $output | Where-Object { $_ -is [pscustomobject] } | Select-Object -Last 1

if ($null -eq $summaryObj -or $summaryObj.RetainedReason -ne $syntheticReason) {
    $actual = if ($null -eq $summaryObj) { '<missing>' } else { $summaryObj.RetainedReason }
    throw "Expected -Reason '$syntheticReason' to be retained, got '$actual'."
}

$expectedFailureLine = "  postgres failure: $syntheticFailureText"
if (-not ($textLines -contains $expectedFailureLine)) {
    throw "Expected failure line '$expectedFailureLine' in output. Actual: $($textLines -join ' | ')"
}

Write-Output "PASS: verify-persistence child failure loop retains -Reason '$syntheticReason' and emits failure line."

$coverageSource = $coverageTry.Extent.Text
$coverageWrapperSource = @"
param(
    [string]`$catalogPath,
    [string]`$coveragePath,
    [string]`$roundTripCoverageReport,
    `$verification
)
`$ErrorActionPreference = 'Stop'
`$roundTripCoverageExit = 0
$coverageSource
[pscustomobject]@{
    ExitCode = `$roundTripCoverageExit
    Report   = (Get-Content -LiteralPath `$roundTripCoverageReport -Raw -Encoding UTF8 | ConvertFrom-Json)
}
"@
$coverageScriptBlock = [scriptblock]::Create($coverageWrapperSource)

$artifactRoot = [System.IO.Path]::GetFullPath((Join-Path $repoRoot '.artifacts'))
$tempDir = Join-Path $artifactRoot ("brewbot-vp-cov-" + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $tempDir | Out-Null

function Invoke-CoverageCase {
    param(
        [string]$CaseName,
        [string[]]$CatalogTableNames,
        [object[]]$CoverageTables,
        [bool]$ChildPassed,
        [string[]]$PassedTestNames,
        [bool]$ExpectedPassed
    )

    $caseDir = Join-Path $tempDir $CaseName
    New-Item -ItemType Directory -Path $caseDir -Force | Out-Null
    $catPath = Join-Path $caseDir 'catalog.json'
    $covPath = Join-Path $caseDir 'persistence-coverage.json'
    $repPath = Join-Path $caseDir 'roundtrip-coverage.json'

    $catObj = [ordered]@{ tables = @($CatalogTableNames | ForEach-Object { [ordered]@{ name = $_ } }) }
    $covObj = [ordered]@{ tables = @($CoverageTables) }
    [System.IO.File]::WriteAllText($catPath, ($catObj | ConvertTo-Json -Depth 5), [System.Text.UTF8Encoding]::new($false))
    [System.IO.File]::WriteAllText($covPath, ($covObj | ConvertTo-Json -Depth 5), [System.Text.UTF8Encoding]::new($false))

    $verification = [pscustomobject]@{
        Children = @(
            [pscustomobject]@{
                Name            = 'roundtrip'
                Passed          = $ChildPassed
                PassedTestNames = @($PassedTestNames)
            }
        )
    }

    $res = & $coverageScriptBlock -catalogPath $catPath -coveragePath $covPath -roundTripCoverageReport $repPath -verification $verification
    $expectedExit = if ($ExpectedPassed) { 0 } else { 1 }
    if ($res.ExitCode -ne $expectedExit -or [bool]$res.Report.passed -ne $ExpectedPassed) {
        $reason = if ($null -ne $res.Report.reason) { $res.Report.reason } else { '' }
        throw "FAIL [$CaseName]: expected passed=$ExpectedPassed exit=$expectedExit, got passed=$($res.Report.passed) exit=$($res.ExitCode) $reason"
    }
    if (-not ($res.Report.passedRoundTripTestNames -is [array])) {
        throw "FAIL [$CaseName]: passedRoundTripTestNames did not serialize as a JSON array."
    }
    $expectedUniquePassedCount = @($PassedTestNames | Select-Object -Unique).Count
    if ($res.Report.passedRoundTripTestNames.Count -ne $expectedUniquePassedCount) {
        throw "FAIL [$CaseName]: expected $expectedUniquePassedCount passedRoundTripTestNames, got $($res.Report.passedRoundTripTestNames.Count)."
    }
    Write-Output "PASS [$CaseName]: passed=$($res.Report.passed) exit=$($res.ExitCode)"
}

try {
    $realCatalog = Get-Content -LiteralPath (Join-Path $repoRoot 'docs/architecture/schema/catalog.json') -Raw -Encoding UTF8 | ConvertFrom-Json
    $realCatalogNames = @($realCatalog.tables | ForEach-Object { [string]$_.name })
    $allRows = @($realCatalogNames | ForEach-Object { [ordered]@{ name = $_; test = "ModRoundTripTests.Proof_$_" } })
    $allTests = @($realCatalogNames | ForEach-Object { "BrewBotApp.RoundTrip.IntegrationTests.ModRoundTripTests.Proof_$_" })

    # 1. Exact match against real 75-table catalog.json
    Invoke-CoverageCase -CaseName 'exact-real-75' -CatalogTableNames $realCatalogNames -CoverageTables $allRows -ChildPassed $true -PassedTestNames $allTests -ExpectedPassed $true

    # 2. Exact match against a different catalog size (proves no hardcoded 74 or 75)
    Invoke-CoverageCase -CaseName 'exact-small-2' -CatalogTableNames @('alpha', 'beta') `
        -CoverageTables @([ordered]@{ name = 'alpha'; test = 'T.A' }, [ordered]@{ name = 'beta'; test = 'T.B' }) `
        -ChildPassed $true -PassedTestNames @('Ns.T.A', 'Ns.T.B') -ExpectedPassed $true

    # 3. Missing table (74 of 75)
    $missingRows = @($allRows | Select-Object -Skip 1)
    Invoke-CoverageCase -CaseName 'missing-table' -CatalogTableNames $realCatalogNames -CoverageTables $missingRows -ChildPassed $true -PassedTestNames $allTests -ExpectedPassed $false

    # 4. Duplicate table keeping total count equal to catalog (75)
    $dupRows = @($allRows | Select-Object -Skip 1) + @([ordered]@{ name = $realCatalogNames[1]; test = "ModRoundTripTests.Proof_$($realCatalogNames[1])" })
    Invoke-CoverageCase -CaseName 'duplicate-table' -CatalogTableNames $realCatalogNames -CoverageTables $dupRows -ChildPassed $true -PassedTestNames $allTests -ExpectedPassed $false

    # 5. Substitution keeping total count equal to catalog (75)
    $subRows = @($allRows | Select-Object -Skip 1) + @([ordered]@{ name = 'substituted_table'; test = 'ModRoundTripTests.Proof_substituted_table' })
    $subTests = @($allTests) + @('BrewBotApp.RoundTrip.IntegrationTests.ModRoundTripTests.Proof_substituted_table')
    Invoke-CoverageCase -CaseName 'substitution-table' -CatalogTableNames $realCatalogNames -CoverageTables $subRows -ChildPassed $true -PassedTestNames $subTests -ExpectedPassed $false

    # 6. Case-only substitution (ordinal check)
    $caseName = $realCatalogNames[0].ToUpperInvariant()
    $caseRows = @($allRows | Select-Object -Skip 1) + @([ordered]@{ name = $caseName; test = "ModRoundTripTests.Proof_$caseName" })
    $caseTests = @($allTests) + @("BrewBotApp.RoundTrip.IntegrationTests.ModRoundTripTests.Proof_$caseName")
    Invoke-CoverageCase -CaseName 'case-substitution' -CatalogTableNames $realCatalogNames -CoverageTables $caseRows -ChildPassed $true -PassedTestNames $caseTests -ExpectedPassed $false

    # 7. Blank/empty table name
    $blankRows = @($allRows | Select-Object -Skip 1) + @([ordered]@{ name = '   '; test = 'ModRoundTripTests.Proof_blank' })
    Invoke-CoverageCase -CaseName 'blank-table-name' -CatalogTableNames $realCatalogNames -CoverageTables $blankRows -ChildPassed $true -PassedTestNames $allTests -ExpectedPassed $false

    # 8. Failed roundtrip child with complete coverage and proof names
    Invoke-CoverageCase -CaseName 'failed-child' -CatalogTableNames $realCatalogNames -CoverageTables $allRows -ChildPassed $false -PassedTestNames $allTests -ExpectedPassed $false

    # 9. Missing passing proof test
    $missingProofTests = @($allTests | Select-Object -Skip 1)
    Invoke-CoverageCase -CaseName 'missing-proof' -CatalogTableNames $realCatalogNames -CoverageTables $allRows -ChildPassed $true -PassedTestNames $missingProofTests -ExpectedPassed $false

    Write-Output 'PASS: all verify-persistence coverage validation cases passed.'
}
finally {
    $owned = Get-Item -LiteralPath $tempDir
    if ($owned.FullName -ne $tempDir -or $owned.Parent.FullName -ne $artifactRoot -or
        ($owned.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
        throw 'Refusing to clean an unexpected coverage test directory.'
    }
    Remove-Item -LiteralPath $owned.FullName -Recurse -Force
}
