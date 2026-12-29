param(
    [AllowNull()]
    [AllowEmptyString()]
    [Alias('GetScenarios')]
    [string[]]$Scenarios = @(),
    [Alias('EnvFile')]
    [string]$ReadEnvFile,
    [string]$Configuration = 'Release',
    [switch]$NoBuild,
    [string]$CatalogPath
)

$ErrorActionPreference = 'Stop'
$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot '../..')).Path
. (Join-Path $repoRoot 'scripts/TestRunEvidence.ps1')
. (Join-Path $repoRoot 'scripts/VerificationLogRedaction.ps1')
Set-Location -LiteralPath $repoRoot

$resolvedCatalogPath = if ([string]::IsNullOrWhiteSpace($CatalogPath)) {
    Join-Path $repoRoot 'artifacts/reusable/get-test-scenarios.json'
}
else {
    $CatalogPath
}
if (-not (Test-Path -LiteralPath $resolvedCatalogPath)) {
    Write-Error "Scenario catalog not found at $resolvedCatalogPath."
    exit 1
}

$catalog = Get-Content -LiteralPath $resolvedCatalogPath -Raw | ConvertFrom-Json
$knownScenarios = @($catalog.scenarios.PSObject.Properties.Name)
if ($catalog.version -ne 1 -or $knownScenarios.Count -eq 0) {
    Write-Error 'Scenario catalog version is missing or unsupported, or it defines no scenarios.'
    exit 1
}
foreach ($catalogId in $knownScenarios) {
    $definition = $catalog.scenarios.$catalogId
    if ($catalogId -notmatch '^[a-z](?:[a-z0-9]|_[a-z0-9])*(\.[a-z](?:[a-z0-9]|_[a-z0-9])*)+$' -or
        -not [string]::Equals([string]$definition.traitValue, $catalogId, [StringComparison]::OrdinalIgnoreCase) -or
        $null -eq $definition.methods -or @($definition.methods).Count -eq 0 -or
        (@($definition.methods) | Where-Object { $_ -notmatch '^BrewBotApp\.Get\.IntegrationTests\.[A-Za-z0-9_.]+$' }).Count -gt 0 -or
        @($definition.methods).Count -ne @($definition.methods | Select-Object -Unique).Count) {
        Write-Error "Scenario catalog entry '$catalogId' is malformed."
        exit 1
    }
}

# 1. Empty selection: documented no-integration selection without opening PG or test host
if ($null -eq $Scenarios -or $Scenarios.Count -eq 0) {
    Write-Output "No GET scenarios selected. Under the targeted integration policy (2026-10-11), no database read path is tested. Zero database connections opened."
    exit 0
}

# 2. Normalize and validate scenarios before any configuration, build, or test execution
$normalizedScenarios = @()
foreach ($item in $Scenarios) {
    if ($null -eq $item -or [string]::IsNullOrWhiteSpace($item)) {
        Write-Error "Scenario ID cannot be empty or whitespace."
        exit 1
    }

    if ($item.Contains(',')) {
        $parts = $item.Split(',')
        foreach ($p in $parts) {
            if ([string]::IsNullOrWhiteSpace($p)) {
                Write-Error "Scenario ID cannot be empty or whitespace."
                exit 1
            }
            $normalizedScenarios += $p.Trim().ToLowerInvariant()
        }
    }
    else {
        $normalizedScenarios += $item.Trim().ToLowerInvariant()
    }
}
$Scenarios = $normalizedScenarios

$seen = [System.Collections.Generic.HashSet[string]]::new([System.StringComparer]::OrdinalIgnoreCase)
foreach ($scenario in $Scenarios) {
    if ([string]::IsNullOrWhiteSpace($scenario)) {
        Write-Error "Scenario ID cannot be empty or whitespace."
        exit 1
    }

    $trimmed = $scenario.Trim()
    if ($trimmed -match '[*?|;,<>"`''\s]') {
        Write-Error "Invalid scenario identifier '$trimmed': wildcard, separator, or special characters are not permitted."
        exit 1
    }

    if ($knownScenarios -notcontains $trimmed) {
        Write-Error "Unknown scenario '$trimmed'. Valid scenarios are: $($knownScenarios -join ', ')."
        exit 1
    }

    $scenarioObj = $catalog.scenarios.$trimmed
    if ($null -eq $scenarioObj.methods -or @($scenarioObj.methods).Count -eq 0) {
        Write-Error "Scenario catalog for '$trimmed' defines no test methods."
        exit 1
    }

    if (-not $seen.Add($trimmed)) {
        Write-Error "Duplicate scenario identifier specified: '$trimmed'."
        exit 1
    }
}
Write-Output "Normalized GET scenarios: $($Scenarios -join ', ')"

$origReadEnv = $env:BREWBOT_TEST_READ_ENV_FILE
$origGetEnv = $env:BREWBOT_TEST_GET_ENV_FILE

$runId = [Guid]::NewGuid().ToString('N')
$artifactDirectory = Join-Path $repoRoot ".artifacts/get-verification/$runId"
$resultsDirectory = Join-Path $artifactDirectory 'results'
$buildLog = Join-Path $artifactDirectory 'build.log'
$testLog = Join-Path $artifactDirectory 'tests.log'
$discoveryLog = Join-Path $artifactDirectory 'discovery.log'
$summaryPath = Join-Path $artifactDirectory 'summary.json'
New-Item -ItemType Directory -Path $resultsDirectory -Force | Out-Null

$totalStopwatch = [Diagnostics.Stopwatch]::StartNew()
$buildExit = 0
$buildElapsed = 0.0
$discoveryExit = 0
$discoveryElapsed = 0.0

try {
    # 3. Build step (unless NoBuild requested)
    if (-not $NoBuild) {
        $buildStopwatch = [Diagnostics.Stopwatch]::StartNew()
        $testProj = Join-Path $repoRoot 'server/tests/BrewBotApp.Get.IntegrationTests/BrewBotApp.Get.IntegrationTests.csproj'
        & dotnet build $testProj -c $Configuration -m *> $buildLog
        $buildExit = $LASTEXITCODE
        $buildStopwatch.Stop()
        $buildElapsed = [Math]::Round($buildStopwatch.Elapsed.TotalSeconds, 3)

        if ($buildExit -ne 0) {
            Write-Output "Build failed with exit code $buildExit."
            Write-RedactedLog $buildLog
            exit 1
        }
    }

    $discoveryStopwatch = [Diagnostics.Stopwatch]::StartNew()
    $testProj = Join-Path $repoRoot 'server/tests/BrewBotApp.Get.IntegrationTests/BrewBotApp.Get.IntegrationTests.csproj'
    & dotnet test $testProj -c $Configuration --framework net10.0 --no-build --no-restore --list-tests *> $discoveryLog
    $discoveryExit = $LASTEXITCODE
    $discoveryStopwatch.Stop()
    $discoveryElapsed = [Math]::Round($discoveryStopwatch.Elapsed.TotalSeconds, 3)
    if ($discoveryExit -ne 0) {
        Write-Error "GET test discovery failed with exit code $discoveryExit."
        Write-RedactedLog $discoveryLog
        exit 1
    }
    $discoveredNames = @(Get-Content -LiteralPath $discoveryLog | ForEach-Object { $_.Trim() } | Where-Object { $_ -like 'BrewBotApp.Get.IntegrationTests.*' -and $_ -notlike 'Test run for *' })
    if ($discoveredNames.Count -eq 0) {
        Write-Error 'GET test discovery returned no test methods.'
        exit 1
    }
    $catalogMethodSet = [System.Collections.Generic.HashSet[string]]::new([System.StringComparer]::Ordinal)
    foreach ($catalogId in $knownScenarios) {
        foreach ($method in @($catalog.scenarios.$catalogId.methods)) {
            [void]$catalogMethodSet.Add([string]$method)
            if ($discoveredNames -notcontains [string]$method) {
                Write-Error "Scenario catalog method '$method' is missing from actual test discovery."
                exit 1
            }
        }
    }
    foreach ($discovered in $discoveredNames) {
        if (-not $catalogMethodSet.Contains([string]$discovered)) {
            Write-Error "Discovered test method '$discovered' is missing from scenario catalog."
            exit 1
        }
    }

    # 4. Compose OR filter from catalog trait values and verify selected trait discovery in one pass
    $filterParts = foreach ($s in $Scenarios) {
        $trait = $catalog.scenarios.$s.traitValue
        "GetScenario=$trait"
    }
    $filter = $filterParts -join '|'

    $filteredDiscoveryLog = Join-Path $artifactDirectory 'discovery-filtered.log'
    & dotnet test $testProj -c $Configuration --framework net10.0 --no-build --no-restore --list-tests --filter $filter *> $filteredDiscoveryLog
    if ($LASTEXITCODE -ne 0) {
        Write-Error "Filtered GET test discovery failed with exit code $LASTEXITCODE for filter '$filter'."
        Write-RedactedLog $filteredDiscoveryLog
        exit 1
    }
    $filteredDiscovered = @(Get-Content -LiteralPath $filteredDiscoveryLog | ForEach-Object { $_.Trim() } | Where-Object { $_ -like 'BrewBotApp.Get.IntegrationTests.*' -and $_ -notlike 'Test run for *' } | Sort-Object -Unique)
    $expectedSelected = @(foreach ($s in $Scenarios) { @($catalog.scenarios.$s.methods) }) | Sort-Object -Unique
    $missingFromFilter = @($expectedSelected | Where-Object { $filteredDiscovered -notcontains $_ })
    $extraInFilter = @($filteredDiscovered | Where-Object { $expectedSelected -notcontains $_ })
    if ($missingFromFilter.Count -gt 0 -or $extraInFilter.Count -gt 0) {
        Write-Error "Selected GET trait filter '$filter' mismatch. Missing: [$($missingFromFilter -join ', ')]; Extra: [$($extraInFilter -join ', ')]."
        exit 1
    }

    if (-not [string]::IsNullOrWhiteSpace($ReadEnvFile)) {
        if (-not (Test-Path -LiteralPath $ReadEnvFile)) {
            Write-Error "Read test configuration file '$ReadEnvFile' was not found."
            exit 1
        }
        $resolvedEnvPath = (Resolve-Path -LiteralPath $ReadEnvFile).Path
        $env:BREWBOT_TEST_READ_ENV_FILE = $resolvedEnvPath
        $env:BREWBOT_TEST_GET_ENV_FILE = $resolvedEnvPath
    }

    # 5. Execute GET tests
    $testStopwatch = [Diagnostics.Stopwatch]::StartNew()
    $testProj = Join-Path $repoRoot 'server/tests/BrewBotApp.Get.IntegrationTests/BrewBotApp.Get.IntegrationTests.csproj'
    $testArgs = @(
        'test',
        $testProj,
        '-c', $Configuration,
        '--framework', 'net10.0',
        '--no-build',
        '--no-restore',
        '--filter', $filter,
        '--logger', 'trx;LogFileName=get-tests.trx',
        '--results-directory', $resultsDirectory,
        '--',
        'RunConfiguration.MaxCpuCount=0',
        'xUnit.MaxParallelThreads=0'
    )

    & dotnet @testArgs *> $testLog
    $testExit = $LASTEXITCODE
    $testStopwatch.Stop()
    $testElapsed = [Math]::Round($testStopwatch.Elapsed.TotalSeconds, 3)

    # 6. Inspect exact expected TRX identities and actual coverage per scenario
    $verification = Test-ExpectedChildTestRuns `
        -ExpectedChildren @([pscustomobject]@{ Name = 'get'; ResultsDirectory = $resultsDirectory; TrxFileName = 'get-tests.trx' }) `
        -ActualResults @([pscustomobject]@{ Name = 'get'; ExitCode = $testExit; Log = $testLog })
    $getChild = $verification.Children[0]
    $passedNames = @($getChild.PassedTestNames)
    $totalExecuted = $getChild.Executed
    $workerProcessorCount = $verification.WorkerProcessorCount

    $missingCoverage = @()
    foreach ($s in $Scenarios) {
        $expectedMethods = @($catalog.scenarios.$s.methods)
        $missingForScenario = @($expectedMethods | Where-Object { $passedNames -notcontains $_ })
        if ($missingForScenario.Count -gt 0) {
            $missingCoverage += [pscustomobject]@{
                Scenario = $s
                MissingMethods = $missingForScenario
            }
        }
    }

    $totalStopwatch.Stop()
    $totalElapsed = [Math]::Round($totalStopwatch.Elapsed.TotalSeconds, 3)

    $summary = [pscustomobject]@{
        RunId = $runId
        Scenarios = $Scenarios
        Filter = $filter
        BuildExit = $buildExit
        BuildSeconds = $buildElapsed
        DiscoveryExit = $discoveryExit
        DiscoverySeconds = $discoveryElapsed
        TestExit = $testExit
        TestSeconds = $testElapsed
        TotalSeconds = $totalElapsed
        Total = $getChild.Total
        TotalExecuted = $totalExecuted
        PassedCount = $getChild.PassedCount
        FailedCount = $getChild.Failed
        SkippedCount = $getChild.Skipped
        Outcome = $getChild.Outcome
        EvidenceFailures = @($getChild.FailureReasons)
        WorkerProcessorCount = $workerProcessorCount
        MissingCoverage = $missingCoverage
        Success = ($verification.Passed -and $missingCoverage.Count -eq 0)
    }

    $summary | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath $summaryPath

    Write-Output "GET Verification Summary:"
    Write-Output "  Selected scenarios: $($Scenarios -join ', ')"
    Write-Output "  Test filter: $filter"
    Write-Output "  Build seconds: $buildElapsed"
    Write-Output "  Discovery seconds: $discoveryElapsed (exit $discoveryExit)"
    Write-Output "  Test seconds: $testElapsed"
    Write-Output "  Total seconds: $totalElapsed"
    Write-Output "  Worker processor count: $workerProcessorCount"
    Write-Output "  Logical processors: $([Environment]::ProcessorCount)"
    Write-Output "  Tests total: $($getChild.Total); Executed: $totalExecuted; Passed: $($getChild.PassedCount); Failed: $($getChild.Failed); Skipped: $($getChild.Skipped); Outcome: $($getChild.Outcome)"
    Write-Output "  Evidence: $artifactDirectory"

    if (-not $verification.Passed) {
        foreach ($reason in $getChild.FailureReasons) {
            Write-Output "  Failure: $reason"
        }
        Write-Output "Test execution or TRX evidence verification failed (exit code $testExit)."
        Write-RedactedLog $testLog
        exit 1
    }

    if ($missingCoverage.Count -gt 0) {
        Write-Output "Missing coverage detected for selected scenarios:"
        foreach ($m in $missingCoverage) {
            Write-Output "  Scenario '$($m.Scenario)' missing methods: $($m.MissingMethods -join ', ')"
        }
        exit 1
    }

    Write-Output "All requested GET scenarios verified successfully."
    exit 0
}
finally {
    $env:BREWBOT_TEST_READ_ENV_FILE = $origReadEnv
    $env:BREWBOT_TEST_GET_ENV_FILE = $origGetEnv
}
