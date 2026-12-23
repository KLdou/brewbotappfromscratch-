param(
    [Alias('ReadEnvFile')]
    [string]$EnvFile,
    [string]$Configuration = 'Release',
    [switch]$Baseline,
    [Alias('GetScenarios')]
    [string[]]$Scenarios = @(),
    [ValidateSet('UserRequested', 'SchemaChanged')]
    [string]$PersistenceReason
)

$ErrorActionPreference = 'Stop'
$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot '../..')).Path
. (Join-Path $repoRoot 'scripts/TestRunEvidence.ps1')
Set-Location -LiteralPath $repoRoot
$runId = [Guid]::NewGuid().ToString('N')
$stopwatch = [Diagnostics.Stopwatch]::StartNew()
$artifactDirectory = Join-Path $repoRoot ".artifacts/application-inventory/$runId"
$ownershipDirectory = Join-Path $repoRoot '.artifacts/owned-test-databases'
New-Item -ItemType Directory -Path $artifactDirectory -Force | Out-Null
$env:BREWBOT_TEST_RUN_ID = $runId
$env:BREWBOT_TEST_OWNERSHIP_DIR = $ownershipDirectory
$env:BREWBOT_TEST_RUNNER_PID = [string]$PID
$env:BREWBOT_TEST_RUNNER_START_UTC_TICKS = [string][Diagnostics.Process]::GetCurrentProcess().StartTime.ToUniversalTime().Ticks
if (-not [string]::IsNullOrWhiteSpace($EnvFile)) {
    $env:BREWBOT_TEST_ENV_FILE = (Resolve-Path -LiteralPath $EnvFile).Path
}

$buildExit = -1
$cleanupExit = 0
$workerProcessorCount = 'not recorded'
$projectResults = @()
$jobs = @()
$projects = @()
$buildLog = Join-Path $artifactDirectory 'build.log'
$supportDll = Join-Path $repoRoot "server/tests/BrewBotApp.TestSupport/bin/$Configuration/net10.0/BrewBotApp.TestSupport.dll"
$getRunnerExit = 0

try {
    & (Join-Path $repoRoot 'scripts/check-code-style.ps1') *> (Join-Path $artifactDirectory 'code-style.log')
    $styleExit = $LASTEXITCODE
    if ($styleExit -ne 0) { throw "Code-style verification failed with exit code $styleExit." }
    & dotnet build server/BrewBotApp.slnx -c $Configuration -m *> $buildLog
    $buildExit = $LASTEXITCODE
    if ($buildExit -eq 0) {
        if (-not $Baseline) {
            $projects += @{ Name = 'application'; Path = 'server/tests/BrewBotApp.Application.Tests/BrewBotApp.Application.Tests.csproj'; Filter = $null }
        }
        $projects += @{ Name = 'infrastructure'; Path = 'server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj'; Filter = $null }

        # Targeted integration policy (2026-10-11): Mutating PostgreSQL tests run only on explicit user request or schema change.
        if (-not [string]::IsNullOrWhiteSpace($PersistenceReason)) {
            $postgresFilter = 'FullyQualifiedName~InventoryRepositoryDatabaseTests'
            if (-not $Baseline) {
                $postgresFilter += '|FullyQualifiedName~InventoryBalanceDatabaseTests'
                $postgresFilter += '|FullyQualifiedName~InventoryPackageReservationDatabaseTests'
                $postgresFilter += '|FullyQualifiedName~CanonicalIngredientSearchDatabaseTests'
            }
            $projects += @{ Name = 'postgres'; Path = 'server/tests/BrewBotApp.Postgres.IntegrationTests/BrewBotApp.Postgres.IntegrationTests.csproj'; Filter = $postgresFilter }
        }

        foreach ($project in $projects) {
            $logPath = Join-Path $artifactDirectory "$($project.Name).log"
            $resultsPath = Join-Path $artifactDirectory "$($project.Name)-results"
            New-Item -ItemType Directory -Path $resultsPath -Force | Out-Null
            $jobs += Start-Job -ArgumentList $repoRoot, $project.Name, $project.Path, $project.Filter, $logPath, $resultsPath, $Configuration -ScriptBlock {
                param($Root, $Name, $Path, $Filter, $Log, $Results, $Config)
                Set-Location -LiteralPath $Root
                $testArgs = @('test', $Path, '-c', $Config, '--framework', 'net10.0', '--no-build', '--no-restore', '--logger', "trx;LogFileName=$Name.trx", '--results-directory', $Results)
                if (-not [string]::IsNullOrWhiteSpace($Filter)) { $testArgs += @('--filter', $Filter) }
                $testArgs += @('--', 'RunConfiguration.MaxCpuCount=0', 'xUnit.MaxParallelThreads=0')
                & dotnet @testArgs *> $Log
                [pscustomobject]@{ Name = $Name; ExitCode = $LASTEXITCODE; Log = $Log; Results = $Results }
            }
        }

        $jobs | Wait-Job -Timeout 900 | Out-Null
        $running = @($jobs | Where-Object State -eq 'Running')
        foreach ($job in $running) { Stop-Job -Job $job }
        foreach ($job in $jobs) {
            foreach ($result in @(Receive-Job -Job $job -ErrorAction Continue)) {
                if ($result -is [pscustomobject] -and $result.PSObject.Properties.Name -contains 'ExitCode') {
                    $projectResults += $result
                }
            }
        }

        # Targeted integration policy: Invoke persistent GET runner for explicit affected scenarios
        if ($Scenarios.Count -gt 0) {
            $getScript = Join-Path $repoRoot 'artifacts/reusable/verify-get-queries.ps1'
            $getLog = Join-Path $artifactDirectory 'get-queries.log'
            $scenariosCsv = ($Scenarios -join ',')
            $childArgs = @('-NoProfile', '-File', $getScript, '-Scenarios', $scenariosCsv, '-Configuration', $Configuration, '-NoBuild')
            if (-not [string]::IsNullOrWhiteSpace($EnvFile)) {
                $childArgs += @('-ReadEnvFile', $EnvFile)
            }
            & powershell @childArgs *> $getLog
            $getRunnerExit = $LASTEXITCODE
            if ($getRunnerExit -ne 0) {
                Write-Output "Persistent GET scenario verification failed (exit code $getRunnerExit)."
            }
        }
    }
}
finally {
    foreach ($job in $jobs) {
        if ($job.State -in @('Running', 'NotStarted')) { Stop-Job -Job $job -ErrorAction SilentlyContinue }
        Remove-Job -Job $job -Force -ErrorAction SilentlyContinue
    }

    if (-not [string]::IsNullOrWhiteSpace($PersistenceReason)) {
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
}

function Write-RedactedLog([string]$Path) {
    if (-not (Test-Path -LiteralPath $Path)) { return }
    Get-Content -LiteralPath $Path | ForEach-Object {
        $line = $_ -replace '(?i)(password\s*=\s*)[^;\s]+', '$1[REDACTED]'
        $line = $line -replace '(?i)(username\s*=\s*)[^;\s]+', '$1[REDACTED]'
        $line = $line -replace '(?i)(BREWBOT_TEST_(ADMIN|RUNTIME)_CONNECTION\s*[:=]\s*)[^\r\n]+', '$1[REDACTED]'
        Write-Output $line
    }
}

$expectedChildren = @(foreach ($project in $projects) {
    [pscustomobject]@{
        Name             = $project.Name
        ResultsDirectory = (Join-Path $artifactDirectory "$($project.Name)-results")
        TrxFileName      = "$($project.Name).trx"
    }
})
$verification = if ($buildExit -eq 0) {
    Test-ExpectedChildTestRuns -ExpectedChildren $expectedChildren -ActualResults $projectResults
}
else {
    $null
}
if ($null -ne $verification) {
    $workerProcessorCount = $verification.WorkerProcessorCount
}

$stopwatch.Stop()
Write-Output "Build exit: $buildExit"
Write-Output "Logical processors: $([Environment]::ProcessorCount)"
Write-Output "Test worker Environment.ProcessorCount: $workerProcessorCount"
Write-Output "Concurrency: bare solution build -m; independent test projects in parallel; VSTest MaxCpuCount=0; xUnit MaxParallelThreads=0"
Write-RedactedLog $buildLog
if ($null -ne $verification) {
    foreach ($globalError in $verification.GlobalErrors) {
        Write-Output "Child verification error: $globalError"
    }
    foreach ($child in $verification.Children) {
        $exitDisplay = if ($null -eq $child.ExitCode) { 'missing' } else { [string]$child.ExitCode }
        Write-Output "$($child.Name) test exit: $exitDisplay; total: $($child.Total); executed: $($child.Executed); passed: $($child.PassedCount); failed: $($child.Failed); skipped: $($child.Skipped); outcome: $($child.Outcome)"
        foreach ($reason in $child.FailureReasons) {
            Write-Output "  $($child.Name) failure: $reason"
        }
        if (-not [string]::IsNullOrWhiteSpace([string]$child.Log)) {
            Write-RedactedLog $child.Log
        }
    }
}

if ([string]::IsNullOrWhiteSpace($PersistenceReason)) {
    Write-Output "Legacy mutating PostgreSQL tests skipped (no PersistenceReason specified). Under targeted integration policy (2026-10-11), mutating suites run only on explicit user request or schema change."
}
else {
    Write-Output "Persistence reason: $PersistenceReason"
    Write-Output "Owned-resource cleanup exit: $cleanupExit"
    Write-RedactedLog (Join-Path $artifactDirectory 'cleanup.log')
}

if ($Scenarios.Count -gt 0) {
    Write-Output "Persistent GET scenarios ($($Scenarios -join ', ')) exit: $getRunnerExit"
    Write-RedactedLog (Join-Path $artifactDirectory 'get-queries.log')
}
else {
    Write-Output "No persistent GET scenarios selected (-Scenarios). Zero database queries executed."
}

Write-Output "Elapsed seconds: $([Math]::Round($stopwatch.Elapsed.TotalSeconds, 3))"
Write-Output "Evidence directory: $artifactDirectory"

if ($buildExit -ne 0 -or $null -eq $verification -or -not $verification.Passed -or $cleanupExit -ne 0 -or $getRunnerExit -ne 0) { exit 1 }
exit 0
