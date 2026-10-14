param(
    [AllowNull()]
    [AllowEmptyString()]
    [Alias('GetScenarios')]
    [string[]]$Scenarios = @(),
    [Alias('EnvFile')]
    [string]$ReadEnvFile,
    [string]$Configuration = 'Release',
    [switch]$NoBuild
)

$ErrorActionPreference = 'Stop'
$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot '../..')).Path
Set-Location -LiteralPath $repoRoot

$catalogPath = Join-Path $repoRoot 'artifacts/reusable/get-test-scenarios.json'
if (-not (Test-Path -LiteralPath $catalogPath)) {
    Write-Error "Scenario catalog not found at $catalogPath."
    exit 1
}

$catalog = Get-Content -LiteralPath $catalogPath -Raw | ConvertFrom-Json
$knownScenarios = @($catalog.scenarios.PSObject.Properties.Name)
if ($catalog.version -ne 1 -or $knownScenarios.Count -eq 0) {
    Write-Error 'Scenario catalog version is missing or unsupported, or it defines no scenarios.'
    exit 1
}
foreach ($catalogId in $knownScenarios) {
    $definition = $catalog.scenarios.$catalogId
    if ($catalogId -notmatch '^[a-z][a-z0-9]*(\.[a-z][a-z0-9]*)+$' -or
        -not [string]::Equals([string]$definition.traitValue, $catalogId, [StringComparison]::OrdinalIgnoreCase) -or
        $null -eq $definition.methods -or @($definition.methods).Count -eq 0 -or
        (@($definition.methods) | Where-Object { $_ -notmatch '^BrewBotApp\.Get\.IntegrationTests\.[A-Za-z0-9_.]+$' }).Count -gt 0 -or
        @($definition.methods).Count -ne @($definition.methods | Select-Object -Unique).Count) {
        Write-Error "Scenario catalog entry '$catalogId' is malformed."
        exit 1
    }
}

function Write-RedactedLog([string]$Path) {
    if (-not (Test-Path -LiteralPath $Path)) { return }
    $continuationQuote = [char]0
    $awaitingConnectionValue = $false

    function Find-UnclosedQuote([string]$Text) {
        $quote = [char]0
        $index = 0
        while ($index -lt $Text.Length) {
            $character = $Text[$index]
            if ($quote -eq [char]0) {
                if ($character -eq '"' -or $character -eq "'") {
                    $quote = $character
                }
            }
            elseif ($character -eq $quote) {
                if ($index + 1 -lt $Text.Length -and $Text[$index + 1] -eq $quote) {
                    $index++
                }
                else {
                    $quote = [char]0
                }
            }
            $index++
        }
        return $quote
    }

    Get-Content -LiteralPath $Path | ForEach-Object {
        $line = [string]$_
        if ($continuationQuote -ne [char]0) {
            $cursor = 0
            $closed = $false
            while ($cursor -lt $line.Length) {
                if ($line[$cursor] -eq $continuationQuote) {
                    if ($cursor + 1 -lt $line.Length -and $line[$cursor + 1] -eq $continuationQuote) {
                        $cursor += 2
                        continue
                    }
                    $cursor++
                    $closed = $true
                    break
                }
                $cursor++
            }

            if (-not $closed) {
                Write-Output '[REDACTED]'
                return
            }
            $continuationQuote = [char]0
            $remaining = $line.Substring($cursor)
            if ($remaining -notmatch '^\s*(?:;|$)') {
                Write-Output '[REDACTED]'
                return
            }
            $line = '[REDACTED]' + $remaining
        }

        $connectionSetting = [regex]::Match(
            $line,
            '(?i)(BREWBOT_TEST_(?:ADMIN|RUNTIME|READ)_CONNECTION\s*[:=]\s*)'
        )
        if ($awaitingConnectionValue) {
            $awaitingConnectionValue = $false
            $continuationQuote = Find-UnclosedQuote $line
            Write-Output '[REDACTED]'
            return
        }
        if ($connectionSetting.Success) {
            $valueStart = $connectionSetting.Index + $connectionSetting.Length
            $connectionValue = $line.Substring($valueStart)
            $continuationQuote = Find-UnclosedQuote $line
            $awaitingConnectionValue = $connectionValue.Length -eq 0
            Write-Output ($connectionSetting.Value + '[REDACTED]')
            return
        }

        $remaining = $line
        $redactedLine = [System.Text.StringBuilder]::new()
        while ($remaining.Length -gt 0) {
            $credential = [regex]::Match($remaining, '(?i)(password|username)(\s*=\s*)')
            if (-not $credential.Success) {
                [void]$redactedLine.Append($remaining)
                break
            }

            [void]$redactedLine.Append($remaining.Substring(0, $credential.Index + $credential.Length))
            [void]$redactedLine.Append('[REDACTED]')
            $valueStart = $credential.Index + $credential.Length
            $quote = [char]0
            if ($valueStart -lt $remaining.Length -and ($remaining[$valueStart] -eq '"' -or $remaining[$valueStart] -eq "'")) {
                $quote = $remaining[$valueStart]
            }

            if ($quote -ne [char]0) {
                $cursor = $valueStart + 1
                $closed = $false
                while ($cursor -lt $remaining.Length) {
                    if ($remaining[$cursor] -eq $quote) {
                        if ($cursor + 1 -lt $remaining.Length -and $remaining[$cursor + 1] -eq $quote) {
                            $cursor += 2
                            continue
                        }
                        $cursor++
                        $closed = $true
                        break
                    }
                    $cursor++
                }

                if (-not $closed) {
                    $continuationQuote = $quote
                    break
                }
                $suffix = $remaining.Substring($cursor)
                if ($suffix -notmatch '^\s*(?:;|$)') {
                    break
                }
                $remaining = $suffix
                continue
            }

            $separator = $remaining.IndexOf(';', $valueStart)
            $quoteIndex = $remaining.IndexOfAny([char[]]@('"', "'"), $valueStart)
            if ($quoteIndex -ge 0 -and ($separator -lt 0 -or $quoteIndex -lt $separator)) {
                break
            }
            if ($separator -lt 0) {
                break
            }

            [void]$redactedLine.Append($remaining.Substring($separator, 1))
            $remaining = $remaining.Substring($separator + 1)
        }

        Write-Output $redactedLine.ToString()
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
    $discoveredNames = @(Get-Content -LiteralPath $discoveryLog | ForEach-Object { $_.Trim() } | Where-Object { $_ -like 'BrewBotApp.Get.IntegrationTests.*' })
    if ($discoveredNames.Count -eq 0) {
        Write-Error 'GET test discovery returned no test methods.'
        exit 1
    }
    foreach ($catalogId in $knownScenarios) {
        foreach ($method in @($catalog.scenarios.$catalogId.methods)) {
            if ($discoveredNames -notcontains [string]$method) {
                Write-Error "Scenario catalog method '$method' is missing from actual test discovery."
                exit 1
            }
        }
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

    # 4. Compose OR filter from catalog trait values
    $filterParts = foreach ($s in $Scenarios) {
        $trait = $catalog.scenarios.$s.traitValue
        "GetScenario=$trait"
    }
    $filter = $filterParts -join '|'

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

    # 6. Inspect TRX identities and actual coverage per scenario
    $trxFiles = @(Get-ChildItem -LiteralPath $resultsDirectory -Filter '*.trx' -ErrorAction SilentlyContinue)
    $passedNames = @()
    $totalExecuted = 0
    $workerProcessorCount = 'not recorded'

    if ($trxFiles.Count -gt 0) {
        try {
            [xml]$trx = Get-Content -LiteralPath $trxFiles[0].FullName -Raw
            $workerMatch = [regex]::Match($trx.OuterXml, 'DOTNET_WORKER_PROCESSOR_COUNT=(\d+)')
            if ($workerMatch.Success) {
                $workerProcessorCount = $workerMatch.Groups[1].Value
            }
            $counter = $trx.TestRun.ResultSummary.Counters
            if ($null -ne $counter) {
                $totalExecuted = [int]$counter.total
            }
            $results = @($trx.TestRun.Results.UnitTestResult)
            $passedNames = @($results | Where-Object outcome -eq 'Passed' | ForEach-Object { [string]$_.testName })
        }
        catch {
            Write-Error "Failed to parse test results TRX: $_"
        }
    }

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
        TotalExecuted = $totalExecuted
        PassedCount = $passedNames.Count
        WorkerProcessorCount = $workerProcessorCount
        MissingCoverage = $missingCoverage
        Success = ($testExit -eq 0 -and $missingCoverage.Count -eq 0 -and $totalExecuted -gt 0)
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
    Write-Output "  Tests executed: $totalExecuted; Passed: $($passedNames.Count)"
    Write-Output "  Evidence: $artifactDirectory"

    if ($testExit -ne 0) {
        Write-Output "Test execution failed (exit code $testExit)."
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

    if ($totalExecuted -eq 0) {
        Write-Output "No tests were executed for filter: $filter."
        exit 1
    }

    Write-Output "All requested GET scenarios verified successfully."
    exit 0
}
finally {
    $env:BREWBOT_TEST_READ_ENV_FILE = $origReadEnv
    $env:BREWBOT_TEST_GET_ENV_FILE = $origGetEnv
}
