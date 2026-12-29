# Synthetic isolated-mirror tests for scripts/run-task-gates.ps1:
# Verifies STOP detection, finite timeouts, owned-process-tree teardown,
# staged+unstaged git diff --check, argument fidelity, and valid/invalid TRX evidence.
# Runs strictly inside an isolated mirror under .artifacts/gates112/ — never touches live STOP or live Git index.
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$repoRoot = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$runId = [guid]::NewGuid().ToString('N').Substring(0, 8)
$mirrorRoot = Join-Path $repoRoot ".artifacts\gates112\synthetic-$runId"
$mirrorScripts = Join-Path $mirrorRoot 'scripts'
$mirrorBin = Join-Path $mirrorRoot 'bin'
$mirrorStopDir = Join-Path $mirrorRoot '.agent-exchange'
$mirrorStopFile = Join-Path $mirrorStopDir 'STOP'

New-Item -ItemType Directory -Path $mirrorScripts, $mirrorBin, $mirrorStopDir, (Join-Path $mirrorRoot '.artifacts') | Out-Null

# Copy runner and helpers into isolated mirror.
Copy-Item -LiteralPath (Join-Path $repoRoot 'scripts\run-task-gates.ps1') -Destination $mirrorScripts
Copy-Item -LiteralPath (Join-Path $repoRoot 'scripts\TestRunEvidence.ps1') -Destination $mirrorScripts
$processHelperSrc = Join-Path $repoRoot 'scripts\TaskGateProcess.ps1'
if (Test-Path -LiteralPath $processHelperSrc -PathType Leaf) {
    Copy-Item -LiteralPath $processHelperSrc -Destination $mirrorScripts
}
$mirrorRunner = Join-Path $mirrorScripts 'run-task-gates.ps1'

# Compile a lightweight native fake dotnet.exe (Windows PowerShell 5.1 compatible) for exact argv & child-process tests.
$fakeDotnetExe = Join-Path $mirrorBin 'dotnet.exe'
$fakeDotnetSource = @'
using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;

public static class Program
{
    public static int Main(string[] args)
    {
        string mode = Environment.GetEnvironmentVariable("FAKE_DOTNET_MODE") ?? "pass";
        string stateDir = Environment.GetEnvironmentVariable("FAKE_DOTNET_STATE_DIR") ?? Path.GetTempPath();
        string cmd = args.Length > 0 ? args[0] : "";
        string target = args.Length > 1 ? args[1] : "";

        string label = cmd;
        if (cmd == "test")
        {
            if (target.IndexOf("Application.Tests", StringComparison.OrdinalIgnoreCase) >= 0) label = "test-app";
            else if (target.IndexOf("Infrastructure.Tests", StringComparison.OrdinalIgnoreCase) >= 0) label = "test-infra";
            else label = "test-other";
        }

        string resultsDir = null;
        string trxName = null;
        string filterVal = null;
        for (int i = 0; i < args.Length; i++)
        {
            if (args[i] == "--results-directory" && i + 1 < args.Length) resultsDir = args[i + 1];
            else if (args[i] == "--logger" && i + 1 < args.Length)
            {
                string val = args[i + 1];
                int idx = val.IndexOf("LogFileName=", StringComparison.OrdinalIgnoreCase);
                if (idx >= 0) trxName = val.Substring(idx + "LogFileName=".Length);
            }
            else if (args[i] == "--filter" && i + 1 < args.Length) filterVal = args[i + 1];
        }

        if (cmd == "test" && !string.IsNullOrEmpty(filterVal))
        {
            label = "focused-" + label;
        }

        Directory.CreateDirectory(stateDir);
        string invFile = Path.Combine(stateDir, "invocations.log");
        lock (typeof(Program))
        {
            File.AppendAllText(invFile, label + "|" + (filterVal ?? "") + Environment.NewLine, Encoding.UTF8);
        }

        if (cmd == "build")
        {
            if (mode == "infra-launch-throws")
            {
                string outDir = Environment.GetEnvironmentVariable("FAKE_OUT_DIR");
                if (!string.IsNullOrEmpty(outDir))
                {
                    Directory.CreateDirectory(Path.Combine(outDir, "infra.log"));
                }
            }
            Console.WriteLine("    0 Warning(s)");
            Console.WriteLine("    0 Error(s)");
            return 0;
        }

        if (mode == "infra-launch-throws" && label == "test-app")
        {
            Process child = SpawnChildSleep();
            File.WriteAllText(Path.Combine(stateDir, "app-launch-fail-pids.txt"),
                Process.GetCurrentProcess().Id + "," + child.Id, Encoding.UTF8);
            Thread.Sleep(30000);
            return 0;
        }

        if (mode == "stop-during-focused-app" && label == "focused-test-app")
        {
            string stopPath = Environment.GetEnvironmentVariable("FAKE_STOP_PATH");
            Process child = SpawnChildSleep();
            File.WriteAllText(Path.Combine(stateDir, "owned-pids.txt"),
                Process.GetCurrentProcess().Id + "," + child.Id, Encoding.UTF8);
            Thread.Sleep(250);
            if (!string.IsNullOrEmpty(stopPath))
            {
                Directory.CreateDirectory(Path.GetDirectoryName(stopPath));
                File.WriteAllText(stopPath, "synthetic stop", Encoding.UTF8);
            }
            Thread.Sleep(30000);
            return 0;
        }

        if (mode == "hang-infra" && label == "test-infra")
        {
            Process child = SpawnChildSleep();
            File.WriteAllText(Path.Combine(stateDir, "hang-pids.txt"),
                Process.GetCurrentProcess().Id + "," + child.Id, Encoding.UTF8);
            Thread.Sleep(30000);
            return 0;
        }

        if (cmd == "test" && !string.IsNullOrEmpty(resultsDir) && !string.IsNullOrEmpty(trxName))
        {
            Directory.CreateDirectory(resultsDir);
            string trxPath = Path.Combine(resultsDir, trxName);

            if (mode == "malformed-trx" && label == "focused-test-infra")
            {
                File.WriteAllText(trxPath, "<TestRun><Broken", Encoding.UTF8);
                return 0;
            }
            if (mode == "missing-trx" && label == "focused-test-app")
            {
                return 0;
            }
            if (mode == "failed-trx" && label == "focused-test-infra")
            {
                WriteTrx(trxPath, "Failed", total: 2, executed: 2, passed: 1, failed: 1);
                return 0;
            }
            if (mode == "nonzero-with-valid-trx" && label == "focused-test-app")
            {
                WriteTrx(trxPath, "Completed", total: 2, executed: 2, passed: 2, failed: 0);
                return 5;
            }
            if (mode == "partial-concurrent-fail" && label == "test-infra")
            {
                WriteTrx(trxPath, "Failed", total: 3, executed: 3, passed: 2, failed: 1);
                return 1;
            }

            WriteTrx(trxPath, "Completed", total: 2, executed: 2, passed: 2, failed: 0);
            return 0;
        }

        return 0;
    }

    private static Process SpawnChildSleep()
    {
        var psi = new ProcessStartInfo
        {
            FileName = "powershell.exe",
            Arguments = "-NoProfile -NonInteractive -Command \"Start-Sleep -Seconds 30\"",
            UseShellExecute = false,
            CreateNoWindow = true
        };
        return Process.Start(psi);
    }

    private static void WriteTrx(string path, string outcome, int total, int executed, int passed, int failed)
    {
        var sb = new StringBuilder();
        sb.Append("<?xml version=\"1.0\" encoding=\"utf-8\"?>");
        sb.Append("<TestRun id=\"11111111-1111-1111-1111-111111111111\" name=\"synthetic\" xmlns=\"http://microsoft.com/schemas/VisualStudio/TeamTest/2010\">");
        sb.Append("<Results>");
        for (int i = 1; i <= passed; i++)
        {
            sb.AppendFormat("<UnitTestResult testName=\"Synthetic.Pass{0}\" outcome=\"Passed\" />", i);
        }
        for (int i = 1; i <= failed; i++)
        {
            sb.AppendFormat("<UnitTestResult testName=\"Synthetic.Fail{0}\" outcome=\"Failed\" />", i);
        }
        int skipped = Math.Max(0, total - executed);
        for (int i = 1; i <= skipped; i++)
        {
            sb.AppendFormat("<UnitTestResult testName=\"Synthetic.Skip{0}\" outcome=\"NotExecuted\" />", i);
        }
        sb.Append("</Results>");
        sb.AppendFormat(
            "<ResultSummary outcome=\"{0}\"><Counters total=\"{1}\" executed=\"{2}\" passed=\"{3}\" failed=\"{4}\" error=\"0\" timeout=\"0\" aborted=\"0\" inconclusive=\"0\" passedButRunAborted=\"0\" notRunnable=\"0\" notExecuted=\"{5}\" disconnected=\"0\" warning=\"0\" completed=\"0\" inProgress=\"0\" pending=\"0\" /></ResultSummary>",
            outcome, total, executed, passed, failed, skipped);
        sb.Append("</TestRun>");
        File.WriteAllText(path, sb.ToString(), Encoding.UTF8);
    }
}
'@

Add-Type -TypeDefinition $fakeDotnetSource -OutputAssembly $fakeDotnetExe -OutputType ConsoleApplication

# Isolate Git environment variables so mirror git commands can NEVER inherit or mutate live Git config/index.
$gitEnvNames = @(
    'GIT_DIR', 'GIT_WORK_TREE', 'GIT_INDEX_FILE', 'GIT_OBJECT_DIRECTORY',
    'GIT_ALTERNATE_OBJECT_DIRECTORIES', 'GIT_COMMON_DIR',
    'GIT_CONFIG_GLOBAL', 'GIT_CONFIG_SYSTEM', 'GIT_CONFIG_PARAMETERS', 'GIT_CONFIG_COUNT'
)
$savedGitEnv = @{}
foreach ($envName in $gitEnvNames) {
    $savedGitEnv[$envName] = [Environment]::GetEnvironmentVariable($envName, 'Process')
    [Environment]::SetEnvironmentVariable($envName, $null, 'Process')
}

function Invoke-MirrorGit {
    param([string[]]$GitArgs)
    & git @GitArgs | Out-Null
    if ($LASTEXITCODE -ne 0) {
        throw "Isolated mirror git failed (exit $LASTEXITCODE): git $($GitArgs -join ' ')"
    }
}

# Initialize an isolated git repository inside $mirrorRoot (never touches live repo).
Push-Location -LiteralPath $mirrorRoot
try {
    Invoke-MirrorGit @('init', '-q')
    if (-not (Test-Path -LiteralPath (Join-Path $mirrorRoot '.git') -PathType Container)) {
        throw "Isolated mirror .git directory was not created under $mirrorRoot"
    }
    Invoke-MirrorGit @('config', '--local', 'user.email', 'synthetic@example.invalid')
    Invoke-MirrorGit @('config', '--local', 'user.name', 'Synthetic Gate Test')
    'clean line' | Set-Content -LiteralPath (Join-Path $mirrorRoot 'sample.txt') -Encoding UTF8
    Invoke-MirrorGit @('add', 'sample.txt')
    Invoke-MirrorGit @('commit', '-q', '-m', 'init')
}
finally {
    Pop-Location
}

$failures = New-Object System.Collections.Generic.List[string]
$previousPath = $env:PATH
$previousMode = $env:FAKE_DOTNET_MODE
$previousStateDir = $env:FAKE_DOTNET_STATE_DIR
$previousStopPath = $env:FAKE_STOP_PATH
$previousOutDir = $env:FAKE_OUT_DIR

function Invoke-MirrorRunner {
    param(
        [string]$CaseName,
        [string]$Mode,
        [string[]]$ExtraArgs
    )

    $outRel = ".artifacts\case-$CaseName"
    $outFull = Join-Path $mirrorRoot $outRel
    $stateDir = Join-Path $mirrorRoot ".artifacts\state-$CaseName"
    New-Item -ItemType Directory -Path $stateDir | Out-Null

    $env:PATH = "$mirrorBin;$previousPath"
    $env:FAKE_DOTNET_MODE = $Mode
    $env:FAKE_DOTNET_STATE_DIR = $stateDir
    $env:FAKE_STOP_PATH = $mirrorStopFile
    $env:FAKE_OUT_DIR = $outFull

    $psArgs = @(
        '-NoProfile',
        '-NonInteractive',
        '-File', $mirrorRunner,
        '-OutDir', $outRel
    ) + ($ExtraArgs | ForEach-Object { $_ -replace '"', '\"' })

    $sw = [System.Diagnostics.Stopwatch]::StartNew()
    $prevEap = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    try {
        $output = & powershell.exe @psArgs 2>&1
        $exitCode = $LASTEXITCODE
    }
    finally {
        $ErrorActionPreference = $prevEap
        $sw.Stop()
    }

    $summaryPath = Join-Path $outFull 'summary.json'
    $summary = if (Test-Path -LiteralPath $summaryPath -PathType Leaf) {
        Get-Content -LiteralPath $summaryPath -Raw -Encoding UTF8 | ConvertFrom-Json
    }
    else { $null }

    return [pscustomobject]@{
        ExitCode   = $exitCode
        ElapsedSec = $sw.Elapsed.TotalSeconds
        Output     = ($output -join "`n")
        OutDir     = $outFull
        StateDir   = $stateDir
        Summary    = $summary
    }
}

function Assert-PidsDead {
    param([string]$PidFile, [string]$CaseName)
    if (-not (Test-Path -LiteralPath $PidFile -PathType Leaf)) {
        $failures.Add("${CaseName}: missing pid file $PidFile")
        return
    }
    $pids = (Get-Content -LiteralPath $PidFile -Raw).Trim().Split(',') | ForEach-Object { [int]$_ }
    Start-Sleep -Milliseconds 300
    foreach ($pidVal in $pids) {
        $alive = Get-Process -Id $pidVal -ErrorAction SilentlyContinue
        if ($null -ne $alive) {
            # Synthetic sleepers expire on their own; never kill a possibly recycled PID.
            $failures.Add("${CaseName}: leaked owned PID $pidVal")
        }
    }
}

try {
    # 1. Valid TRX success across both focused projects + concurrent full, preserving spaces, quotes, and pipes in filter.
    $complexFilter = 'FullyQualifiedName~Alpha Beta|FullyQualifiedName~Gamma"Delta"'
    $r1 = Invoke-MirrorRunner -CaseName 'valid-trx' -Mode 'pass' -ExtraArgs @(
        '-Phase', 'final',
        '-FocusedProject', 'both',
        '-FocusedFilter', $complexFilter
    )
    $inv1 = @(Get-Content -LiteralPath (Join-Path $r1.StateDir 'invocations.log') -Encoding UTF8)
    $ok1 = ($r1.ExitCode -eq 0) -and ($null -ne $r1.Summary) -and $r1.Summary.all_passed -and $r1.Summary.tests_final_candidate `
        -and (@($r1.Summary.tests).Count -eq 4) `
        -and (@($r1.Summary.tests | Where-Object { $_.passed }).Count -eq 4) `
        -and ($inv1 -contains "focused-test-app|$complexFilter") `
        -and ($inv1 -contains "focused-test-infra|$complexFilter")
    if (-not $ok1) { $failures.Add("valid-trx: exit=$($r1.ExitCode) all_passed=$($r1.Summary.all_passed) inv=$($inv1 -join ';')") }

    # 2. Malformed, missing, failed, and nonzero-with-valid-TRX negatives (both projects independently validated).
    foreach ($neg in @('malformed-trx', 'missing-trx', 'failed-trx', 'nonzero-with-valid-trx')) {
        $rn = Invoke-MirrorRunner -CaseName $neg -Mode $neg -ExtraArgs @(
            '-Phase', 'final',
            '-SkipFull',
            '-FocusedProject', 'both',
            '-FocusedFilter', 'FullyQualifiedName~Neg'
        )
        $okN = ($rn.ExitCode -ne 0) -and ($null -ne $rn.Summary) -and (-not $rn.Summary.all_passed) -and (-not $rn.Summary.tests_final_candidate)
        if (-not $okN) { $failures.Add("${neg}: exit=$($rn.ExitCode) all_passed=$($rn.Summary.all_passed)") }
    }

    # 3. Partial concurrent failure (app valid TRX, infra failed) -> nonzero, all_passed=false, tests_final_candidate=false.
    $rPart = Invoke-MirrorRunner -CaseName 'partial-concurrent' -Mode 'partial-concurrent-fail' -ExtraArgs @(
        '-Phase', 'final'
    )
    $okPart = ($rPart.ExitCode -ne 0) -and ($null -ne $rPart.Summary) -and (-not $rPart.Summary.all_passed) -and (-not $rPart.Summary.tests_final_candidate) `
        -and (@($rPart.Summary.tests).Count -eq 2) `
        -and (@($rPart.Summary.tests | Where-Object { $_.name -eq 'app' -and $_.passed }).Count -eq 1) `
        -and (@($rPart.Summary.tests | Where-Object { $_.name -eq 'infra' -and (-not $_.passed) }).Count -eq 1)
    if (-not $okPart) { $failures.Add("partial-concurrent: exit=$($rPart.ExitCode) all_passed=$($rPart.Summary.all_passed)") }

    # 4. Signal mirror STOP during slow focused-app worker: terminates owned tree, no focused-infra launched.
    if (Test-Path -LiteralPath $mirrorStopFile) { Remove-Item -LiteralPath $mirrorStopFile -Force }
    $rStop = Invoke-MirrorRunner -CaseName 'stop-during-worker' -Mode 'stop-during-focused-app' -ExtraArgs @(
        '-Phase', 'final',
        '-SkipFull',
        '-FocusedProject', 'both',
        '-FocusedFilter', 'FullyQualifiedName~SlowStop',
        '-StepTimeoutSeconds', '15',
        '-PollIntervalMs', '100'
    )
    $invStop = if (Test-Path -LiteralPath (Join-Path $rStop.StateDir 'invocations.log')) {
        @(Get-Content -LiteralPath (Join-Path $rStop.StateDir 'invocations.log') -Encoding UTF8)
    } else { @() }
    Assert-PidsDead -PidFile (Join-Path $rStop.StateDir 'owned-pids.txt') -CaseName 'stop-during-worker'
    $okStop = ($rStop.ExitCode -ne 0) -and ($rStop.ElapsedSec -lt 10) `
        -and ($null -ne $rStop.Summary) -and (-not $rStop.Summary.all_passed) -and (-not $rStop.Summary.tests_final_candidate) `
        -and ($invStop -notcontains 'focused-test-infra|FullyQualifiedName~SlowStop')
    if (-not $okStop) { $failures.Add("stop-during-worker: exit=$($rStop.ExitCode) elapsed=$($rStop.ElapsedSec) inv=$($invStop -join ';')") }
    if (Test-Path -LiteralPath $mirrorStopFile) { Remove-Item -LiteralPath $mirrorStopFile -Force }

    # 5. Hang one concurrent worker (infra) with short timeout: bounded teardown, no leaked owned PIDs, failed summary.
    $rHang = Invoke-MirrorRunner -CaseName 'timeout-concurrent' -Mode 'hang-infra' -ExtraArgs @(
        '-Phase', 'final',
        '-StepTimeoutSeconds', '2',
        '-PollIntervalMs', '100'
    )
    Assert-PidsDead -PidFile (Join-Path $rHang.StateDir 'hang-pids.txt') -CaseName 'timeout-concurrent'
    $okHang = ($rHang.ExitCode -ne 0) -and ($rHang.ElapsedSec -lt 12) `
        -and ($null -ne $rHang.Summary) -and (-not $rHang.Summary.all_passed) -and (-not $rHang.Summary.tests_final_candidate) `
        -and (Test-Path -LiteralPath (Join-Path $rHang.OutDir 'app.log')) `
        -and (Test-Path -LiteralPath (Join-Path $rHang.OutDir 'infra.log'))
    if (-not $okHang) { $failures.Add("timeout-concurrent: exit=$($rHang.ExitCode) elapsed=$($rHang.ElapsedSec)") }

    # 6. Exceptional infra launch failure (infra.log is a directory): sleeping app + grandchild must NOT survive.
    $rLaunchFail = Invoke-MirrorRunner -CaseName 'infra-launch-throws' -Mode 'infra-launch-throws' -ExtraArgs @(
        '-Phase', 'final',
        '-StepTimeoutSeconds', '15',
        '-PollIntervalMs', '100'
    )
    Assert-PidsDead -PidFile (Join-Path $rLaunchFail.StateDir 'app-launch-fail-pids.txt') -CaseName 'infra-launch-throws'
    $okLaunchFail = ($rLaunchFail.ExitCode -ne 0) -and ($rLaunchFail.ElapsedSec -lt 10) `
        -and ($null -ne $rLaunchFail.Summary) -and (-not $rLaunchFail.Summary.all_passed) -and (-not $rLaunchFail.Summary.tests_final_candidate)
    if (-not $okLaunchFail) { $failures.Add("infra-launch-throws: exit=$($rLaunchFail.ExitCode) elapsed=$($rLaunchFail.ElapsedSec)") }

    # 7. Staged-only whitespace error in isolated mirror git repo fails diff-check-staged before build.
    Push-Location -LiteralPath $mirrorRoot
    try {
        'trailing spaces   ' | Set-Content -LiteralPath (Join-Path $mirrorRoot 'sample.txt') -Encoding UTF8
        Invoke-MirrorGit @('add', 'sample.txt')
    }
    finally {
        Pop-Location
    }
    $rStaged = Invoke-MirrorRunner -CaseName 'staged-whitespace' -Mode 'pass' -ExtraArgs @(
        '-Phase', 'final',
        '-SkipFull',
        '-FocusedFilter', 'FullyQualifiedName~NeverRun'
    )
    $invStaged = if (Test-Path -LiteralPath (Join-Path $rStaged.StateDir 'invocations.log')) {
        @(Get-Content -LiteralPath (Join-Path $rStaged.StateDir 'invocations.log') -Encoding UTF8)
    } else { @() }
    $okStaged = ($rStaged.ExitCode -ne 0) -and ($null -ne $rStaged.Summary) -and (-not $rStaged.Summary.all_passed) `
        -and (-not $rStaged.Summary.tests_final_candidate) -and (@($invStaged).Count -eq 0)
    if (-not $okStaged) { $failures.Add("staged-whitespace: exit=$($rStaged.ExitCode) inv=$($invStaged -join ';')") }

    # 8. Pre-existing mirror STOP before run: exits nonzero immediately with 0 steps started.
    Set-Content -LiteralPath $mirrorStopFile -Value 'pre-run stop' -Encoding UTF8
    $rPreStop = Invoke-MirrorRunner -CaseName 'stop-before-run' -Mode 'pass' -ExtraArgs @(
        '-Phase', 'final',
        '-SkipFull',
        '-FocusedFilter', 'FullyQualifiedName~NeverRun'
    )
    $okPreStop = ($rPreStop.ExitCode -ne 0) -and ($null -ne $rPreStop.Summary) -and $rPreStop.Summary.stopped `
        -and (-not $rPreStop.Summary.all_passed) -and (-not $rPreStop.Summary.tests_final_candidate) `
        -and (@($rPreStop.Summary.steps).Count -eq 0)
    if (-not $okPreStop) { $failures.Add("stop-before-run: exit=$($rPreStop.ExitCode) steps=$(@($rPreStop.Summary.steps).Count)") }
    Remove-Item -LiteralPath $mirrorStopFile -Force
}
finally {
    $env:PATH = $previousPath
    $env:FAKE_DOTNET_MODE = $previousMode
    $env:FAKE_DOTNET_STATE_DIR = $previousStateDir
    $env:FAKE_STOP_PATH = $previousStopPath
    $env:FAKE_OUT_DIR = $previousOutDir
    foreach ($envName in $gitEnvNames) {
        [Environment]::SetEnvironmentVariable($envName, $savedGitEnv[$envName], 'Process')
    }
    if (Test-Path -LiteralPath $mirrorStopFile) { Remove-Item -LiteralPath $mirrorStopFile -Force -ErrorAction SilentlyContinue }
    # Clean up isolated mirror so no stray repo/git artifacts linger.
    if (Test-Path -LiteralPath $mirrorRoot) { Remove-Item -LiteralPath $mirrorRoot -Recurse -Force -ErrorAction SilentlyContinue }
}

if ($failures.Count -gt 0) {
    throw "Failed synthetic process checks: $($failures -join ' | ')"
}

Write-Output 'Passed: 10 synthetic process/mirror checks'
