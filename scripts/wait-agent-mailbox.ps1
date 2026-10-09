param(
    [Parameter(Mandatory = $true)][string]$Worktree,
    [Parameter(Mandatory = $true)][string]$SessionId,
    [Parameter(Mandatory = $true)][ValidateSet('Codex', 'Gemini')][string]$Role,
    [Parameter(Mandatory = $true)][ValidateRange(0, [long]::MaxValue)][long]$AfterSequence,
    [string]$TaskId,
    [string]$PreviousTaskId,
    [ValidateRange(1, 50)][int]$PollIntervalSeconds = 10,
    [ValidateRange(1, 3600)][int]$TimeoutSeconds = 3600
)

$ErrorActionPreference = 'Stop'
$timer = [Diagnostics.Stopwatch]::StartNew()
$started = [DateTimeOffset]::UtcNow
$watchId = [Guid]::NewGuid().ToString('N')
$utf8 = [Text.UTF8Encoding]::new($false)
$event = 'ERROR'
$exitCode = 1
$reason = $null
$observed = $null
$heartbeatPath = $null
$lastChecked = $null
$root = $null
$lastSequence = $AfterSequence
$Role = $(if ($Role -ieq 'Codex') { 'Codex' } else { 'Gemini' })

function Read-ControlJson([string]$Path) {
    for ($attempt = 0; $attempt -lt 2; $attempt++) {
        try {
            $value = Get-Content -LiteralPath $Path -Raw -Encoding UTF8 | ConvertFrom-Json -ErrorAction Stop
            if ($null -eq $value) { throw 'EmptyControl' }
            return $value
        }
        catch {
            if ($attempt -eq 1) { throw 'UnreadableControl' }
            Start-Sleep -Milliseconds 100
        }
    }
}

function Test-SamePath([string]$Left, [string]$Right) {
    if (-not [IO.Path]::IsPathRooted($Left) -or -not [IO.Path]::IsPathRooted($Right)) { return $false }
    $leftFull = [IO.Path]::GetFullPath($Left).TrimEnd([char[]]@('\', '/'))
    $rightFull = [IO.Path]::GetFullPath($Right).TrimEnd([char[]]@('\', '/'))
    return [string]::Equals($leftFull, $rightFull, [StringComparison]::OrdinalIgnoreCase)
}

function Write-Heartbeat([bool]$Active) {
    if ($null -eq $heartbeatPath) { return }
    $body = [ordered]@{
        watch_id = $watchId; pid = $PID; worktree = $root; session_id = $SessionId; role = $Role
        task_id = $TaskId; previous_task_id = $PreviousTaskId; after_sequence = $AfterSequence
        started_at_utc = $started.ToString('o'); last_checked_at_utc = $lastChecked
        updated_at_utc = [DateTimeOffset]::UtcNow.ToString('o')
        deadline_at_utc = $started.AddSeconds($TimeoutSeconds).ToString('o')
        poll_interval_seconds = $PollIntervalSeconds; active = $Active
        observed_state = $observed.state; observed_sequence = $observed.sequence
        event = $(if ($Active) { 'WAITING' } else { $event })
    }
    $temp = Join-Path ([IO.Path]::GetDirectoryName($heartbeatPath)) ([Guid]::NewGuid().ToString('N') + '.tmp')
    $backup = $temp + '.bak'
    try {
        [IO.File]::WriteAllText($temp, ($body | ConvertTo-Json -Depth 4 -Compress), $utf8)
        if ([IO.File]::Exists($heartbeatPath)) { [IO.File]::Replace($temp, $heartbeatPath, $backup) }
        else { [IO.File]::Move($temp, $heartbeatPath) }
    }
    finally {
        foreach ($ownedFile in @($temp, $backup)) {
            if ([IO.File]::Exists($ownedFile)) { [IO.File]::Delete($ownedFile) }
        }
    }
}

try {
    if (-not [IO.Path]::IsPathRooted($Worktree) -or -not [IO.Directory]::Exists($Worktree)) { throw 'InvalidWorktree' }
    $root = [IO.Path]::GetFullPath($Worktree)
    $control = Join-Path $root '.agent-exchange'
    if (-not [IO.Directory]::Exists($control)) { throw 'MissingExchange' }
    if ([string]::IsNullOrWhiteSpace($SessionId)) { throw 'InvalidSessionId' }
    if ($Role -ceq 'Codex' -and [string]::IsNullOrWhiteSpace($TaskId)) { throw 'MissingTaskId' }
    if ($Role -ceq 'Gemini' -and [string]::IsNullOrWhiteSpace($PreviousTaskId)) { throw 'MissingPreviousTaskId' }
    $watchers = Join-Path $control 'watchers'
    [IO.Directory]::CreateDirectory($watchers) | Out-Null
    $heartbeatPath = Join-Path $watchers ($Role.ToLowerInvariant() + '-' + $PID + '-' + $watchId + '.json')
    $mailboxPath = Join-Path $control 'mailbox.json'

    while ($true) {
        $lastChecked = [DateTimeOffset]::UtcNow.ToString('o')
        if ([IO.File]::Exists((Join-Path $control 'STOP'))) { $event = 'STOP'; $exitCode = 3; break }
        $session = Read-ControlJson (Join-Path $control 'session.json')
        if ($session.policy_version -ne 2 -or $session.session_id -cne $SessionId -or $session.executor -cne 'antigravity' -or $session.transport -cne 'file') { throw 'UnexpectedSession' }
        if ([IO.File]::Exists($mailboxPath)) {
            $observed = Read-ControlJson $mailboxPath
            if ($observed.protocol_version -ne 1) { throw 'UnsupportedProtocol' }
            if (($observed.sequence -isnot [int] -and $observed.sequence -isnot [long]) -or $observed.sequence -lt $lastSequence) { throw 'InvalidSequence' }
            $lastSequence = $observed.sequence
            if (-not (Test-SamePath $observed.worktree $root)) { throw 'UnexpectedWorktree' }
            if ([string]::IsNullOrWhiteSpace($observed.task_id)) { throw 'MissingMailboxTaskId' }
            if (@('READY', 'RUNNING', 'RESULT', 'REVIEWING', 'BLOCKED', 'PAUSED', 'DONE') -cnotcontains $observed.state) { throw 'UnknownState' }
            if (@('Codex', 'Gemini', 'User') -cnotcontains $observed.recipient -or @('Codex', 'Gemini', 'User') -cnotcontains $observed.sender) { throw 'UnknownRole' }
            if ($Role -ceq 'Codex' -and $observed.task_id -cne $TaskId) { throw 'UnexpectedTask' }
            if (@('PAUSED', 'BLOCKED', 'DONE') -ccontains $observed.state) { $event = $observed.state; $exitCode = 4; break }
            if ($observed.sequence -gt $AfterSequence) {
                if ($Role -ceq 'Codex' -and $observed.state -ceq 'RESULT') {
                    if ($observed.sender -cne 'Gemini' -or $observed.recipient -cne 'Codex') { throw 'UnexpectedResultRole' }
                    if ($observed.result.commands_stopped -isnot [bool] -or $observed.result.commands_stopped -ne $true) { throw 'CommandsNotStopped' }
                    if (@('completed', 'incomplete', 'blocked') -cnotcontains $observed.result.outcome) { throw 'InvalidOutcome' }
                    if (-not (Test-SamePath $observed.report_path $observed.result.report_path)) { throw 'UnexpectedReportPath' }
                    $event = 'RESULT'; $exitCode = 0; break
                }
                if ($Role -ceq 'Gemini' -and $observed.state -ceq 'READY') {
                    if ($observed.sender -cne 'Codex' -or $observed.recipient -cne 'Gemini') { throw 'UnexpectedReadyRole' }
                    if ($observed.task_id -ceq $PreviousTaskId) { throw 'ReusedTaskId' }
                    $event = 'READY'; $exitCode = 0; break
                }
            }
        }
        $remainingMilliseconds = ($TimeoutSeconds * 1000) - $timer.Elapsed.TotalMilliseconds
        if ($remainingMilliseconds -le 0) { $event = 'TIMEOUT'; $exitCode = 2; break }
        Write-Heartbeat $true
        Start-Sleep -Milliseconds ([int][math]::Ceiling([math]::Min($PollIntervalSeconds * 1000, $remainingMilliseconds)))
    }
}
catch {
    $event = 'ERROR'; $exitCode = 1
    $knownReasons = @('InvalidWorktree', 'MissingExchange', 'InvalidSessionId', 'MissingTaskId', 'MissingPreviousTaskId',
        'UnreadableControl', 'UnexpectedSession', 'UnsupportedProtocol', 'InvalidSequence', 'UnexpectedWorktree',
        'MissingMailboxTaskId', 'UnknownState', 'UnknownRole', 'UnexpectedTask', 'UnexpectedResultRole',
        'CommandsNotStopped', 'InvalidOutcome', 'UnexpectedReportPath', 'UnexpectedReadyRole', 'ReusedTaskId')
    $reason = $(if ($knownReasons -ccontains $_.Exception.Message) { $_.Exception.Message } else { 'ControlOrHeartbeatIoFailure' })
}
finally {
    try { Write-Heartbeat $false }
    catch { $event = 'ERROR'; $exitCode = 1; $reason = 'HeartbeatWriteFailure' }
    $timer.Stop()
}

[ordered]@{
    event = $event; reason = $reason; session_id = $SessionId; worktree = $root
    task_id = $observed.task_id; sequence = $observed.sequence; state = $observed.state; recipient = $observed.recipient
    report_path = $(if ($event -ceq 'RESULT') { $observed.result.report_path } else { $null })
    outcome = $(if ($event -ceq 'RESULT') { $observed.result.outcome } else { $null })
    commands_stopped = $(if ($event -ceq 'RESULT') { $true } else { $null })
    heartbeat_path = $heartbeatPath; poll_interval_seconds = $PollIntervalSeconds
    elapsed_seconds = [math]::Round($timer.Elapsed.TotalSeconds, 3)
} | ConvertTo-Json -Depth 4 -Compress
exit $exitCode
