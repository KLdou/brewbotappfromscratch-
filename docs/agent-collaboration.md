# Collaboration Policy for Codex, Antigravity, and Luna

Basis: [user decision 2026-10-08](decisions/2026-10-08-agent-collaboration.md).
These rules apply to **paired** development of `D:\Projects\brewbotappfromscratch` (Codex +
Antigravity/Gemini or Luna), not to solo sessions or AI inside the app. Skip this file in solo
mode. User instructions and higher-priority environment instructions take precedence.

## Roles and working-session selection

Codex approves architecture and plans, defines testable scenarios, invariants and acceptance
criteria (and critical contract RED tests when warranted), assigns exactly one bounded task,
independently accepts the result (including auditing the tests themselves), and commits.
Antigravity/Gemini or Luna executes the task without committing. To balance quota usage,
Antigravity may also receive TDD test/fixture authoring, codebase/Context7 discovery, draft
plans and specs, first-pass code review/audit, and failure diagnosis. Codex may handle small
documentation edits and trivial fixes directly.

Per [decision 2026-10-11](decisions/2026-10-11-primary-checkout-workflow.md), work in the
primary checkout `D:\Projects\brewbotappfromscratch` on ordinary feature branches. Do not create
new linked worktrees without an explicit user request. Luna's isolated context refers to model
context and does not require a separate file copy. All assignments and transport files use the
primary checkout; historical paths of finished tasks remain only as execution evidence.

A working session is one continuous work period: a new chat or returning after a break as a new
period. A calendar-day change alone does not start a new session. Continuation, context
compaction, and correction rounds preserve the session's choice; do not repeat the question before
every task within that session. Restarting the same work period may reuse the saved session ID; a
new chat does not inherit the choice automatically.

At the start of each working session, before assigning implementation, Codex:

1. Reads only local control files, checks `STOP`, and checks any persisted active task.
2. Identifies the working session; the `Europe/Minsk` date is metadata, not an expiry.
3. If there is no explicit choice for this session, asks the user:
   **"В этой сессии работаем с Antigravity (рекомендуется) или Luna внутри Codex?"**
4. Waits for the answer before assigning implementation. Reading requirements and drafting a plan
   are allowed while waiting if no executor is `RUNNING`. Silence is not consent.
5. Saves the choice and a unique `session_id` in ignored `.agent-exchange/session.json`. Reuses
   it throughout the continuous session without re-asking. Explicit phrasing like `"В этой сессии
   Luna"` or `"В этой сессии Antigravity"` already counts as the answer. If a file assignment
   stays `READY` for 5 minutes after publication, follow the user-authorized
   [switch to native Codex subagents](agent-file-protocol.md#unclaimed-assignment).
   For other quota or availability problems, ask the user how to proceed.

`session.json` format (example, not an actual user selection):

```json
{
  "policy_version": 2,
  "session_id": "example-working-session-id",
  "work_date": "2026-10-08",
  "timezone": "Europe/Minsk",
  "executor": "antigravity",
  "transport": "file",
  "selected_by": "user",
  "confirmed_at_utc": "2026-10-08T06:00:00Z"
}
```

Valid executor/transport pairs: `antigravity/file`, `antigravity/manual`, `luna/native`.
Codex records `file` only after explicit activation; choosing Antigravity alone does not enable
file mode. Write the selection atomically under the same short `writer.lock` as the mailbox,
re-checking state first; never overwrite a corrupted file. Never store secrets, transcripts, or
unverified assumptions about executor availability.

In a new working session, ask again even on the same day. A version 1 selection without
`session_id` does not confirm a new session; after the user answers, save version 2. Never reset
or duplicate an active task: no new handoff is allowed before the answer, and an in-progress task
stays with its current executor. When switching executors, first stop the previous one, obtain
confirmation that all commands/writes stopped, reconcile the saved result, and explicitly hand off
the remainder with a new task ID. Elapsed time does not prove a stop.

## Antigravity — preferred external executor

Once Antigravity is selected, use the existing Gemini IDE session. For file mode, the user
activates it in both chats using commands from the [file protocol](agent-file-protocol.md). Codex
delivers assignments and receives results via the local mailbox. Both active IDE agents continue
via the [shared scripted-wait contract](agent-file-protocol.md#scripted-wait): one PowerShell
monitor, no separate model for polling. Except for the unclaimed assignment check above,
`TIMEOUT` continues waiting; a new event returns to the
active tool call. Waking a stopped IDE session requires a separate supported mechanism, not a
Markdown promise. Never run `agy`, `codex exec`, other agent CLIs, agent APIs, UI automation, or
background launchers to wake another agent.

Without file-mode activation, Codex outputs a copy-ready prompt for manual forwarding and waits
for the user to report completion. Do not inspect partial changes while waiting. If Antigravity
is unavailable, report the reason explicitly and ask whether to switch to Luna or wait; never
substitute an executor silently.

### Load balancing toward Antigravity

To avoid burning Codex limits on routine prep and orchestration faster than Antigravity:

1. **Cohesive tasks.** Group logically connected changes (e.g., related models, projections,
   handlers, and data profiles) into one cohesive bounded task instead of a chain of 1-3 class
   micro-steps, unless schema boundaries, risk, or file ownership require splitting.
2. **Executor-authored tests, fixtures, and full TDD cycle.** By default, Codex defines
   behavioral scenarios, invariants, boundary/negative cases, ownership rules, and expected
   results in the plan; Antigravity writes fixtures, scaffolds, and tests, confirms real
   behavioral **RED** (not compile/setup errors), implements to **GREEN**, and records both in the
   report. For critical contracts (or parallel pipelines), Codex may still write and freeze core
   RED tests beforehand; at acceptance, Codex always audits test quality and independence.
3. **Discovery, Context7, and draft plans.** Before finalizing design, Codex may assign
   Antigravity to inspect existing contracts/types/schema, verify via Context7 MCP, and draft a
   plan, ADR, or affected-file list. Final plan approval stays with Codex.
4. **First-pass review, audit, and failure diagnosis.** Codex may assign Antigravity a read-only
   first-pass audit (spec alignment, N+1 queries, DB schema, security, test gaps) and/or direct
   diagnosis and fixes for failing builds/tests within an allowlist without a pre-written
   correction plan. Reserve internal Codex review subagents for high-risk stages (DB schema
   changes, security boundaries, core contracts) or explicit user requests.

## Luna — internal Codex executor

When Luna is selected, Codex uses available native subagent tools. Verify the live schema and
allowed model list of the current tool; model name is `gpt-6-luna`. Per the standing user choice
on 2026-10-14, pass the model explicitly with `reasoning_effort: high` in all subsequent working
sessions unless the user explicitly changes it. Use isolated context `fork_turns: none` where
supported. If the tool cannot set this or the model is unavailable, report the limitation and ask
the user. Never change global Codex settings or launch an agent CLI.

The prompt carries all needed context: new project, exact task ID, plan/step, docs,
allowlist/exclusions, gates, and report path. Luna reads `AGENTS.md` and the triggered
`docs/agent-rules/*.md` files. One active executor only; do not spawn extra implementers or
reviewers without separate authorization or applicable rules. Deliver corrections to the existing
agent via native follow-up when available instead of spawning a duplicate executor.

Antigravity mailboxes are not used for Luna. Codex waits for native completion, answers status
requests, and respects host wait-duration limits. Completion confirms all commands/writes stopped
and points to the report; only then does Codex inspect the implementation. Check `STOP` before
handoff, on resume, before new edits, and at completion. On stop, Codex uses the available native
interrupt and verifies the executor stopped; silence does not prove a stop.

After a restart, never assume an old native agent ID is still alive or blindly spawn a replacement.
Check native tool status and evidence that the prior session stopped. If ambiguous, ask the user.
Both transports keep identical gates.

## Library and tool documentation

Per user decision 2026-10-10, Codex, Antigravity, and Luna use Context7 MCP first when library,
framework, SDK, or tool documentation is needed. Resolve the library ID first, then query docs;
compare examples against repo-pinned versions. Record material references in the design/report.
Context7 does not override project contracts or user decisions.

Verify each executor's actually available MCP tools: Context7 availability in Codex does not prove
availability in Antigravity or Luna. If Context7 is unavailable or lacks coverage, state that
limitation and use official primary documentation. Never claim Context7 usage without an actual
call; documentation never substitutes for builds, behavioral tests, or real PostgreSQL checks.

## Plan and assignment template

Before substantial implementation, Codex writes a detailed plan/checklist in the target worktree.
Selecting an executor does not approve design, authorize a superseded plan, or add out-of-scope
work. Any gate change requires updating the plan with a reason.

```text
Open the primary checkout at D:\Projects\brewbotappfromscratch on the exact assigned feature branch.
Execute only <task ID / step> from <absolute current plan path>.
Read AGENTS.md and <triggered docs/agent-rules/*.md files>; follow <inline contract summary / exact authoritative specs>.
For library/framework/SDK/tool documentation questions, use Context7 MCP first; resolve the library ID, query docs and check the pinned version. State unavailability or missing coverage before using official primary documentation as fallback.
Change only <allowlist>; do not change <exclusions>. Do not commit, push or publish.
Run <exact verification commands>, diagnose and fix failures without weakening gates.
Mark only verified checklist items - [x] with evidence; identify unverified criteria.
Record newly discovered contracts in <allowed architecture/decision documents>.
Write a concise report (~30-60 lines target; no code dumps, full diffs or raw logs) to <absolute docs/superpowers/reports/date-task-executor.md>.
Include changed files, exact commands/exit codes/results, CPU/concurrency/elapsed,
real PostgreSQL evidence when required, cleanup, unmet criteria and blockers; redact secrets.
Stop all task commands and writes before delivering completion.
Clean up unneeded step-owned execution artifacts before handoff; retain evidence needed
for acceptance. Record cleanup results, retained paths/reasons and failures in the report.
Useful reusable tools may be retained in artifacts/reusable/ with purpose, usage and prerequisites.
Antigravity/file: save report (including unmet gates), stop task writes/commands, publish RESULT and follow scripted wait in docs/agent-file-protocol.md.
Antigravity/manual or Luna/native: return ~5-10 lines of status, task ID, absolute report path
and confirmation that all task commands and writes stopped; then wait.
```

Transport files are allowed outside the task allowlist solely for coordination. Reports go to
`docs/superpowers/reports/<date>-<task>-antigravity.md` or `...-luna.md`. Raw logs/TRX/temp files
stay in ignored `.artifacts/`. Historical reports preserve original facts.

## Post-step artifact cleanup

Cleaning up execution artifacts is mandatory at the end of every step before the next handoff.
Before handoff, the implementer removes unneeded temporary files and step-created temporary
resources, retaining evidence needed for independent acceptance until Codex finishes review. After
acceptance, Codex records verification results in the permanent report and deletes remaining temp
step artifacts: raw logs/TRX, temp exports, scratch scripts, and working folders (including
matching files under `.artifacts/` and `.superpowers/`).

Useful reusable artifacts may be kept under the shared repo directory `artifacts/reusable/` (for
example, a runner for all tests in a layer). Document purpose, run command, and prerequisites
alongside them; note the path and reason in the report. Reusable tools stay in Git and are
excluded from temporary cleanup; their generated logs, TRX, and run outputs remain temporary in
ignored `.artifacts/`. Do not move already maintained tooling (e.g., under `scripts/`) solely for
this convention. Never put secrets or local settings in `artifacts/reusable/`.

Preserve task deliverables and permanent reports. Retain evidence for unresolved failures and
items with explicit retention requirements, recording path, reason, and later cleanup condition.
On error, cancellation, or interruption, clean up accessible unneeded resources; on resume, inspect
remaining resources from that step. Honor `STOP` during cleanup as well.

Delete only resources with verified ownership by this step. Before recursive deletion, verify the
absolute path and boundaries; never wipe shared folders wholesale, other tasks' resources, the old
app, or active mailbox/session/`STOP`/lock files. Test-DB ownership and independent cleanup rules
from `AGENTS.md` / `docs/agent-rules/verification.md` remain mandatory. Reports list what was
deleted, what was retained and why, and any cleanup errors. Never report incomplete cleanup as
successful; Codex records remnants and follow-up before closing the step or handing off next.

## Single-writer, acceptance, and commit

While the executor runs, Codex does not edit or read partial implementation, run parallel
builds/reviews, or assign the next task. In file mode, track state only through transport/control
files. Ownership changes only after all commands and writes stop. The user may explicitly
authorize parallel Codex work on disjoint tooling/documents; that never permits reading or editing
partial task source. Do not change `HEAD`, live assignment, or shared build outputs before stop.

Per user decision 2026-12-15, while topic 1 is in implementation or correction, Codex drafts the
next authorized plan (topic 2) regardless of transport. Only active `antigravity/file` keeps
scripted wait running; starting topic 2 requires claiming a new `READY`. In `manual`, the user
forwards the result and next assignment; in `native`, use completion events and follow-up without
a mailbox. The draft records goal, dependencies, exact paths, boundaries, verification scenarios,
and commands. Mark items depending on topic 1 and reconcile with the accepted commit before
handoff. Topic 1 corrections take priority. If selecting topic 2 needs a user decision, draft only
the independent part within the agreed direction.

Codex may also study requirements and draft tests for topic 2 (optionally in a separate Codex
thread). Record disjoint paths and owners upfront. Use accepted committed contracts; never read
partial topic 1 implementation. While the executor runs, keep plan and test drafts outside shared
build inputs (e.g., ignored `.artifacts/`), without modifying executor files, project config,
`HEAD`, or the live assignment. After stop, integrate tests, reconcile dependencies with the
accepted contract, and run RED. A draft is not RED. Assign topic 2 only after topic 1's
independent acceptance, gates, cleanup, and focused commit. Only one implementation assignment is
active at a time; prep does not expand authorized scope.

After confirmed stop, Codex verifies the fresh task ID, report, scope and retained evidence.
For [Gemini's tests_final=true](agent-rules/verification.md#gemini-final-test-handoff), review
passing batches without repeating them. Run targeted tests for specific doubts or changes.
[Review the actual diff and new files](agent-rules/review-and-cleanup.md#diff-review), including
test quality, independence from implementation and compliance with plans/contracts. Do this
while any necessary tests run.
Acceptance requires both completed review and verified results for every selected batch.
Checked boxes or "all green" claims are not acceptance. PostgreSQL gates require real PostgreSQL;
in-memory fallbacks do not count. Follow CPU/build/test/cleanup rules from
`docs/agent-rules/verification.md`, with no competing builds or source edits during tests. Record
logical CPU count, concurrency settings, and elapsed time.

Integration test selection follows
[user decision 2026-10-11](decisions/2026-10-11-targeted-integration-tests.md), including during
independent acceptance. Only affected GET scenarios use the persistent read-only database.
Mutating/round-trip suites run only on explicit user request or schema change, at step end; task
completion, commit, or CI alone is not authorization. Older broad gates do not override this
policy. Reports distinguish passed, unselected, and deferred checks; do not re-run a passing check
without reason.

Before each handoff, the executor may fix its own in-scope implementation or verification
failures under the existing task ID and file allowlist; this is not a new correction round. Preserve
the assigned executor and transport, acceptance invariants, and any Codex-frozen core RED tests; a
frozen test or its expectations change only when Codex explicitly revises that contract. Codex
reviews only after the executor reports all task writes and commands stopped.

Codex fixes minor discrepancies directly and re-runs affected checks. If acceptance review
finds a material mismatch after handoff, Codex
records the evidence in the plan and assigns a bounded correction with a new ID to the same
executor using the existing transport (file, manual, or native). Preserve prior review/evidence,
the assigned file boundary, frozen tests, and transport-specific handoff rules; do not convert the
finding into an untracked self-fix. Per task family, initial round = 0 and maximum correction rounds
= 3 (1, 2, 3). After the third failed correction, ask the user; the limit never permits accepting
an incomplete result.

After full acceptance, Codex creates a focused Conventional Commit containing only reviewed files,
excluding unrelated/partial work, credentials, transport files, logs, and TRX. Before the next
assignment, record the commit hash and scope in the acceptance report or mailbox (for
`native`/`manual`, report them to the user). After the user's explicit final acceptance of a
feature, Codex may merge its verified changes into the primary branch without separate merge
permission. The primary branch is `main` (the user refers to it as "master"). Implementation
approval, passing checks, and Codex acceptance alone are not final user acceptance. Never include
unaccepted work in the merge. Push, publication, and remote changes require separate authorization.

## Automatic continuation to the next task

Per user decision 2026-12-03, Codex executes tasks sequentially within the active workstream. As
soon as Codex independently accepts a result, runs selected checks, cleans up artifacts (or records
a concrete cleanup failure), and records the commit hash, it starts the next step in the same work
cycle. Do not ask "continue?" ("продолжать?") between tasks.

If an order is already agreed, take the next task from it. Otherwise pick the next bounded step
from accepted requirements and dependencies in the active workstream, prepare the contract and
verification scenarios, and hand it to the selected executor. Brief discovery is allowed when facts
are needed for the final plan. Reconcile any pre-drafted plan with the just-accepted commit. In
file mode, publish the new `READY` directly from `REVIEWING` and resume scripted wait.

`DONE` means authorized scope in the current workstream is exhausted. A material open product
question, unavailable executor, or exhausted correction limit requires user input if the next step
depends on it. Independent authorized prep may continue. Stop requests and `STOP` pause the cycle.
Executor switching, DB work requiring separate authorization, merge, and push keep their own
rules.

## Documentation scope limits

Documentation does not launch agents, install daemons, or guarantee waking a stopped IDE session.
For changes to these docs, verifying links/paths, JSON examples, role/state consistency, and
`git diff --check` is sufficient; backend/browser/DB gates are not required. Never claim end-to-end
exchange until a real task handoff, completion, and independent acceptance have occurred.
