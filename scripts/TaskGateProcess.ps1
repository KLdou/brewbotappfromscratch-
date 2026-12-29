# Windows PowerShell 5.1+ tracked process runner with STOP polling, finite timeouts,
# exact CommandLineToArgvW quoting, and creation-time-verified owned-process-tree teardown.
Set-StrictMode -Version Latest

if (-not ('TaskGateProcessHandleV2' -as [type])) {
    Add-Type -TypeDefinition @'
using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;

public sealed class TaskGateProcessHandleV2 : IDisposable
{
    private readonly object writeLock = new object();
    private readonly StreamWriter writer;
    private readonly ManualResetEventSlim stdoutDone = new ManualResetEventSlim(false);
    private readonly ManualResetEventSlim stderrDone = new ManualResetEventSlim(false);
    private readonly Stopwatch stopwatch = new Stopwatch();
    private bool disposed;
    private bool processDisposed;

    public string Name { get; private set; }
    public string LogPath { get; private set; }
    public Process Process { get; private set; }
    public int Pid { get; private set; }
    public DateTime StartTimeUtc { get; private set; }
    public double? FinalElapsedSec { get; private set; }

    public TaskGateProcessHandleV2(string name, string fileName, string arguments, string workingDirectory, string logPath)
    {
        this.Name = name;
        this.LogPath = logPath;
        this.writer = new StreamWriter(logPath, append: false, encoding: new UTF8Encoding(false))
        {
            AutoFlush = true
        };

        var psi = new ProcessStartInfo
        {
            FileName = fileName,
            Arguments = arguments,
            WorkingDirectory = workingDirectory,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };

        var proc = new Process { StartInfo = psi, EnableRaisingEvents = false };
        proc.OutputDataReceived += (sender, e) =>
        {
            lock (this.writeLock)
            {
                if (this.disposed) return;
                if (e.Data == null)
                {
                    try { this.stdoutDone.Set(); } catch (ObjectDisposedException) { }
                    return;
                }
                this.writer.WriteLine(e.Data);
            }
        };
        proc.ErrorDataReceived += (sender, e) =>
        {
            lock (this.writeLock)
            {
                if (this.disposed) return;
                if (e.Data == null)
                {
                    try { this.stderrDone.Set(); } catch (ObjectDisposedException) { }
                    return;
                }
                this.writer.WriteLine(e.Data);
            }
        };

        this.stopwatch.Start();
        if (!proc.Start())
        {
            this.stopwatch.Stop();
            this.Dispose();
            throw new InvalidOperationException("Failed to start process: " + fileName);
        }

        this.Process = proc;
        this.Pid = proc.Id;
        try { this.StartTimeUtc = proc.StartTime.ToUniversalTime(); }
        catch { this.StartTimeUtc = DateTime.UtcNow; }

        proc.BeginOutputReadLine();
        proc.BeginErrorReadLine();
    }

    public bool HasExited
    {
        get
        {
            if (this.processDisposed || this.Process == null) return true;
            try
            {
                bool exited = this.Process.HasExited;
                if (exited && !this.FinalElapsedSec.HasValue)
                {
                    this.stopwatch.Stop();
                    this.FinalElapsedSec = Math.Round(this.stopwatch.Elapsed.TotalSeconds, 2);
                }
                return exited;
            }
            catch (ObjectDisposedException)
            {
                return true;
            }
            catch (InvalidOperationException)
            {
                return true;
            }
        }
    }

    public void DisposeProcess()
    {
        if (this.processDisposed) return;
        this.processDisposed = true;
        try { if (this.Process != null) this.Process.Dispose(); } catch { }
    }

    public double GetElapsedSeconds()
    {
        if (this.FinalElapsedSec.HasValue) return this.FinalElapsedSec.Value;
        return Math.Round(this.stopwatch.Elapsed.TotalSeconds, 2);
    }

    public void AppendLogLine(string line)
    {
        lock (this.writeLock)
        {
            if (!this.disposed) this.writer.WriteLine(line);
        }
    }

    public void DrainAndClose(int timeoutMs)
    {
        if (this.disposed) return;
        try
        {
            if (this.Process != null && this.HasExited)
            {
                try { this.Process.WaitForExit(Math.Min(timeoutMs, 1000)); } catch { }
            }
            try { this.stdoutDone.Wait(Math.Min(timeoutMs, 1500)); } catch (ObjectDisposedException) { }
            try { this.stderrDone.Wait(Math.Min(timeoutMs, 1500)); } catch (ObjectDisposedException) { }
        }
        catch { }
        finally
        {
            this.Dispose();
        }
    }

    public void Dispose()
    {
        lock (this.writeLock)
        {
            if (this.disposed) return;
            this.disposed = true;
            if (this.stopwatch.IsRunning)
            {
                this.stopwatch.Stop();
                if (!this.FinalElapsedSec.HasValue)
                {
                    this.FinalElapsedSec = Math.Round(this.stopwatch.Elapsed.TotalSeconds, 2);
                }
            }
            try { this.writer.Flush(); } catch { }
            try { this.writer.Dispose(); } catch { }
            try { this.stdoutDone.Dispose(); } catch { }
            try { this.stderrDone.Dispose(); } catch { }
        }
    }
}
'@
}

function Test-GateStopRequested {
    param([Parameter(Mandatory = $true)][string]$StopFilePath)
    return [bool](Test-Path -LiteralPath $StopFilePath)
}

function Format-WindowsArgument {
    param([AllowEmptyString()][string]$Arg)

    if ($null -eq $Arg -or $Arg.Length -eq 0) {
        return '""'
    }

    if ($Arg -notmatch '[\s"&|<>^;()]') {
        return $Arg
    }

    $sb = New-Object System.Text.StringBuilder
    [void]$sb.Append('"')
    $backslashes = 0
    for ($i = 0; $i -lt $Arg.Length; $i++) {
        $ch = $Arg[$i]
        if ($ch -eq '\') {
            $backslashes++
        }
        elseif ($ch -eq '"') {
            [void]$sb.Append('\', ($backslashes * 2) + 1)
            [void]$sb.Append('"')
            $backslashes = 0
        }
        else {
            if ($backslashes -gt 0) {
                [void]$sb.Append('\', $backslashes)
                $backslashes = 0
            }
            [void]$sb.Append($ch)
        }
    }
    if ($backslashes -gt 0) {
        [void]$sb.Append('\', $backslashes * 2)
    }
    [void]$sb.Append('"')
    return $sb.ToString()
}

function Format-WindowsArgumentList {
    param([string[]]$ArgumentList = @())

    if ($null -eq $ArgumentList -or $ArgumentList.Count -eq 0) {
        return ''
    }

    $formatted = New-Object System.Collections.Generic.List[string]
    foreach ($arg in $ArgumentList) {
        $formatted.Add((Format-WindowsArgument -Arg $arg)) | Out-Null
    }
    return ($formatted -join ' ')
}

function Get-OwnedDescendantEntries {
    param(
        [Parameter(Mandatory = $true)][int]$RootPid,
        [Parameter(Mandatory = $true)][DateTime]$RootStartTimeUtc
    )

    # Map PID -> CreationUtc ONLY for verified descendants whose CreationDate >= parent's CreationDate.
    $ownedCreation = @{}
    $ownedCreation[$RootPid] = $RootStartTimeUtc
    $descendants = New-Object System.Collections.Generic.List[object]

    try {
        $allProcs = @(Get-CimInstance -ClassName Win32_Process -Property ProcessId, ParentProcessId, CreationDate -ErrorAction SilentlyContinue)
        $changed = $true
        while ($changed) {
            $changed = $false
            foreach ($p in $allProcs) {
                if ($null -eq $p.CreationDate) { continue }
                $ppid = [int]$p.ParentProcessId
                $pidVal = [int]$p.ProcessId
                if ($ownedCreation.ContainsKey($ppid) -and -not $ownedCreation.ContainsKey($pidVal)) {
                    $childUtc = ([DateTime]$p.CreationDate).ToUniversalTime()
                    $parentUtc = [DateTime]$ownedCreation[$ppid]
                    # Reject older unrelated processes whose parent happened to have a recycled PID.
                    if ($childUtc -ge $parentUtc.AddSeconds(-1)) {
                        $ownedCreation[$pidVal] = $childUtc
                        $descendants.Add([pscustomobject]@{
                            Pid         = $pidVal
                            CreationUtc = $childUtc
                        }) | Out-Null
                        $changed = $true
                    }
                }
            }
        }
    }
    catch {
        # Best-effort WMI snapshot; root OS Process handle is still terminated directly.
    }

    return @($descendants.ToArray())
}

function Stop-VerifiedProcessEntry {
    param(
        [Parameter(Mandatory = $true)][int]$PidVal,
        [Parameter(Mandatory = $true)][DateTime]$ExpectedCreationUtc
    )

    try {
        $proc = Get-Process -Id $PidVal -ErrorAction SilentlyContinue
        if ($null -eq $proc) { return $true }
        [void]$proc.Handle
        if ($proc.HasExited) { return $true }
        $actualUtc = $proc.StartTime.ToUniversalTime()
        # Never kill a recycled PID whose start time does not match our owned descendant.
        if ([Math]::Abs(($actualUtc - $ExpectedCreationUtc).TotalMilliseconds) -gt 1.0) {
            return $true
        }
        $proc.Kill()
        return $false
    }
    catch {
        return $true
    }
}

function Stop-OwnedProcessTree {
    param(
        [Parameter(Mandatory = $true)][TaskGateProcessHandleV2]$Handle,
        [int]$GraceMs = 3000
    )

    # Snapshot creation-time-verified descendants before killing the root handle.
    $descendants = Get-OwnedDescendantEntries -RootPid $Handle.Pid -RootStartTimeUtc $Handle.StartTimeUtc

    # 1. Kill the owned root Process object directly (OS handle, immune to PID reuse).
    try {
        if ($null -ne $Handle.Process -and -not $Handle.HasExited) {
            $Handle.Process.Kill()
        }
    }
    catch { }

    # 2. Kill creation-time-verified descendants (children first in reverse discovery order).
    for ($i = $descendants.Count - 1; $i -ge 0; $i--) {
        $entry = $descendants[$i]
        [void](Stop-VerifiedProcessEntry -PidVal $entry.Pid -ExpectedCreationUtc $entry.CreationUtc)
    }

    # 3. Bounded wait verifying root handle + verified descendants have exited.
    $sw = [System.Diagnostics.Stopwatch]::StartNew()
    $surviving = @()
    while ($sw.ElapsedMilliseconds -lt $GraceMs) {
        $surviving = @()
        if ($null -ne $Handle.Process -and -not $Handle.HasExited) {
            $surviving += $Handle.Pid
        }
        foreach ($entry in $descendants) {
            try {
                $proc = Get-Process -Id $entry.Pid -ErrorAction SilentlyContinue
                if ($null -ne $proc -and -not $proc.HasExited) {
                    $actualUtc = $proc.StartTime.ToUniversalTime()
                    if ([Math]::Abs(($actualUtc - $entry.CreationUtc).TotalMilliseconds) -le 1.0) {
                        $surviving += $entry.Pid
                    }
                }
            }
            catch { }
        }
        if ($surviving.Count -eq 0) { break }
        Start-Sleep -Milliseconds 100
    }

    return [pscustomobject]@{
        Succeeded     = ($surviving.Count -eq 0)
        SurvivingPids = @($surviving)
    }
}

function Start-TrackedGateProcess {
    param(
        [Parameter(Mandatory = $true)][string]$Name,
        [Parameter(Mandatory = $true)][string]$ExecutablePath,
        [string[]]$ArgumentList = @(),
        [Parameter(Mandatory = $true)][string]$WorkingDirectory,
        [Parameter(Mandatory = $true)][string]$LogPath
    )

    $argsString = Format-WindowsArgumentList -ArgumentList $ArgumentList
    return New-Object TaskGateProcessHandleV2($Name, $ExecutablePath, $argsString, $WorkingDirectory, $LogPath)
}

function Wait-TrackedGateProcesses {
    param(
        [Parameter(Mandatory = $true)][object[]]$Processes,
        [Parameter(Mandatory = $true)][string]$StopFilePath,
        [Parameter(Mandatory = $true)][int]$TimeoutSeconds,
        [int]$PollIntervalMs = 200
    )

    $sw = [System.Diagnostics.Stopwatch]::StartNew()
    $stopped = $false
    $timedOut = $false
    $teardownFailed = $false
    $reason = $null
    $interruptedNames = New-Object System.Collections.Generic.HashSet[string]([StringComparer]::Ordinal)

    try {
        while ($true) {
            $allExited = $true
            foreach ($h in $Processes) {
                if (-not $h.HasExited) {
                    $allExited = $false
                }
            }

            if ($allExited) {
                break
            }

            if (Test-GateStopRequested -StopFilePath $StopFilePath) {
                $stopped = $true
                $reason = "STOP file detected while running: $((@($Processes | ForEach-Object { $_.Name }) -join ', '))"
                break
            }

            if ($sw.Elapsed.TotalSeconds -ge $TimeoutSeconds) {
                $timedOut = $true
                $reason = "Timed out after ${TimeoutSeconds}s while running: $((@($Processes | Where-Object { -not $_.HasExited } | ForEach-Object { $_.Name }) -join ', '))"
                break
            }

            Start-Sleep -Milliseconds $PollIntervalMs
        }
    }
    finally {
        $sw.Stop()
        # Unconditionally stop any still-running owned process (covers STOP, timeout, AND unexpected exceptions).
        foreach ($h in $Processes) {
            if (-not $h.HasExited) {
                [void]$interruptedNames.Add($h.Name)
                $logReason = if ($null -ne $reason) { $reason } else { "Aborted due to exception while waiting on '$($h.Name)'." }
                $h.AppendLogLine("[GATE_INTERRUPTED] $logReason")
                $td = Stop-OwnedProcessTree -Handle $h -GraceMs 3000
                if (-not $td.Succeeded) {
                    $teardownFailed = $true
                    $h.AppendLogLine("[GATE_TEARDOWN_FAILED] Surviving owned PIDs: $($td.SurvivingPids -join ', ')")
                }
            }
            $h.DrainAndClose(2000)
        }
    }

    if ($teardownFailed) {
        $reason = if ($null -ne $reason) { "$reason; owned-process teardown failed." } else { 'Owned-process teardown failed.' }
    }

    $results = @()
    foreach ($h in $Processes) {
        $wasInterrupted = $interruptedNames.Contains($h.Name)
        $code = if ($wasInterrupted) {
            if ($stopped) { 130 } elseif ($timedOut) { 124 } else { 1 }
        }
        else {
            try { [int]$h.Process.ExitCode } catch { 1 }
        }
        $results += [pscustomobject]@{
            Name        = $h.Name
            ExitCode    = $code
            ElapsedSec  = $h.GetElapsedSeconds()
            Interrupted = $wasInterrupted
            LogPath     = $h.LogPath
        }
        try { $h.Process.Dispose() } catch { }
    }

    return [pscustomobject]@{
        Completed      = (-not $stopped -and -not $timedOut -and -not $teardownFailed)
        Stopped        = $stopped
        TimedOut       = $timedOut
        TeardownFailed = $teardownFailed
        Reason         = $reason
        WallElapsedSec = [math]::Round($sw.Elapsed.TotalSeconds, 2)
        Results        = $results
    }
}
