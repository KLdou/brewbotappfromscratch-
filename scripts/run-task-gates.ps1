<#
.SYNOPSIS
Runs BrewBotApp build, focused, and concurrent full test gates with retained evidence.

.DESCRIPTION
PowerShell 5.1+ gate runner. Use a new directory under .artifacts/ (relative to repo root).
-SkipFull requires a nonblank -FocusedFilter. -FocusedProject defaults to infra.
Style runs at pre-commit. Legacy -Format and -SkipStyle are ignored. -SkipBuild reuses existing binaries.
Checks both unstaged (diff-check) and staged (diff-check-staged) whitespace, polls .agent-exchange/STOP
before and during child processes, enforces a finite -StepTimeoutSeconds with bounded owned-process-tree
teardown, captures per-step .log, .exit, .elapsed files, deterministic named TRX files,
git-status.txt, env.txt, and summary.json under -OutDir, and validates all
executed test runs fail-closed via scripts/TestRunEvidence.ps1.

.EXAMPLE
.\scripts\run-task-gates.ps1 -OutDir .artifacts\my-task-800\baseline -Phase baseline -SkipFull -FocusedFilter "FullyQualifiedName~BrewSessionUsage"

.EXAMPLE
.\scripts\run-task-gates.ps1 -OutDir .artifacts\my-task-800\final -Phase final -FocusedFilter "FullyQualifiedName~BrewSessionUsage"
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [ValidateNotNullOrEmpty()]
    [string]$OutDir,

    [ValidateNotNullOrEmpty()]
    [string]$Phase = 'final',

    [string]$FocusedFilter = '',

    [ValidateSet('infra', 'app', 'both')]
    [string]$FocusedProject = 'infra',

    [switch]$Format,

    [switch]$SkipStyle,

    [switch]$SkipBuild,

    [switch]$SkipFull,

    [ValidateSet('Debug', 'Release')]
    [string]$Configuration = 'Release',

    [ValidatePattern('^[0-9]+$')]
    [string]$MaxCpuCount = '0',

    [ValidatePattern('^[0-9]+$')]
    [string]$MaxParallelThreads = '0',

    [ValidateRange(1, 86400)]
    [int]$StepTimeoutSeconds = 900,

    [ValidateRange(50, 5000)]
    [int]$PollIntervalMs = 200
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$repoRoot = Split-Path -Parent $PSScriptRoot
$evidenceScript = Join-Path $PSScriptRoot 'TestRunEvidence.ps1'
if (-not (Test-Path -LiteralPath $evidenceScript -PathType Leaf)) {
    throw "Required helper script not found: $evidenceScript"
}
. $evidenceScript

$processScript = Join-Path $PSScriptRoot 'TaskGateProcess.ps1'
if (-not (Test-Path -LiteralPath $processScript -PathType Leaf)) {
    throw "Required helper script not found: $processScript"
}
. $processScript

$resolvedOutDir = if ([System.IO.Path]::IsPathRooted($OutDir)) {
    [System.IO.Path]::GetFullPath($OutDir)
}
else {
    [System.IO.Path]::GetFullPath((Join-Path $repoRoot $OutDir))
}

$artifactRoot = [System.IO.Path]::GetFullPath((Join-Path $repoRoot '.artifacts')) + [IO.Path]::DirectorySeparatorChar
if (-not $resolvedOutDir.StartsWith($artifactRoot, [StringComparison]::OrdinalIgnoreCase)) {
    throw 'OutDir must be a new directory under .artifacts/.'
}
$hasFocused = -not [string]::IsNullOrWhiteSpace($FocusedFilter)
if ($SkipFull -and -not $hasFocused) {
    throw 'Specify -FocusedFilter when using -SkipFull to avoid an empty test run.'
}
# Never reuse logs, exit files or TRX from another invocation.
New-Item -ItemType Directory -Path $resolvedOutDir | Out-Null

$stopFilePath = Join-Path $repoRoot '.agent-exchange\STOP'
$solutionPath = Join-Path $repoRoot 'server\BrewBotApp.slnx'
$appProjPath = Join-Path $repoRoot 'server\tests\BrewBotApp.Application.Tests\BrewBotApp.Application.Tests.csproj'
$infraProjPath = Join-Path $repoRoot 'server\tests\BrewBotApp.Infrastructure.Tests\BrewBotApp.Infrastructure.Tests.csproj'

$cpuCount = [Environment]::ProcessorCount
$envLines = @(
    "PHASE=$Phase",
    "CPU_COUNT=$cpuCount",
    "CONFIG=$Configuration",
    "MAX_CPU_COUNT=$MaxCpuCount",
    "MAX_PARALLEL_THREADS=$MaxParallelThreads",
    "STEP_TIMEOUT_SECONDS=$StepTimeoutSeconds",
    "POLL_INTERVAL_MS=$PollIntervalMs",
    "PS_VERSION=$($PSVersionTable.PSVersion)",
    "STARTED_AT_UTC=$([DateTime]::UtcNow.ToString('o'))"
)
$envLines | Set-Content -LiteralPath (Join-Path $resolvedOutDir 'env.txt') -Encoding UTF8

$stepRecords = New-Object System.Collections.Generic.List[object]
$expectedChildren = New-Object System.Collections.Generic.List[object]
$actualChildren = New-Object System.Collections.Generic.List[object]
$buildWarnings = $null
$buildErrors = $null
$overallExit = 0
$concurrentWallSec = $null
$stopped = $false
$timedOut = $false
$interruptionReason = $null

function Test-AndRecordStop {
    param([string]$BeforeStep)
    if (Test-GateStopRequested -StopFilePath $stopFilePath) {
        $script:stopped = $true
        $script:interruptionReason = "STOP file detected before step '$BeforeStep'."
        $script:overallExit = 130
        [Console]::Out.WriteLine("STOPPED_BEFORE=$BeforeStep")
        return $true
    }
    return $false
}

function Invoke-GateCommand {
    param(
        [Parameter(Mandatory = $true)]
        [string]$Name,

        [Parameter(Mandatory = $true)]
        [string]$CommandName,

        [string[]]$ArgumentList = @()
    )

    if (Test-AndRecordStop -BeforeStep $Name) {
        return 130
    }

    $logPath = Join-Path $resolvedOutDir "$Name.log"
    $exitPath = Join-Path $resolvedOutDir "$Name.exit"
    $elapsedPath = Join-Path $resolvedOutDir "$Name.elapsed"

    $cmdInfo = Get-Command -Name $CommandName -ErrorAction Stop
    $exitCode = 1
    $elapsedSec = 0.0

    if ($cmdInfo.CommandType -eq 'Application') {
        $handle = $null
        try {
            $handle = Start-TrackedGateProcess -Name $Name -ExecutablePath $cmdInfo.Source -ArgumentList $ArgumentList -WorkingDirectory $repoRoot -LogPath $logPath
            $waitResult = Wait-TrackedGateProcesses -Processes @($handle) -StopFilePath $stopFilePath -TimeoutSeconds $StepTimeoutSeconds -PollIntervalMs $PollIntervalMs
            $handle = $null
        }
        finally {
            if ($null -ne $handle) {
                if (-not $handle.HasExited) {
                    $handle.AppendLogLine("[GATE_INTERRUPTED] Aborted during step '$Name'.")
                    [void](Stop-OwnedProcessTree -Handle $handle -GraceMs 3000)
                }
                $handle.DrainAndClose(2000)
                try { $handle.Process.Dispose() } catch { }
            }
        }
        $res = $waitResult.Results[0]
        $exitCode = [int]$res.ExitCode
        $elapsedSec = [double]$res.ElapsedSec

        if ($waitResult.Stopped) {
            $script:stopped = $true
            $script:interruptionReason = $waitResult.Reason
            $script:overallExit = 130
            [Console]::Out.WriteLine("INTERRUPTED=$Name REASON=STOP")
        }
        elseif ($waitResult.TimedOut) {
            $script:timedOut = $true
            $script:interruptionReason = $waitResult.Reason
            $script:overallExit = 124
            [Console]::Out.WriteLine("INTERRUPTED=$Name REASON=TIMEOUT")
        }
        elseif ($waitResult.TeardownFailed) {
            $script:interruptionReason = $waitResult.Reason
            $script:overallExit = 1
            [Console]::Out.WriteLine("TEARDOWN_FAILED=$Name")
        }
    }
    else {
        # In-process PowerShell function mock (used by unit-style synthetic runner tests).
        $previousEap = $ErrorActionPreference
        $ErrorActionPreference = 'Continue'
        $global:LASTEXITCODE = $null
        $sw = [System.Diagnostics.Stopwatch]::StartNew()
        try {
            & $CommandName @ArgumentList *> $logPath
            $exitCode = if ($null -eq $LASTEXITCODE) { 1 } else { [int]$LASTEXITCODE }
        }
        catch {
            $_ | Out-File -LiteralPath $logPath -Append -Encoding UTF8
            $exitCode = 1
        }
        finally {
            $sw.Stop()
            $ErrorActionPreference = $previousEap
        }
        $elapsedSec = [math]::Round($sw.Elapsed.TotalSeconds, 2)
    }

    [string]$exitCode | Set-Content -LiteralPath $exitPath -Encoding ASCII
    $elapsedSec.ToString([System.Globalization.CultureInfo]::InvariantCulture) | Set-Content -LiteralPath $elapsedPath -Encoding ASCII

    $stepRecords.Add([pscustomobject][ordered]@{
        name        = $Name
        exit_code   = $exitCode
        elapsed_sec = $elapsedSec
        log_path    = $logPath
        exit_path   = $exitPath
    }) | Out-Null

    [Console]::Out.WriteLine("STEP=$Name EXIT=$exitCode ELAPSED=${elapsedSec}s")
    return [int]$exitCode
}

function Show-GateFailure {
    param([string]$Name)
    [Console]::Out.WriteLine("FAILED=$Name LOG=$(Join-Path $resolvedOutDir "$Name.log")")
}

function Write-Summary {
    param(
        [AllowNull()]
        [object]$Validation,
        [bool]$AllPassed
    )

    $testsSummary = @()
    if ($null -ne $Validation) {
        foreach ($child in $Validation.Children) {
            $testsSummary += [ordered]@{
                name                   = $child.Name
                passed                 = [bool]$child.Passed
                exit_code              = $child.ExitCode
                outcome                = $child.Outcome
                total                  = $child.Total
                executed               = $child.Executed
                passed_count           = $child.PassedCount
                failed                 = $child.Failed
                skipped                = $child.Skipped
                worker_processor_count = $child.WorkerProcessorCount
                trx_path               = $child.TrxPath
                log_path               = $child.Log
                failure_reasons        = @($child.FailureReasons)
            }
        }
    }

    $validationErrors = @()
    if ($null -ne $Validation -and $null -ne $Validation.GlobalErrors) {
        foreach ($err in $Validation.GlobalErrors) {
            $validationErrors += [string]$err
        }
    }

    $stepsArray = $stepRecords.ToArray()
    $summary = [ordered]@{
        phase                 = $Phase
        out_dir               = $resolvedOutDir
        cpu_count             = $cpuCount
        configuration         = $Configuration
        max_cpu_count         = $MaxCpuCount
        max_parallel_threads  = $MaxParallelThreads
        step_timeout_seconds  = $StepTimeoutSeconds
        skip_style            = $true
        skip_build            = [bool]$SkipBuild
        skip_full             = [bool]$SkipFull
        focused_filter        = $FocusedFilter
        focused_project       = $FocusedProject
        build_warnings        = $buildWarnings
        build_errors          = $buildErrors
        concurrent_wall_sec   = $concurrentWallSec
        stopped               = [bool]$stopped
        timed_out             = [bool]$timedOut
        interruption_reason   = $interruptionReason
        all_passed            = $AllPassed
        tests_final_candidate = ($Phase -eq 'final' -and $AllPassed -and (-not $SkipBuild) -and (-not $SkipFull))
        steps                 = $stepsArray
        tests                 = $testsSummary
        validation_errors     = $validationErrors
        finished_at_utc       = [DateTime]::UtcNow.ToString('o')
    }

    $summaryPath = Join-Path $resolvedOutDir 'summary.json'
    $json = $summary | ConvertTo-Json -Depth 8
    [System.IO.File]::WriteAllText($summaryPath, $json, [System.Text.UTF8Encoding]::new($false))
    [Console]::Out.WriteLine("SUMMARY=$summaryPath ALL_PASSED=$AllPassed")
}

$finished = $false
Push-Location -LiteralPath $repoRoot
try {
    do {
        $exit = Invoke-GateCommand -Name 'diff-check' -CommandName 'git' -ArgumentList @('diff', '--check')
        if ($exit -ne 0 -or $stopped -or $timedOut) { if ($overallExit -eq 0) { $overallExit = $exit }; Show-GateFailure -Name 'diff-check'; break }

        $exit = Invoke-GateCommand -Name 'diff-check-staged' -CommandName 'git' -ArgumentList @('diff', '--cached', '--check')
        if ($exit -ne 0 -or $stopped -or $timedOut) { if ($overallExit -eq 0) { $overallExit = $exit }; Show-GateFailure -Name 'diff-check-staged'; break }

        $statusPath = Join-Path $resolvedOutDir 'git-status.txt'
        $exit = Invoke-GateCommand -Name 'git-status' -CommandName 'git' -ArgumentList @('status', '--short')
        $statusLogPath = Join-Path $resolvedOutDir 'git-status.log'
        if (Test-Path -LiteralPath $statusLogPath -PathType Leaf) {
            Copy-Item -LiteralPath $statusLogPath -Destination $statusPath -Force
        }
        else {
            [IO.File]::WriteAllText($statusPath, '', [System.Text.UTF8Encoding]::new($false))
        }
        if ($exit -ne 0 -or $stopped -or $timedOut) { if ($overallExit -eq 0) { $overallExit = $exit }; Show-GateFailure -Name 'git-status'; break }

        if (-not $SkipBuild) {
            $exit = Invoke-GateCommand -Name 'build' -CommandName 'dotnet' -ArgumentList @(
                'build', $solutionPath, '-c', $Configuration, '-m', '-p:EnforceCodeStyleInBuild=false'
            )
            $buildLog = Join-Path $resolvedOutDir 'build.log'
            if (Test-Path -LiteralPath $buildLog -PathType Leaf) {
                $warnMatch = Select-String -LiteralPath $buildLog -Pattern '^\s*(\d+)\s+Warning\(s\)' | Select-Object -Last 1
                $errMatch = Select-String -LiteralPath $buildLog -Pattern '^\s*(\d+)\s+Error\(s\)' | Select-Object -Last 1
                if ($null -ne $warnMatch) { $buildWarnings = [int]$warnMatch.Matches[0].Groups[1].Value }
                if ($null -ne $errMatch) { $buildErrors = [int]$errMatch.Matches[0].Groups[1].Value }
                [Console]::Out.WriteLine("BUILD_SUMMARY warnings=$buildWarnings errors=$buildErrors")
            }
            if ($exit -ne 0 -or $stopped -or $timedOut) { if ($overallExit -eq 0) { $overallExit = $exit }; Show-GateFailure -Name 'build'; break }
        }

        if ($hasFocused) {
            $focusedTargets = @()
            if ($FocusedProject -eq 'infra') {
                $focusedTargets += [pscustomobject]@{ Name = 'focused'; Project = $infraProjPath; TrxDir = 'trx-focused'; TrxFile = 'focused.trx' }
            }
            elseif ($FocusedProject -eq 'app') {
                $focusedTargets += [pscustomobject]@{ Name = 'focused'; Project = $appProjPath; TrxDir = 'trx-focused'; TrxFile = 'focused.trx' }
            }
            else {
                $focusedTargets += [pscustomobject]@{ Name = 'focused-app'; Project = $appProjPath; TrxDir = 'trx-focused-app'; TrxFile = 'focused-app.trx' }
                $focusedTargets += [pscustomobject]@{ Name = 'focused-infra'; Project = $infraProjPath; TrxDir = 'trx-focused-infra'; TrxFile = 'focused-infra.trx' }
            }

            $focusedFailed = $false
            foreach ($target in $focusedTargets) {
                if (Test-AndRecordStop -BeforeStep $target.Name) {
                    $focusedFailed = $true
                    break
                }

                $trxDirPath = Join-Path $resolvedOutDir $target.TrxDir
                New-Item -ItemType Directory -Path $trxDirPath | Out-Null
                $loggerArg = "trx;LogFileName=$($target.TrxFile)"
                $expectedChildren.Add([pscustomobject]@{
                    Name             = $target.Name
                    ResultsDirectory = $trxDirPath
                    TrxFileName      = $target.TrxFile
                }) | Out-Null

                $exit = Invoke-GateCommand -Name $target.Name -CommandName 'dotnet' -ArgumentList @(
                    'test', $target.Project, '-c', $Configuration, '--no-build',
                    '--filter', $FocusedFilter,
                    '--logger', $loggerArg,
                    '--results-directory', $trxDirPath,
                    '--', "RunConfiguration.MaxCpuCount=$MaxCpuCount", "xUnit.MaxParallelThreads=$MaxParallelThreads"
                )
                $actualChildren.Add([pscustomobject]@{
                    Name     = $target.Name
                    ExitCode = $exit
                    Log      = (Join-Path $resolvedOutDir "$($target.Name).log")
                }) | Out-Null

                if ($exit -ne 0 -or $stopped -or $timedOut) {
                    if ($overallExit -eq 0) { $overallExit = $exit }
                    Show-GateFailure -Name $target.Name
                    $focusedFailed = $true
                    break
                }
            }
            if ($focusedFailed) { break }
        }

        if (-not $SkipFull) {
            if (Test-AndRecordStop -BeforeStep 'full-concurrent') { break }

            $trxAppDir = Join-Path $resolvedOutDir 'trx-app'
            $trxInfraDir = Join-Path $resolvedOutDir 'trx-infra'
            New-Item -ItemType Directory -Path $trxAppDir | Out-Null
            New-Item -ItemType Directory -Path $trxInfraDir | Out-Null

            $expectedChildren.Add([pscustomobject]@{ Name = 'app'; ResultsDirectory = $trxAppDir; TrxFileName = 'app.trx' }) | Out-Null
            $expectedChildren.Add([pscustomobject]@{ Name = 'infra'; ResultsDirectory = $trxInfraDir; TrxFileName = 'infra.trx' }) | Out-Null

            $appArgs = @(
                'test', $appProjPath, '-c', $Configuration, '--no-build',
                '--logger', 'trx;LogFileName=app.trx',
                '--results-directory', $trxAppDir,
                '--', "RunConfiguration.MaxCpuCount=$MaxCpuCount", "xUnit.MaxParallelThreads=$MaxParallelThreads"
            )
            $infraArgs = @(
                'test', $infraProjPath, '-c', $Configuration, '--no-build',
                '--logger', 'trx;LogFileName=infra.trx',
                '--results-directory', $trxInfraDir,
                '--', "RunConfiguration.MaxCpuCount=$MaxCpuCount", "xUnit.MaxParallelThreads=$MaxParallelThreads"
            )

            $dotnetCmd = Get-Command -Name 'dotnet' -ErrorAction Stop
            if ($dotnetCmd.CommandType -eq 'Application') {
                $appLog = Join-Path $resolvedOutDir 'app.log'
                $infraLog = Join-Path $resolvedOutDir 'infra.log'
                $handles = New-Object System.Collections.Generic.List[object]
                $waitAll = $null

                try {
                    $appHandle = Start-TrackedGateProcess -Name 'app' -ExecutablePath $dotnetCmd.Source -ArgumentList $appArgs -WorkingDirectory $repoRoot -LogPath $appLog
                    $handles.Add($appHandle) | Out-Null

                    # Check STOP before launching the second concurrent project.
                    if (Test-GateStopRequested -StopFilePath $stopFilePath) {
                        $stopped = $true
                        $interruptionReason = "STOP file detected before launching second concurrent project 'infra'."
                        $overallExit = 130
                        $appHandle.AppendLogLine("[GATE_INTERRUPTED] $interruptionReason")
                        $td = Stop-OwnedProcessTree -Handle $appHandle -GraceMs 3000
                        if (-not $td.Succeeded) {
                            $interruptionReason = "$interruptionReason; owned-process teardown failed."
                            [Console]::Out.WriteLine("TEARDOWN_FAILED=app")
                        }
                        $appHandle.DrainAndClose(2000)
                        $concurrentWallSec = $appHandle.GetElapsedSeconds()
                        $concurrentWallSec.ToString([System.Globalization.CultureInfo]::InvariantCulture) | Set-Content -LiteralPath (Join-Path $resolvedOutDir 'full-wall.elapsed') -Encoding ASCII
                        '130' | Set-Content -LiteralPath (Join-Path $resolvedOutDir 'app.exit') -Encoding ASCII
                        $concurrentWallSec.ToString([System.Globalization.CultureInfo]::InvariantCulture) | Set-Content -LiteralPath (Join-Path $resolvedOutDir 'app.elapsed') -Encoding ASCII
                        $stepRecords.Add([pscustomobject][ordered]@{
                            name = 'app'; exit_code = 130; elapsed_sec = $concurrentWallSec; log_path = $appLog; exit_path = (Join-Path $resolvedOutDir 'app.exit')
                        }) | Out-Null
                        $actualChildren.Add([pscustomobject]@{ Name = 'app'; ExitCode = 130; Log = $appLog }) | Out-Null
                        [Console]::Out.WriteLine("STOPPED_BEFORE=infra")
                        break
                    }

                    $infraHandle = Start-TrackedGateProcess -Name 'infra' -ExecutablePath $dotnetCmd.Source -ArgumentList $infraArgs -WorkingDirectory $repoRoot -LogPath $infraLog
                    $handles.Add($infraHandle) | Out-Null

                    $waitAll = Wait-TrackedGateProcesses -Processes $handles.ToArray() -StopFilePath $stopFilePath -TimeoutSeconds $StepTimeoutSeconds -PollIntervalMs $PollIntervalMs
                    $handles.Clear()
                }
                finally {
                    foreach ($h in $handles) {
                        if (-not $h.HasExited) {
                            $h.AppendLogLine("[GATE_INTERRUPTED] Aborted due to launch/wait exception while running '$($h.Name)'.")
                            [void](Stop-OwnedProcessTree -Handle $h -GraceMs 3000)
                        }
                        $h.DrainAndClose(2000)
                        $h.DisposeProcess()
                    }
                }

                if ($null -eq $waitAll) {
                    if ($overallExit -eq 0) { $overallExit = 1 }
                    break
                }

                $concurrentWallSec = $waitAll.WallElapsedSec
                $concurrentWallSec.ToString([System.Globalization.CultureInfo]::InvariantCulture) | Set-Content -LiteralPath (Join-Path $resolvedOutDir 'full-wall.elapsed') -Encoding ASCII

                if ($waitAll.Stopped) {
                    $stopped = $true
                    $interruptionReason = $waitAll.Reason
                    $overallExit = 130
                    [Console]::Out.WriteLine("INTERRUPTED=full-concurrent REASON=STOP")
                }
                elseif ($waitAll.TimedOut) {
                    $timedOut = $true
                    $interruptionReason = $waitAll.Reason
                    $overallExit = 124
                    [Console]::Out.WriteLine("INTERRUPTED=full-concurrent REASON=TIMEOUT")
                }
                elseif ($waitAll.TeardownFailed) {
                    $interruptionReason = $waitAll.Reason
                    $overallExit = 1
                    [Console]::Out.WriteLine("TEARDOWN_FAILED=full-concurrent")
                }

                foreach ($res in $waitAll.Results) {
                    $name = $res.Name
                    $exitCode = [int]$res.ExitCode
                    $elapsedSec = [double]$res.ElapsedSec
                    $logPath = $res.LogPath
                    $exitPath = Join-Path $resolvedOutDir "$name.exit"
                    $elapsedPath = Join-Path $resolvedOutDir "$name.elapsed"

                    [string]$exitCode | Set-Content -LiteralPath $exitPath -Encoding ASCII
                    $elapsedSec.ToString([System.Globalization.CultureInfo]::InvariantCulture) | Set-Content -LiteralPath $elapsedPath -Encoding ASCII

                    $stepRecords.Add([pscustomobject][ordered]@{
                        name        = $name
                        exit_code   = $exitCode
                        elapsed_sec = $elapsedSec
                        log_path    = $logPath
                        exit_path   = $exitPath
                    }) | Out-Null
                    $actualChildren.Add([pscustomobject]@{
                        Name     = $name
                        ExitCode = $exitCode
                        Log      = $logPath
                    }) | Out-Null
                    [Console]::Out.WriteLine("STEP=$name EXIT=$exitCode ELAPSED=${elapsedSec}s")
                    if ($exitCode -ne 0) {
                        if ($overallExit -eq 0) { $overallExit = $exitCode }
                        Show-GateFailure -Name $name
                    }
                }
                [Console]::Out.WriteLine("CONCURRENT_WALL=${concurrentWallSec}s")
            }
            else {
                # In-process mock fallback.
                $swAll = [System.Diagnostics.Stopwatch]::StartNew()
                $exitApp = Invoke-GateCommand -Name 'app' -CommandName 'dotnet' -ArgumentList $appArgs
                $actualChildren.Add([pscustomobject]@{ Name = 'app'; ExitCode = $exitApp; Log = (Join-Path $resolvedOutDir 'app.log') }) | Out-Null
                if (-not (Test-AndRecordStop -BeforeStep 'infra')) {
                    $exitInfra = Invoke-GateCommand -Name 'infra' -CommandName 'dotnet' -ArgumentList $infraArgs
                    $actualChildren.Add([pscustomobject]@{ Name = 'infra'; ExitCode = $exitInfra; Log = (Join-Path $resolvedOutDir 'infra.log') }) | Out-Null
                    if ($exitInfra -ne 0 -and $overallExit -eq 0) { $overallExit = $exitInfra }
                }
                if ($exitApp -ne 0 -and $overallExit -eq 0) { $overallExit = $exitApp }
                $swAll.Stop()
                $concurrentWallSec = [math]::Round($swAll.Elapsed.TotalSeconds, 2)
                $concurrentWallSec.ToString([System.Globalization.CultureInfo]::InvariantCulture) | Set-Content -LiteralPath (Join-Path $resolvedOutDir 'full-wall.elapsed') -Encoding ASCII
                [Console]::Out.WriteLine("CONCURRENT_WALL=${concurrentWallSec}s")
            }
        }
    } while ($false)
    $finished = $true
}
finally {
    Pop-Location
    $validation = $null
    if ($expectedChildren.Count -gt 0) {
        # TestRunEvidence.ps1 expects default PS 5.1 array-Count semantics (not StrictMode Latest).
        Set-StrictMode -Off
        try {
            $validation = Test-ExpectedChildTestRuns -ExpectedChildren $expectedChildren.ToArray() -ActualResults $actualChildren.ToArray()
        }
        finally {
            Set-StrictMode -Version Latest
        }
        foreach ($child in $validation.Children) {
            [Console]::Out.WriteLine(
                "TRX_$($child.Name.ToUpperInvariant()) passed=$($child.Passed) outcome=$($child.Outcome) total=$($child.Total) executed=$($child.Executed) passedCount=$($child.PassedCount) failed=$($child.Failed) skipped=$($child.Skipped) workerCpu=$($child.WorkerProcessorCount) path=$($child.TrxPath)"
            )
            if (-not $child.Passed) {
                foreach ($reason in $child.FailureReasons) {
                    [Console]::Out.WriteLine("  FAIL: $reason")
                }
            }
        }
        if (-not $validation.Passed) {
            foreach ($err in $validation.GlobalErrors) {
                [Console]::Out.WriteLine("VALIDATION_ERROR: $err")
            }
            if ($overallExit -eq 0) { $overallExit = 1 }
        }
    }

    if (($stopped -or $timedOut) -and $overallExit -eq 0) {
        $overallExit = if ($stopped) { 130 } else { 124 }
    }

    $allPassed = $finished -and (-not $stopped) -and (-not $timedOut) -and ($overallExit -eq 0) -and ($null -eq $validation -or $validation.Passed)
    Write-Summary -Validation $validation -AllPassed $allPassed
}

exit $overallExit
