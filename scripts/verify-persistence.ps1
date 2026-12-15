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
$expectedTestProjectCount = 0
$cleanupExit = 0
$workerProcessorCount = 'not recorded'
$roundTripCoverageExit = 0
$roundTripCoverageReport = 'not run'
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
        $expectedTestProjectCount = $projects.Count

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

        $jobs | Wait-Job -Timeout 900 | Out-Null
        $running = @($jobs | Where-Object State -eq 'Running')
        foreach ($job in $running) { Stop-Job -Job $job }
        foreach ($job in $jobs) {
            $received = @(Receive-Job -Job $job -ErrorAction Continue)
            foreach ($result in $received) { if ($result -is [pscustomobject] -and $result.PSObject.Properties.Name -contains 'ExitCode') { $projectResults += $result } }
            Remove-Job -Job $job
        }
        $trx = Get-ChildItem -LiteralPath $artifactDirectory -Filter '*.trx' -Recurse -ErrorAction SilentlyContinue | Select-Object -First 1
        if ($null -ne $trx) {
            $match = [regex]::Match((Get-Content -LiteralPath $trx.FullName -Raw), 'DOTNET_WORKER_PROCESSOR_COUNT=(\d+)')
            if ($match.Success) { $workerProcessorCount = $match.Groups[1].Value }
        }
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

function Write-RedactedLog([string]$Path) {
    if (-not (Test-Path -LiteralPath $Path)) { return }
    Get-Content -LiteralPath $Path | ForEach-Object {
        $line = $_ -replace '(?i)(password\s*=\s*)[^;\s]+', '$1[REDACTED]'
        $line = $line -replace '(?i)(BREWBOT_TEST_ADMIN_CONNECTION\s*=\s*)[^\r\n]+', '$1[REDACTED]'
        Write-Output $line
    }
}

Write-Output "Persistence verification reason: $Reason"
Write-Output "Build exit: $buildExit"
Write-Output "Logical processors: $logicalProcessorCount"
Write-Output "Test worker Environment.ProcessorCount: $workerProcessorCount"
Write-Output "Concurrency: bare build -m; independent test projects in parallel; RunConfiguration.MaxCpuCount=0; unit/roundtrip xUnit.MaxParallelThreads=0; postgres xUnit.MaxParallelThreads=$PostgresMaxParallelThreads"
Write-RedactedLog $buildLog
foreach ($result in $projectResults) {
    Write-Output "$($result.Name) test exit: $($result.ExitCode)"
    Write-RedactedLog $result.Log
}
        $roundTripResultDirectory = Join-Path $artifactDirectory 'roundtrip-results'
        $coveragePath = Join-Path $repoRoot 'server/tests/BrewBotApp.RoundTrip.IntegrationTests/persistence-coverage.json'
        $roundTripCoverageReport = Join-Path $artifactDirectory 'roundtrip-coverage.json'
        try {
            $coverage = Get-Content -LiteralPath $coveragePath -Raw | ConvertFrom-Json
            $passedNames = @()
            foreach ($trxPath in (Get-ChildItem -LiteralPath $roundTripResultDirectory -Filter '*.trx' -Recurse -ErrorAction Stop)) {
                [xml]$trxDocument = Get-Content -LiteralPath $trxPath.FullName -Raw
                $passedNames += @($trxDocument.TestRun.Results.UnitTestResult | Where-Object outcome -eq 'Passed' | ForEach-Object { [string]$_.testName })
            }
            $missingProof = @($coverage.tables | Where-Object {
                $expectedSuffix = "." + [string]$_.test
                -not (@($passedNames | Where-Object { $_.EndsWith($expectedSuffix, [StringComparison]::Ordinal) }).Count -gt 0)
            } | ForEach-Object { [string]$_.name })
            $coverageResult = [pscustomobject]@{
                expectedTableCount = @($coverage.tables).Count
                passedRoundTripTestNames = @($passedNames | Sort-Object -Unique)
                missingPassingProofTables = $missingProof
                passed = (@($coverage.tables).Count -eq 74 -and $missingProof.Count -eq 0)
            }
            $coverageResult | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath $roundTripCoverageReport
            $roundTripCoverageExit = if ($coverageResult.passed) { 0 } else { 1 }
        }
        catch {
            '{"passed":false,"reason":"Coverage manifest or TRX results could not be validated."}' | Set-Content -LiteralPath $roundTripCoverageReport
            $roundTripCoverageExit = 1
        }
        Write-Output "Round-trip coverage validation exit: $roundTripCoverageExit"
        Write-Output "Round-trip coverage evidence: $roundTripCoverageReport"
Write-Output "Owned-resource cleanup exit: $cleanupExit"
Write-RedactedLog (Join-Path $artifactDirectory 'cleanup.log')
$stopwatch.Stop()
Write-Output "Elapsed seconds: $([Math]::Round($stopwatch.Elapsed.TotalSeconds, 3))"
Write-Output "Evidence directory: $artifactDirectory"

$failedTests = @($projectResults | Where-Object { $_.ExitCode -ne 0 }).Count -gt 0
$incompleteTestRun = $projectResults.Count -ne $expectedTestProjectCount
if ($buildExit -ne 0 -or $failedTests -or $incompleteTestRun -or $cleanupExit -ne 0 -or $roundTripCoverageExit -ne 0) {
    exit 1
}

exit 0
