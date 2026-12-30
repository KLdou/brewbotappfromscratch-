param(
    [string]$EnvFile,
    [string]$Configuration = 'Release',
    [ValidateSet('UserRequested', 'SchemaChanged')]
    [string]$Reason,
    [ValidateSet(0, 4)]
    [int]$PostgresMaxParallelThreads = 0
)

$ErrorActionPreference = 'Stop'

if ([string]::IsNullOrWhiteSpace($Reason)) {
    Write-Error "Mutating persistence verification requires an explicit -Reason ('UserRequested' or 'SchemaChanged') under the targeted integration policy (docs/decisions/2026-10-11-targeted-integration-tests.md)."
    exit 1
}

$repoRoot = Split-Path -Parent $PSScriptRoot
. (Join-Path $PSScriptRoot 'TestRunEvidence.ps1')
. (Join-Path $PSScriptRoot 'VerificationLogRedaction.ps1')
Set-Location -LiteralPath $repoRoot

$runId = [Guid]::NewGuid().ToString('N')
$stopwatch = [Diagnostics.Stopwatch]::StartNew()
$logicalProcessorCount = (Get-CimInstance Win32_ComputerSystem).NumberOfLogicalProcessors
$artifactDirectory = Join-Path $repoRoot ".artifacts/persistence-verification/$runId"
New-Item -ItemType Directory -Path $artifactDirectory -Force | Out-Null
$env:BREWBOT_TEST_RUN_ID = $runId
$env:BREWBOT_TEST_OWNERSHIP_DIR = Join-Path $repoRoot '.artifacts/owned-test-databases'
$env:BREWBOT_TEST_RUNNER_PID = [string]$PID
$env:BREWBOT_TEST_RUNNER_START_UTC_TICKS = [string][Diagnostics.Process]::GetCurrentProcess().StartTime.ToUniversalTime().Ticks
$env:BREWBOT_TEST_SCHEMA_EVIDENCE_DIR = Join-Path $artifactDirectory 'schema-exports'
if (-not [string]::IsNullOrWhiteSpace($EnvFile)) {
    $env:BREWBOT_TEST_ENV_FILE = (Resolve-Path -LiteralPath $EnvFile).Path
}

$buildLog = Join-Path $artifactDirectory 'build.log'
$buildExit = 0
$projectResults = @()
$expectedChildren = @()
$cleanupExit = 0
$workerProcessorCount = 'not recorded'
$roundTripCoverageExit = 0
$roundTripCoverageReport = 'not run'
$verification = $null
$supportDll = Join-Path $repoRoot "server/tests/BrewBotApp.TestSupport/bin/$Configuration/net10.0/BrewBotApp.TestSupport.dll"

try {
    & (Join-Path $PSScriptRoot 'check-code-style.ps1') *> (Join-Path $artifactDirectory 'code-style.log')
    $styleExit = $LASTEXITCODE
    if ($styleExit -ne 0) { throw "Code-style verification failed with exit code $styleExit." }
    & dotnet build server/BrewBotApp.slnx -c $Configuration -m *> $buildLog
    $buildExit = $LASTEXITCODE
    if ($buildExit -eq 0) {
        $projects = @(
            @{ Name = 'unit'; Path = 'server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj'; MaxParallelThreads = 0 },
            @{ Name = 'postgres'; Path = 'server/tests/BrewBotApp.Postgres.IntegrationTests/BrewBotApp.Postgres.IntegrationTests.csproj'; MaxParallelThreads = $PostgresMaxParallelThreads },
            @{ Name = 'roundtrip'; Path = 'server/tests/BrewBotApp.RoundTrip.IntegrationTests/BrewBotApp.RoundTrip.IntegrationTests.csproj'; MaxParallelThreads = 0 }
        )
        $expectedChildren = @(foreach ($project in $projects) {
            [pscustomobject]@{
                Name             = $project.Name
                ResultsDirectory = (Join-Path $artifactDirectory "$($project.Name)-results")
                TrxFileName      = "$($project.Name).trx"
            }
        })

        $jobs = foreach ($project in $projects) {
            $projectName = $project.Name
            $projectPath = $project.Path
            $projectMaxParallelThreads = $project.MaxParallelThreads
            $logPath = Join-Path $artifactDirectory "$projectName.log"
            $resultsPath = Join-Path $artifactDirectory "$projectName-results"
            New-Item -ItemType Directory -Path $resultsPath -Force | Out-Null
            Start-Job -ArgumentList $repoRoot, $projectName, $projectPath, $logPath, $resultsPath, $Configuration, $projectMaxParallelThreads -ScriptBlock {
                param($Root, $Name, $Path, $Log, $Results, $Config, $MaxParallelThreads)
                Set-Location -LiteralPath $Root
                & dotnet test $Path -c $Config --framework net10.0 --no-build --no-restore `
                    --logger "trx;LogFileName=$Name.trx" --results-directory $Results `
                    -- 'RunConfiguration.MaxCpuCount=0' "xUnit.MaxParallelThreads=$MaxParallelThreads" *> $Log
                [pscustomobject]@{ Name = $Name; ExitCode = $LASTEXITCODE; Log = $Log }
            }
        }

        $jobs | Wait-Job -Timeout 1800 | Out-Null
        $running = @($jobs | Where-Object State -eq 'Running')
        foreach ($job in $running) { Stop-Job -Job $job }
        foreach ($job in $jobs) {
            $received = @(Receive-Job -Job $job -ErrorAction Continue)
            foreach ($result in $received) { if ($result -is [pscustomobject] -and $result.PSObject.Properties.Name -contains 'ExitCode') { $projectResults += $result } }
            Remove-Job -Job $job
        }

        $verification = Test-ExpectedChildTestRuns -ExpectedChildren $expectedChildren -ActualResults $projectResults
        $workerProcessorCount = $verification.WorkerProcessorCount
    }
}
finally {
    if (Test-Path -LiteralPath $supportDll) {
        $cleanupLog = Join-Path $artifactDirectory 'cleanup.log'
        $cleanupReport = Join-Path $artifactDirectory 'cleanup-report.json'
        & dotnet $supportDll cleanup --report $cleanupReport *> $cleanupLog
        $cleanupExit = $LASTEXITCODE
    }
    else {
        $cleanupExit = 1
        Set-Content -LiteralPath (Join-Path $artifactDirectory 'cleanup.log') -Value 'Test-support cleanup command was unavailable.'
    }
}

Write-Output "Persistence verification reason: $Reason"
Write-Output "Build exit: $buildExit"
Write-Output "Logical processors: $logicalProcessorCount"
Write-Output "Test worker Environment.ProcessorCount: $workerProcessorCount"
Write-Output "Concurrency: bare build -m; independent test projects in parallel; RunConfiguration.MaxCpuCount=0; unit/roundtrip xUnit.MaxParallelThreads=0; postgres xUnit.MaxParallelThreads=$PostgresMaxParallelThreads; parallel job timeout: 1800s"
Write-RedactedLog $buildLog
if ($null -ne $verification) {
    foreach ($globalError in $verification.GlobalErrors) {
        Write-Output "Child verification error: $globalError"
    }
    foreach ($child in $verification.Children) {
        $exitDisplay = if ($null -eq $child.ExitCode) { 'missing' } else { [string]$child.ExitCode }
        Write-Output "$($child.Name) test exit: $exitDisplay; total: $($child.Total); executed: $($child.Executed); passed: $($child.PassedCount); failed: $($child.Failed); skipped: $($child.Skipped); outcome: $($child.Outcome)"
        foreach ($failureReason in $child.FailureReasons) {
            Write-Output "  $($child.Name) failure: $failureReason"
        }
        if (-not [string]::IsNullOrWhiteSpace([string]$child.Log)) {
            Write-RedactedLog $child.Log
        }
    }
}
$catalogPath = Join-Path $repoRoot 'docs/architecture/schema/catalog.json'
$coveragePath = Join-Path $repoRoot 'server/tests/BrewBotApp.RoundTrip.IntegrationTests/persistence-coverage.json'
$roundTripCoverageReport = Join-Path $artifactDirectory 'roundtrip-coverage.json'
try {
    $catalog = Get-Content -LiteralPath $catalogPath -Raw -Encoding UTF8 | ConvertFrom-Json
    $coverage = Get-Content -LiteralPath $coveragePath -Raw -Encoding UTF8 | ConvertFrom-Json
    if ($null -eq $catalog -or $null -eq $catalog.tables -or $null -eq $coverage -or $null -eq $coverage.tables) {
        throw 'Catalog or coverage manifest is missing the tables collection.'
    }
    $roundTripChild = if ($null -ne $verification) { $verification.Children | Where-Object Name -eq 'roundtrip' | Select-Object -First 1 } else { $null }
    if ($null -eq $roundTripChild -or $null -eq $roundTripChild.PassedTestNames) {
        throw 'Round-trip child run did not produce readable TRX evidence.'
    }

    $ordinalComparer = [System.StringComparer]::Ordinal
    $catalogSet = [System.Collections.Generic.HashSet[string]]::new($ordinalComparer)
    $catalogDuplicates = [System.Collections.Generic.List[string]]::new()
    $catalogBlankCount = 0
    foreach ($table in @($catalog.tables)) {
        if ($null -eq $table -or -not ($table.name -is [string]) -or [string]::IsNullOrWhiteSpace($table.name)) {
            $catalogBlankCount++
            continue
        }
        $tableName = [string]$table.name
        if (-not $catalogSet.Add($tableName)) {
            $catalogDuplicates.Add($tableName)
        }
    }

    $coverageSet = [System.Collections.Generic.HashSet[string]]::new($ordinalComparer)
    $coverageDuplicates = [System.Collections.Generic.List[string]]::new()
    $coverageBlankCount = 0
    $passedNames = @($roundTripChild.PassedTestNames)
    $missingProofList = [System.Collections.Generic.List[string]]::new()
    foreach ($table in @($coverage.tables)) {
        if ($null -eq $table -or -not ($table.name -is [string]) -or [string]::IsNullOrWhiteSpace($table.name)) {
            $coverageBlankCount++
            $missingProofList.Add('<blank>')
            continue
        }
        $tableName = [string]$table.name
        if (-not $coverageSet.Add($tableName)) {
            $coverageDuplicates.Add($tableName)
        }
        $testName = if ($table.test -is [string]) { [string]$table.test } else { '' }
        if ([string]::IsNullOrWhiteSpace($testName)) {
            $missingProofList.Add($tableName)
            continue
        }
        $expectedSuffix = "." + $testName
        $hasProof = $false
        foreach ($passedName in $passedNames) {
            if ($passedName -is [string] -and $passedName.EndsWith($expectedSuffix, [StringComparison]::Ordinal)) {
                $hasProof = $true
                break
            }
        }
        if (-not $hasProof) {
            $missingProofList.Add($tableName)
        }
    }

    $missingFromCoverage = [System.Collections.Generic.List[string]]::new()
    foreach ($name in $catalogSet) {
        if (-not $coverageSet.Contains($name)) {
            $missingFromCoverage.Add($name)
        }
    }
    $extraInCoverage = [System.Collections.Generic.List[string]]::new()
    foreach ($name in $coverageSet) {
        if (-not $catalogSet.Contains($name)) {
            $extraInCoverage.Add($name)
        }
    }

    $passedSet = [System.Collections.Generic.HashSet[string]]::new($ordinalComparer)
    foreach ($passedName in $passedNames) {
        if ($passedName -is [string] -and -not [string]::IsNullOrEmpty($passedName)) {
            [void]$passedSet.Add($passedName)
        }
    }

    $passedList = [System.Collections.Generic.List[string]]::new($passedSet)
    $missingFromCoverage.Sort($ordinalComparer)
    $extraInCoverage.Sort($ordinalComparer)
    $catalogDuplicates.Sort($ordinalComparer)
    $coverageDuplicates.Sort($ordinalComparer)
    $missingProofList.Sort($ordinalComparer)
    $passedList.Sort($ordinalComparer)

    $missingFromCoverageArr = @($missingFromCoverage.ToArray())
    $extraInCoverageArr = @($extraInCoverage.ToArray())
    $catalogDuplicatesArr = @($catalogDuplicates.ToArray())
    $coverageDuplicatesArr = @($coverageDuplicates.ToArray())
    $missingProofArr = @($missingProofList.ToArray())
    $passedNamesArr = @($passedList.ToArray())

    $coverageResult = [pscustomobject]@{
        expectedTableCount        = $catalogSet.Count
        coverageTableCount        = $coverageSet.Count
        catalogBlankCount         = $catalogBlankCount
        catalogDuplicateNames     = $catalogDuplicatesArr
        coverageBlankCount        = $coverageBlankCount
        coverageDuplicateNames    = $coverageDuplicatesArr
        missingFromCoverageTables = $missingFromCoverageArr
        extraInCoverageTables     = $extraInCoverageArr
        passedRoundTripTestNames  = $passedNamesArr
        missingPassingProofTables = $missingProofArr
        passed                    = (
            [bool]$roundTripChild.Passed -and
            $catalogSet.Count -gt 0 -and
            $catalogBlankCount -eq 0 -and
            $catalogDuplicatesArr.Count -eq 0 -and
            $coverageBlankCount -eq 0 -and
            $coverageDuplicatesArr.Count -eq 0 -and
            $missingFromCoverageArr.Count -eq 0 -and
            $extraInCoverageArr.Count -eq 0 -and
            $missingProofArr.Count -eq 0
        )
    }
    [System.IO.File]::WriteAllText($roundTripCoverageReport, ($coverageResult | ConvertTo-Json -Depth 5), [System.Text.UTF8Encoding]::new($false))
    $roundTripCoverageExit = if ($coverageResult.passed) { 0 } else { 1 }
}
catch {
    [System.IO.File]::WriteAllText($roundTripCoverageReport, '{"passed":false,"reason":"Coverage manifest or TRX results could not be validated."}', [System.Text.UTF8Encoding]::new($false))
    $roundTripCoverageExit = 1
}
Write-Output "Round-trip coverage validation exit: $roundTripCoverageExit"
Write-Output "Round-trip coverage evidence: $roundTripCoverageReport"
Write-Output "Owned-resource cleanup exit: $cleanupExit"
Write-RedactedLog (Join-Path $artifactDirectory 'cleanup.log')
$stopwatch.Stop()
Write-Output "Elapsed seconds: $([Math]::Round($stopwatch.Elapsed.TotalSeconds, 3))"
Write-Output "Evidence directory: $artifactDirectory"

if ($buildExit -ne 0 -or $null -eq $verification -or -not $verification.Passed -or $cleanupExit -ne 0 -or $roundTripCoverageExit -ne 0) {
    exit 1
}

exit 0
