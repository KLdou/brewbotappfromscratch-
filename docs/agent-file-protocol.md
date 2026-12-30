# File Exchange Between Existing Codex and Antigravity/Gemini IDE Sessions

Used with [collaboration policy](agent-collaboration.md), [AGENTS.md](../AGENTS.md), and
[GEMINI.md](../GEMINI.md). To start the monitor, [Scripted wait](#scripted-wait) (commands and exit
codes) is sufficient. Adapted from the old BrewBotApp protocol; old mailboxes, task IDs, retry
state, and migration contracts are not carried over.

## Scope and activation

Workspace root: `D:\Projects\brewbotappfromscratch`, ordinary feature branch in the primary
checkout. Per [decision 2026-10-11](decisions/2026-10-11-primary-checkout-workflow.md), do not
create linked worktrees without a new explicit user request. The `worktree` field and `-Worktree`
argument mean the agreed checkout root, including the primary folder; their names do not require
a linked worktree. All transport files live here. Never use the old project's mailbox.

File mode requires explicit user activation in both existing IDE sessions and selecting
Antigravity for the working session. Codex cannot enable or wake another IDE turn by writing a
file. Use one Codex session and one Gemini session; agent CLI/API/UI automation and launchers are
prohibited.

Paths relative to the agreed root:

| Path | Purpose |
| --- | --- |
| `.agent-exchange/session.json` | Explicit working-session choice and ID per collaboration policy; edited only by Codex |
| `.agent-exchange/mailbox.json` | Current task/result, UTF-8 JSON |
| `.agent-exchange/STOP` | Existence means stop |
| `.agent-exchange/writer.lock` | Short exclusive lock for atomic control writes |
| `.agent-exchange/watchers/*.json` | Unique monitor heartbeat records; not source ownership |
| `docs/superpowers/plans/` | Codex plans |
| `docs/superpowers/reports/` | Reports; raw evidence separately in ignored `.artifacts/` |

`.agent-exchange/` is already gitignored. Documentation does not create a live mailbox. If no
mailbox exists, Codex creates it only upon activation with a prepared authorized task. Until then
Gemini waits; a missing file never authorizes self-selecting a task.

## Mailbox record

| Field | Rule |
| --- | --- |
| `protocol_version` | 1; unknown version requires a user decision |
| `sequence` | Integer, +1 on every published state change; initial `READY` = 1 |
| `task_id` | Unique ID; corrections use a new ID; accepted IDs are never reused |
| `state` | `READY` / `RUNNING` / `RESULT` / `REVIEWING` / `BLOCKED` / `PAUSED` / `DONE` |
| `sender`, `recipient` | `Codex` / `Gemini` / `User`; recipient determines the next actor |
| `worktree` | Exact agreed absolute path of the new project |
| `plan_path`, `task`, `report_path` | Absolute paths of current plan/report and exact step |
| `prompt` | Full bounded assignment; preserved until acceptance finishes |
| `result` | `null` until handoff; then `outcome`, `message`, `report_path`, `commands_stopped`, `tests_final` |
| `review` | `null` or Codex evidence/reasons, acceptance, and commit hash after commit |
| `resume_state` | `null` or prior phase when `PAUSED`/`BLOCKED` |
| `reason` | `null` or persisted pause/blocker reason |
| `correction_round` | `0` for initial, then `1..3` within one task family |
| `poll_interval_seconds` | `10` for new assignments; file-read interval, not model invocation |
| `updated_at_utc` | Actual UTC time of last publication, ISO 8601 |

For `result`: `outcome` = `completed` / `incomplete` / `blocked`; `commands_stopped` = `true` only
after all task commands/writes actually stopped. `report_path` matches the assigned path exactly.
Gemini sets `result.tests_final` to JSON `true` only for successful tests on unchanged final
inputs; otherwise `false`. Codex reads the actual mailbox result, not just the monitor summary.
Missing (older senders) or non-Boolean values do not enable
[reuse of verified results](agent-rules/verification.md#gemini-final-test-handoff).
In PowerShell check `$result.tests_final -is [bool] -and $result.tests_final` after checking
that the field exists; casting a nonempty string such as `"false"` to Boolean is unsafe.
Reports state incomplete results honestly; `RESULT` is not acceptance. Credentials, connection
strings, and tokens are prohibited.

Validate JSON, version, exact `worktree`, `task_id`, `sequence`, `state`, recipient, and required
fields before acting. On corruption, re-read once after a brief wait, then report the problem
without overwriting. Never "fix" an unknown state by resetting `READY`. A fresh task requires a
confirmed `antigravity/file` choice for the current working session; an already `RUNNING` task
keeps its previous writer until stopped and reconciled per collaboration policy.

## States and single writer

| State | Action | Next state |
| --- | --- | --- |
| `READY`, Gemini | Claim exact ID/sequence under lock before first edit | `RUNNING`, Gemini |
| `READY`, Gemini | Codex withdraws an [unclaimed assignment](#unclaimed-assignment) after 5 minutes under lock | `PAUSED`, User (file assignment only) |
| `RUNNING`, Gemini | Execute task, save report, stop all task commands/writes | `RESULT`, Codex |
| `RESULT`, Codex | Claim fresh result before reading diff/report | `REVIEWING`, Codex |
| `REVIEWING`, Codex | Independent acceptance, gates, cleanup, and commit | Immediately prepare and publish next task's `READY` in the active workstream |
| `REVIEWING`, Codex | Material gap: record evidence in report/plan, one follow-up, round +1 | Correction `READY` with new ID |
| `REVIEWING`, Codex | Authorized scope of active workstream is exhausted | `DONE` |
| `RUNNING`/`REVIEWING` | Real blocker/decision: stop commands, save `reason`/`resume_state` | `BLOCKED`, User |
| Any | `STOP` or user stop: safely stop commands, save progress | `PAUSED`, User |
| `PAUSED`/`BLOCKED`/`DONE` | Only explicit user resume/decision/new scope | Preserved valid phase |

During `RUNNING`, only Gemini writes task files. Codex tracks state only via transport/control
files. While the monitor runs, Codex drafts the next plan from accepted commits per
[collaboration policy](agent-collaboration.md). Record disjoint paths and owners upfront. Keep
drafts in ignored `.artifacts/`. A draft is never published to the mailbox and does not authorize
starting the next implementation. During `RESULT`/`REVIEWING`, Gemini does not edit
implementation; only Codex inspects or fixes it. The lock guards mailbox publication; state
determines long-lived source ownership. During `READY`, Gemini may not edit until a successful
claim. `READY -> RUNNING` happens before the first task-file edit, not afterward. Before
`RUNNING -> RESULT`, both the report and stopping all task commands/writes are mandatory. Failed
gates do not block `RESULT`: record `incomplete`/`blocked`, unmet criteria, and cleanup failures
instead of claiming `completed`, so Codex can decide from facts. User-authorized parallel Codex
work on disjoint tooling/docs does not change ownership of the active task. Before Gemini stops,
never touch `HEAD`, the live assignment, or run build/review on partial implementation.

Corrections preserve `review` and prior evidence in the report/plan, clear `result`, and increment
`correction_round`. Stop before round 4 and ask the user. A new accepted task family starts at `0`.
Do not carry over legacy round 3 from the old project's migration protocol.

Codex commits only in `REVIEWING` after gates and before the next `READY`. Stage only reviewed
files, excluding transport, secrets, and temporary evidence. After acceptance, Codex records commit
hash and scope in the acceptance report or exchange archive under `writer.lock`. Codex immediately
reconciles any drafted plan with the accepted commit and checks `ExternalReview/` per the
[auto-continuation policy](agent-collaboration.md#automatic-continuation-to-the-next-task), while
the mailbox stays in `REVIEWING` and Gemini's monitor keeps waiting. Even if no task was
pre-drafted, Codex picks and prepares the next bounded step in the active workstream. Then publish
`READY` with a new `task_id` and incremented `sequence` in the same session and resume scripted
wait. No extra user prompt or intervening `DONE` is needed between tasks. Gemini never commits.
After explicit user final acceptance of a feature, Codex may merge its verified changes into the
primary branch (`main`, "master") without separate merge permission; unaccepted work is excluded.
Push/publication requires separate user authorization.

## Atomic publication

1. Check `STOP` before claiming, editing task files, or publishing. When `STOP` exists, only safe
   shutdown and recording `PAUSED` are allowed; never publish a new assignment or report success
   instead of pausing.
2. Create `writer.lock` via exclusive create (`FileMode.CreateNew`). If present, wait without
   deleting another writer's lock. Record owner/session for diagnostics, no secrets.
3. Under the lock, re-read the record, compare expected ID/state/sequence, and re-check `STOP`.
   Any mismatch aborts publication. Before initial mailbox creation, verify it does not exist and
   `session.json` is valid. Never reset an existing mailbox.
4. Write the full JSON to a unique temp file in the same directory. For an existing mailbox, use
   `System.IO.File.Replace`; in Windows PowerShell pass a unique backup path in the same folder,
   not `$null` (which may coerce to an empty string). For initial creation, atomically move your
   temp file to the missing target without overwrite. Increment `sequence` and write actual UTC.
5. In `finally`, delete only your own temp/backup and your own lock. Never truncate the mailbox in
   place. Never hold the lock across execution or waiting.
6. Report any lock left after a crash to the user. Removal is allowed only after confirming prior
   sessions ended; lock age alone does not prove it.

## Waiting, STOP, and recovery

### Unclaimed assignment

If Antigravity has not claimed a new file assignment (including a correction) **5 minutes
after Codex published `READY`**, assume a likely quota limit, not a confirmed outage.
The user authorizes continuing with native Codex subagents without another question.

1. For the first Codex wait use `-TimeoutSeconds 300` on immediate publication. After a
   delay or restart, use only the remaining seconds (round up) from the original
   `updated_at_utc`; if already due, check immediately. Do not restart the five-minute clock.
2. At the deadline take `writer.lock`. Recheck `STOP`, session, worktree, exact published
   task ID, sequence, timestamp, recipient Gemini and state. Only withdraw the unchanged
   `READY` if at least 300 seconds have elapsed. If Gemini claimed first, follow the actual
   state: resume normal waits for `RUNNING` or review `RESULT`. Never infer a stopped
   writer from elapsed time, a stale heartbeat or a monitor timeout.
3. Under the lock atomically publish `PAUSED` for the file assignment (next sequence,
   `resume_state=READY`, reason: unclaimed after five minutes, superseded by native handoff).
   This invalidates late claims. Record `native/native` in the session before dispatch.
   Announce the switch, check the live model list and continue under a fresh task ID using
   [AGENTS.md](../AGENTS.md#native-codex-executor-pair-mode-only), preserving scope, evidence
   and correction count. Never reopen the superseded assignment. No automatic switch back.

### Scripted wait

After publishing `READY` (Codex) or `RESULT` (Gemini), the active agent launches the shared
[scripts/wait-agent-mailbox.ps1](../scripts/wait-agent-mailbox.ps1). A normal PowerShell 5.1+
process polls: immediately first, then every **10 seconds** by default. No separate LLM watcher is
needed. The script never invokes models/SQL/agent CLIs and never reads task source, reports, or
credentials. It does not modify mailbox/session, take `writer.lock`, or claim tasks.

Draft the next plan in short stages, checking events on the running monitor handle between stages
and checking `STOP` before writes. Never start a second monitor. On an event, pause drafting and
apply the exit-code table below: `STOP` halts work, `TIMEOUT` follows the claim deadline, `RESULT`
triggers reconciliation and acceptance. If a correction is needed, send it first; never publish
the next topic draft before accepting and committing the current one.

Example calls from the agreed worktree; take session/task/sequence from **your own successful
publication**, not from re-reading a mailbox that may already have moved:

```powershell
# Codex: exact task just published READY.
powershell -NoProfile -NonInteractive -File scripts/wait-agent-mailbox.ps1 `
    -Worktree $worktree -SessionId $sessionId -Role Codex `
    -TaskId $taskId -AfterSequence $publishedSequence -TimeoutSeconds 300

# Gemini: wait for a different task ID after its own RESULT.
powershell -NoProfile -NonInteractive -File scripts/wait-agent-mailbox.ps1 `
    -Worktree $worktree -SessionId $sessionId -Role Gemini `
    -PreviousTaskId $taskId -AfterSequence $publishedSequence
```

Preserve wait identity/task across `TIMEOUT` windows. Initial `AfterSequence` is your publication
sequence; after `TIMEOUT`, you may raise it to the returned observed sequence, never lowering it or
replacing it from a fresh mailbox read. The script validates session version/ID/executor/transport,
protocol version, absolute worktree, monotonic sequence, task ID, and roles. Codex receives only a
fresh `RESULT` for its task with valid outcome, `commands_stopped=true`, and matching
`report_path`. Gemini receives a fresh `READY` with a different `task_id` in the same session.
Corrupted JSON is re-read once, then `ERROR`; error/control contents are not printed. Stdout emits
one JSON metadata record; prompt/result messages are not copied.

| Exit | Event | Action by primary agent |
| --- | --- | --- |
| 0 | `RESULT` / `READY` | Re-check fresh control under lock and claim `REVIEWING` / `RUNNING`; event alone is not acceptance |
| 2 | `TIMEOUT` | Apply the [unclaimed assignment check](#unclaimed-assignment) for Codex awaiting claim; otherwise immediately repeat the same wait |
| 3 | `STOP` | Safely stop work and follow the `PAUSED` procedure |
| 4 | `PAUSED` / `BLOCKED` / `DONE` | Preserve state; do not auto-select the next task |
| 1 | `ERROR` | Report the limitation/error; do not reset mailbox or switch executors |

Each invocation is capped at `-TimeoutSeconds 3600` (default: 1 hour, range `1..3600`). That is
the single-process wait window, not the poll interval or a mandatory delay.
`-PollIntervalSeconds 10` can be overridden explicitly, but the current user choice is `10`.
Legacy `poll_interval_seconds=180` in an already `RUNNING` assignment does not alter that choice;
update the field on the next authorized publication. Do not modify an active assignment just for
the interval. Next event/`STOP` is detected on the next poll: typically up to 10s plus I/O and
scheduling, not "instant".

Each run writes an atomic heartbeat only to its own unique
`.agent-exchange/watchers/<role>-<pid>-<watch-id>.json`: expectations, PID, timestamps, observed
state/sequence, interval/deadline, active flag, and terminal event. `active=false` means that run
ended; on `TIMEOUT`, follow the exit-code table. A stale heartbeat alone does not prove the executor
stopped and does not authorize removing a lock or taking over a task.

Use the available IDE shell tool with yield/session handle; the returned JSON arrives in the
primary agent's active tool call. Do not cap `yield_time_ms` artificially to 55-60s: in Codex
`exec`/`wait`, pass `yield_time_ms: 600000` (10 minutes, or the host maximum) and loop 30-second
`tools.write_stdin` inside the JS `exec` (V8) loop so one `scripts/wait-agent-mailbox.ps1` process
is not split into dozens of empty API wake-ups. Polling itself makes zero model calls, but every
tool continuation/status wake-up spends tokens for the entire context.

**Wait quota savings (Codex):**
- **Autonomous mode (long `wait`):** run one `scripts/wait-agent-mailbox.ps1` with
  `yield_time_ms: 600000` (10 minutes), **without** intermediate `exec` checks between `wait`
  cycles. If context exceeds ~50k before waiting (or the host forces `yield_time_ms` down to ~60s),
  run `/compact` first or delegate waiting to a minimal empty-context subagent (`wait_agent`).
- **Max savings (0 wait tokens):** when autonomous waiting is unnecessary, after publishing `READY`
  (and drafting the next plan), Codex ends its turn without starting `wait`; `RESULT` is watched
  by running `scripts/wait-agent-mailbox.ps1` externally in the user's terminal.

Never run overlapping monitor processes from one agent; after an interruption, inspect your own
process/session handle first.

This waits inside an **active** IDE turn; it is not a daemon and cannot wake a stopped model. If
the host ends the turn, tools become unavailable, or the IDE requires continuation, report clearly
that monitoring stopped and preserve the mailbox. Waking after completion requires a separately
supported, verified host mechanism; writing a file never guarantees it. Do not end an active work
cycle solely because of `TIMEOUT` or handing off the next step.

Never remove `STOP` without explicit resume. Publishing `PAUSED`/`BLOCKED` saves the prior phase
in `resume_state` and records `reason`. If a pause/blocker is already saved, do not overwrite it
with another pause. On a stop request, Codex never seizes source files from a running Gemini: wait
for confirmed stop; until then, review, edits, and reassignment are forbidden.

On restart, check `STOP`, `session.json`, and `mailbox.json` first. Then refresh changed
instructions in `AGENTS.md`, `GEMINI.md`, this protocol and the applicable
agent rules before acting on the saved state. Do not rely on a prior session's result format.

- `READY`: Gemini claims only with a confirmed choice for the current working session; Codex
  applies the [original five-minute deadline](#unclaimed-assignment).
- `RUNNING`: Codex waits; Gemini resumes the same `task_id` after confirming the prior Gemini
  session ended, reconciling saved steps without blindly re-running them.
- `RESULT`: Codex claims/reviews; Gemini waits.
- `REVIEWING`: Codex resumes the same review after confirming the prior Codex session ended;
  Gemini waits.
- `PAUSED`/`BLOCKED`: preserve the reason; wait for explicit resume and blocker resolution.
- `DONE`: series complete. On new authorized scope, Codex publishes a fresh `READY` with a new
  `task_id` and next `sequence`. If Gemini already ended its IDE turn, start waiting again in the
  existing chat after `READY` is published.

After explicit resume, Codex restores `resume_state` under lock while preserving assignment/result;
Gemini waits for that restoration. If removing `STOP` is required, the resume command must
authorize it explicitly. When switching executors, first confirm the old one stopped, save
review/evidence, and finish or pause its assignment; only then issue a new ID to the new executor.

## Launch commands

In the Codex chat, after choosing Antigravity for the working session:

```text
Enable file mode as Codex in D:\Projects\brewbotappfromscratch.
Read AGENTS.md, GEMINI.md, and docs/agent-rules/handoff.md (plus docs/agent-collaboration.md and docs/agent-file-protocol.md when needed).
Use only this project's .agent-exchange, preserving the current task/status and working-session choice.
On RESULT, review the diff and evidence; reuse verified tests_final=true runs. After acceptance, commit and record the hash.
While implementation/corrections run, draft the next plan from accepted commits while keeping the monitor active.
After acceptance and commit, reconcile the plan, check ExternalReview, and immediately publish the next READY. Do not wait for "continue".
Use DONE when authorized tasks in the current workstream are exhausted. Corrections are capped at 3 rounds.
Use scripts/wait-agent-mailbox.ps1 per the scripted-wait contract. Apply the 5-minute fallback only to unclaimed READY.
Merge only after explicit final user acceptance of the feature per AGENTS.md.
Do not push without separate authorization. If waiting stops, report it explicitly.
```

In the existing Gemini chat in Antigravity:

```text
Enable file mode as Gemini in D:\Projects\brewbotappfromscratch.
Read AGENTS.md and GEMINI.md (plus docs/agent-collaboration.md and docs/agent-file-protocol.md when needed).
Use only this project's .agent-exchange, preserving the current task and status.
On READY, claim exactly the assigned task; on RUNNING, resume it after recovery reconciliation.
Execute only the assigned step, all gates, and a concise report; stop all task commands/writes.
Publish RESULT with the absolute report path and Boolean result.tests_final, then run scripts/wait-agent-mailbox.ps1 per the scripted-wait contract until a fresh READY.
Do not commit or launch agent CLI/API. If the IDE cannot keep waiting, report it explicitly.
```

Stop: `Stop file mode` (`Останови файловый режим`) in both chats or create `STOP`.
Resume in both chats: `Resume file mode; I authorize removing STOP and continuing the saved task`
(`Возобнови файловый режим; разрешаю удалить STOP и продолжить сохранённую задачу`); any saved
blocker must be resolved explicitly. Removing `STOP` alone is not resume. For another worktree,
replace the root in both commands consistently.

## Setup verification

For doc-only changes, verify paths/links, state/role/lock/retry consistency, valid JSON examples,
and `git diff --check`. Never create `READY` for a superseded plan. Do not run the app, DB, or
executor just for doc changes. End-to-end file exchange is verified separately only after a real
task handoff and independent acceptance.
