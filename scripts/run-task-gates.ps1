<#
.SYNOPSIS
Runs BrewBotApp style, build, focused, and concurrent full test gates with retained evidence.

.DESCRIPTION
PowerShell 5.1+ gate runner. Use a new directory under .artifacts/ (relative to repo root).
-SkipFull requires a nonblank -FocusedFilter. -FocusedProject defaults to infra.
-Format edits files repository-wide before checking style. -SkipBuild reuses existing binaries.
Captures per-step .log, .exit, .elapsed files, deterministic named TRX files,
git-status.txt, env.txt, and summary.json under -OutDir, and validates all
executed test runs fail-closed via scripts/TestRunEvidence.ps1.

.EXAMPLE
.\scripts\run-task-gates.ps1 -OutDir .artifacts\my-task-800\baseline -Phase baseline -SkipStyle -SkipFull -FocusedFilter "FullyQualifiedName~BrewSessionUsage"

.EXAMPLE
.\scripts\run-task-gates.ps1 -OutDir .artifacts\my-task-800\final -Phase final -Format -FocusedFilter "FullyQualifiedName~BrewSessionUsage"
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
    [string]$MaxParallelThreads = '0'
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$repoRoot = Split-Path -Parent $PSScriptRoot
$evidenceScript = Join-Path $PSScriptRoot 'TestRunEvidence.ps1'
if (-not (Test-Path -LiteralPath $evidenceScript -PathType Leaf)) {
    throw "Required helper script not found: $evidenceScript"
}
. $evidenceScript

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
if ($SkipStyle -and $Format) {
    throw 'Cannot combine -Format with -SkipStyle.'
}
# Never reuse logs, exit files or TRX from another invocation.
New-Item -ItemType Directory -Path $resolvedOutDir | Out-Null

$solutionPath = Join-Path $repoRoot 'server\BrewBotApp.slnx'
$appProjPath = Join-Path $repoRoot 'server\tests\BrewBotApp.Application.Tests\BrewBotApp.Application.Tests.csproj'
$infraProjPath = Join-Path $repoRoot 'server\tests\BrewBotApp.Infrastructure.Tests\BrewBotApp.Infrastructure.Tests.csproj'
$styleScriptPath = Join-Path $PSScriptRoot 'check-code-style.ps1'

$cpuCount = [Environment]::ProcessorCount
$envLines = @(
    "PHASE=$Phase",
    "CPU_COUNT=$cpuCount",
    "CONFIG=$Configuration",
    "MAX_CPU_COUNT=$MaxCpuCount",
    "MAX_PARALLEL_THREADS=$MaxParallelThreads",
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

function Invoke-GateStep {
    param(
        [Parameter(Mandatory = $true)]
        [string]$Name,

        [Parameter(Mandatory = $true)]
        [scriptblock]$Action
    )

    $logPath = Join-Path $resolvedOutDir "$Name.log"
    $exitPath = Join-Path $resolvedOutDir "$Name.exit"
    $elapsedPath = Join-Path $resolvedOutDir "$Name.elapsed"

    $previousEap = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    $global:LASTEXITCODE = $null
    $sw = [System.Diagnostics.Stopwatch]::StartNew()
    try {
        & $Action *> $logPath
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

function Read-TrimmedIntFile {
    param([Parameter(Mandatory = $true)][string]$Path)

    if (-not (Test-Path -LiteralPath $Path -PathType Leaf)) {
        return $null
    }
    $text = ([string](Get-Content -LiteralPath $Path -Raw)).Trim()
    $parsed = 0
    if ([int]::TryParse($text, [System.Globalization.NumberStyles]::Integer, [System.Globalization.CultureInfo]::InvariantCulture, [ref]$parsed)) {
        return $parsed
    }
    return $null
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
        skip_style            = [bool]$SkipStyle
        skip_build            = [bool]$SkipBuild
        skip_full             = [bool]$SkipFull
        focused_filter        = $FocusedFilter
        focused_project       = $FocusedProject
        build_warnings        = $buildWarnings
        build_errors          = $buildErrors
        concurrent_wall_sec   = $concurrentWallSec
        all_passed            = $AllPassed
        tests_final_candidate = ($Phase -eq 'final' -and $AllPassed -and (-not $SkipStyle) -and (-not $SkipBuild) -and (-not $SkipFull))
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
        if (-not $SkipStyle) {
            if ($Format) {
                $exit = Invoke-GateStep -Name 'tool-restore' -Action { dotnet tool restore }
                if ($exit -ne 0) { $overallExit = $exit; Show-GateFailure -Name 'tool-restore'; break }
                $exit = Invoke-GateStep -Name 'dotnet-format' -Action {
                    dotnet format style $solutionPath --diagnostics IDE0011 IDE0009 IDE1006 --no-restore
                }
                if ($exit -ne 0) { $overallExit = $exit; Show-GateFailure -Name 'dotnet-format'; break }

                $exit = Invoke-GateStep -Name 'csharpier' -Action { dotnet csharpier format . }
                if ($exit -ne 0) { $overallExit = $exit; Show-GateFailure -Name 'csharpier'; break }
            }

            $exit = Invoke-GateStep -Name 'check-style' -Action { & $styleScriptPath }
            if ($exit -ne 0) { $overallExit = $exit; Show-GateFailure -Name 'check-style'; break }

            $exit = Invoke-GateStep -Name 'diff-check' -Action { git diff --check }
            if ($exit -ne 0) { $overallExit = $exit; Show-GateFailure -Name 'diff-check'; break }
        }

        $statusPath = Join-Path $resolvedOutDir 'git-status.txt'
        $exit = Invoke-GateStep -Name 'git-status' -Action {
            $lines = @(git status --short)
            [IO.File]::WriteAllLines($statusPath, [string[]]$lines)
        }
        if ($exit -ne 0) { $overallExit = $exit; Show-GateFailure -Name 'git-status'; break }

        if (-not $SkipBuild) {
            $exit = Invoke-GateStep -Name 'build' -Action {
                dotnet build $solutionPath -c $Configuration -m
            }
            $buildLog = Join-Path $resolvedOutDir 'build.log'
            if (Test-Path -LiteralPath $buildLog -PathType Leaf) {
                $warnMatch = Select-String -LiteralPath $buildLog -Pattern '^\s*(\d+)\s+Warning\(s\)' | Select-Object -Last 1
                $errMatch = Select-String -LiteralPath $buildLog -Pattern '^\s*(\d+)\s+Error\(s\)' | Select-Object -Last 1
                if ($null -ne $warnMatch) { $buildWarnings = [int]$warnMatch.Matches[0].Groups[1].Value }
                if ($null -ne $errMatch) { $buildErrors = [int]$errMatch.Matches[0].Groups[1].Value }
                [Console]::Out.WriteLine("BUILD_SUMMARY warnings=$buildWarnings errors=$buildErrors")
            }
            if ($exit -ne 0) { $overallExit = $exit; Show-GateFailure -Name 'build'; break }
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
                $trxDirPath = Join-Path $resolvedOutDir $target.TrxDir
                New-Item -ItemType Directory -Path $trxDirPath | Out-Null
                $loggerArg = "trx;LogFileName=$($target.TrxFile)"
                $expectedChildren.Add([pscustomobject]@{
                    Name             = $target.Name
                    ResultsDirectory = $trxDirPath
                    TrxFileName      = $target.TrxFile
                }) | Out-Null

                $exit = Invoke-GateStep -Name $target.Name -Action {
                    dotnet test $target.Project -c $Configuration --no-build --filter $FocusedFilter --logger $loggerArg --results-directory $trxDirPath -- "RunConfiguration.MaxCpuCount=$MaxCpuCount" "xUnit.MaxParallelThreads=$MaxParallelThreads"
                }
                $actualChildren.Add([pscustomobject]@{
                    Name     = $target.Name
                    ExitCode = $exit
                    Log      = (Join-Path $resolvedOutDir "$($target.Name).log")
                }) | Out-Null

                if ($exit -ne 0) {
                    $overallExit = $exit
                    Show-GateFailure -Name $target.Name
                    $focusedFailed = $true
                    break
                }
            }
            if ($focusedFailed) { break }
        }

        if (-not $SkipFull) {
            $trxAppDir = Join-Path $resolvedOutDir 'trx-app'
            $trxInfraDir = Join-Path $resolvedOutDir 'trx-infra'
            New-Item -ItemType Directory -Path $trxAppDir | Out-Null
            New-Item -ItemType Directory -Path $trxInfraDir | Out-Null

            $expectedChildren.Add([pscustomobject]@{ Name = 'app'; ResultsDirectory = $trxAppDir; TrxFileName = 'app.trx' }) | Out-Null
            $expectedChildren.Add([pscustomobject]@{ Name = 'infra'; ResultsDirectory = $trxInfraDir; TrxFileName = 'infra.trx' }) | Out-Null

            $jobScript = {
                param($root, $outDir, $name, $projectPath, $config, $trxDir, $trxFile, $maxCpu, $maxThreads)
                $ErrorActionPreference = 'Stop'
                Set-Location -LiteralPath $root
                $ErrorActionPreference = 'Continue'
                $logPath = Join-Path $outDir "$name.log"
                $exitPath = Join-Path $outDir "$name.exit"
                $elapsedPath = Join-Path $outDir "$name.elapsed"
                $loggerArg = "trx;LogFileName=$trxFile"

                $global:LASTEXITCODE = $null
                $sw = [System.Diagnostics.Stopwatch]::StartNew()
                try {
                    dotnet test $projectPath -c $config --no-build --logger $loggerArg --results-directory $trxDir -- "RunConfiguration.MaxCpuCount=$maxCpu" "xUnit.MaxParallelThreads=$maxThreads" *> $logPath
                    $code = if ($null -eq $LASTEXITCODE) { 1 } else { [int]$LASTEXITCODE }
                }
                catch {
                    $_ | Out-File -LiteralPath $logPath -Append -Encoding UTF8
                    $code = 1
                }
                finally {
                    $sw.Stop()
                }

                $ErrorActionPreference = 'Stop'
                [string]$code | Set-Content -LiteralPath $exitPath -Encoding ASCII
                ([math]::Round($sw.Elapsed.TotalSeconds, 2)).ToString([System.Globalization.CultureInfo]::InvariantCulture) | Set-Content -LiteralPath $elapsedPath -Encoding ASCII
                return $code
            }

            $jobs = @()
            $swAll = [System.Diagnostics.Stopwatch]::StartNew()
            try {
                $jobs += Start-Job -Name 'gate-app' -ScriptBlock $jobScript -ArgumentList $repoRoot, $resolvedOutDir, 'app', $appProjPath, $Configuration, $trxAppDir, 'app.trx', $MaxCpuCount, $MaxParallelThreads
                $jobs += Start-Job -Name 'gate-infra' -ScriptBlock $jobScript -ArgumentList $repoRoot, $resolvedOutDir, 'infra', $infraProjPath, $Configuration, $trxInfraDir, 'infra.trx', $MaxCpuCount, $MaxParallelThreads
                Wait-Job -Job $jobs | Out-Null
                $swAll.Stop()
                foreach ($j in $jobs) {
                    if ($j.State -ne 'Completed') {
                        $overallExit = 1
                        [Console]::Out.WriteLine("JOB_FAILED name=$($j.Name) reason=$($j.ChildJobs[0].JobStateInfo.Reason)")
                    }
                    Receive-Job -Job $j -ErrorAction SilentlyContinue | Out-Null
                }
            }
            finally {
                if ($swAll.IsRunning) { $swAll.Stop() }
                if ($jobs.Count -gt 0) {
                    Remove-Job -Job $jobs -Force -ErrorAction SilentlyContinue
                }
            }

            $concurrentWallSec = [math]::Round($swAll.Elapsed.TotalSeconds, 2)
            $concurrentWallSec.ToString([System.Globalization.CultureInfo]::InvariantCulture) | Set-Content -LiteralPath (Join-Path $resolvedOutDir 'full-wall.elapsed') -Encoding ASCII

            foreach ($name in @('app', 'infra')) {
                $exitCode = Read-TrimmedIntFile -Path (Join-Path $resolvedOutDir "$name.exit")
                $elapsedSec = $null
                $elapsedPath = Join-Path $resolvedOutDir "$name.elapsed"
                if (Test-Path -LiteralPath $elapsedPath -PathType Leaf) {
                    $elapsedText = ([string](Get-Content -LiteralPath $elapsedPath -Raw)).Trim()
                    $parsedDouble = 0.0
                    if ([double]::TryParse($elapsedText, [System.Globalization.NumberStyles]::Float, [System.Globalization.CultureInfo]::InvariantCulture, [ref]$parsedDouble)) {
                        $elapsedSec = $parsedDouble
                    }
                }
                $logPath = Join-Path $resolvedOutDir "$name.log"
                $stepRecords.Add([pscustomobject][ordered]@{
                    name        = $name
                    exit_code   = $exitCode
                    elapsed_sec = $elapsedSec
                    log_path    = $logPath
                    exit_path   = (Join-Path $resolvedOutDir "$name.exit")
                }) | Out-Null
                $actualChildren.Add([pscustomobject]@{
                    Name     = $name
                    ExitCode = $exitCode
                    Log      = $logPath
                }) | Out-Null
                [Console]::Out.WriteLine("STEP=$name EXIT=$exitCode ELAPSED=${elapsedSec}s")
                if ($null -eq $exitCode -or $exitCode -ne 0) {
                    $overallExit = if ($null -eq $exitCode) { 1 } else { $exitCode }
                    Show-GateFailure -Name $name
                }
            }
            [Console]::Out.WriteLine("CONCURRENT_WALL=${concurrentWallSec}s")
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

    $allPassed = $finished -and ($overallExit -eq 0) -and ($null -eq $validation -or $validation.Passed)
    Write-Summary -Validation $validation -AllPassed $allPassed
}

exit $overallExit
