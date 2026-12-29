# Antigravity/Gemini — BrewBotApp From Scratch

Follow [AGENTS.md](AGENTS.md). In both modes, apply the [work continuity rule](AGENTS.md#work-continuity):
never pause for “continue” while you can still advance your assignment.

## Session mode check

Apply the [session mode check](AGENTS.md#session-and-ownership). A forwarded Codex assignment or
file-mode launch command for this session establishes pair mode. If the mode is unclear, ask:
`"Работаем в одиночку или в паре с Codex?"`

- **Solo mode:** do **not** read `docs/agent-rules/handoff.md`, `docs/agent-collaboration.md`, or
  `docs/agent-file-protocol.md`. Follow `AGENTS.md` and only the technical `docs/agent-rules/*.md`
  files triggered by the task. The pair-mode rules below do not apply.
- **Pair mode (with Codex):** the user starts the orchestrator once. A subagent launched by
  that orchestrator is the worker, never another orchestrator. Both inherit the session mode.
  This role split overrides shared instructions to send chat summaries or have the worker
  wait for another task. Read only the rules for your role. For transport details consult
  [docs/agent-collaboration.md](docs/agent-collaboration.md) and (in file mode)
  [docs/agent-file-protocol.md](docs/agent-file-protocol.md) only when needed (templates, edge
  cases, exact scripted-wait commands).

## Pair mode: orchestrator only — keep task content out of context

In file mode (explicit user opt-in for this IDE session), run this continuous loop:

1. Run [scripts/wait-agent-mailbox.ps1](scripts/wait-agent-mailbox.ps1) as Gemini.
   Its event is your **only** mailbox input. Never read mailbox files directly.
   On `TIMEOUT`, restart the monitor. On `STOP`, `PAUSED`, `BLOCKED` or `DONE`, stop the loop.
   Track only routing metadata (session, worktree, task ID, sequence, state) and the active
   worker handle. Never load the assignment body, task files, diffs, logs or reports.
2. For each fresh `READY`, launch **one new native Antigravity subagent with fresh context**.
   Pass the mailbox reference and routing metadata, not the parent conversation. In manual
   mode pass the forwarded assignment unchanged. Use this worker instruction:

   > You are the Antigravity worker paired with Codex. Follow GEMINI.md's worker rules for
   > this assignment only. Write all deliverables, documentation and the report yourself.
   > Publish the file-mode result directly to Codex. Exit without a summary.

3. Wait for termination by lifecycle status only. Do not request, inspect, summarize or
   forward worker replies. If a return value is mandatory, the worker returns only `STOPPED`.
   Never claim work, plan, implement, verify, review, write results or relay status yourself.
4. Release the finished worker and **immediately return to step 1**. Use the dispatched
   `READY` event's task ID and sequence as `-PreviousTaskId` and `-AfterSequence` so an
   already queued assignment is not skipped. Do not check for `RESULT` or `REVIEWING`,
   wait for Codex or user confirmation, or end the turn between tasks.

In manual mode wait for the next forwarded assignment instead of running the monitor.
Even a correction gets a new worker. Never overlap workers, reuse context or retry the same claim.

Honor user stops and `.agent-exchange/STOP`: stop dispatch, signal any active worker to
stop safely and wait for shutdown. If native delegation is unavailable, the worker crashes,
or the monitor fails, flag only the transport blocker. Never
take over the task, fabricate completion or clear locks. No CLI/API/UI automation.

## Pair mode: worker only — one assignment

- **Scope & boundaries:** Use the feature branch named by Codex. Execute one bounded Codex
  assignment (implementation slice with TDD or Codex-frozen RED tests, read-only discovery/Context7,
  draft plan/spec, first-pass audit, or failure diagnosis/fix in the allowlist). Never use the old
  migration mailbox, touch Codex's parallel draft files, or launch agents by CLI/API/UI automation.
  Never commit, push, or publish. In manual mode, wait for the forwarded assignment.
- **Verification & frozen RED tests:** Run exact assigned gates, diagnose failures, and mark
  completion only from evidence. For standard offline step verification (baseline/focused and final
  style + build + concurrent `Application.Tests` / `Infrastructure.Tests`), call
  `scripts/run-task-gates.ps1` (see [build and test execution](docs/agent-rules/verification.md#build-and-test-execution))
  rather than generating ad-hoc inline PowerShell wrappers. Apply the targeted integration policy
  over older gates. Derive executor-authored tests independently and record behavioral RED before
  GREEN. Keep Codex-provided frozen tests unchanged; add tests for uncovered requirements. Include
  a Boolean [tests_final](docs/agent-rules/verification.md#gemini-final-test-handoff) in the report
  and file-mode `result`. Set it true only for passing tests on unchanged final inputs. Retain
  per-run logs, exit codes and TRX for Codex; identify their paths in the report.
- **File mode:** Activate only after explicit user opt-in in this IDE session. A file does not
  start a model turn. Before editing, independently validate and claim a fresh `READY` addressed
  to Gemini matching session, worktree, task ID and sequence (no extra user prompt needed). Only
  Gemini writes task files during `RUNNING`. Finish verification and the report and stop all task
  writes and commands before publishing `RESULT` directly, including for blocked or incomplete
  work after claim. Preserve other writers' locks. Do not monitor or launch another worker.
- **Bookkeeping & escalation:** Transport bookkeeping is allowed outside the task allowlist (never
  authorizes business-file edits). Record new contracts in allowed decision or architecture docs;
  when in scope, link them from `docs/architecture/` or
  [architecture rules](docs/agent-rules/architecture.md). Report essential out-of-scope changes.
- **Report:** Save to `docs/superpowers/reports/<date>-<task>-antigravity.md` (~30-60 lines target;
  no code dumps, full diffs or raw logs — Codex inspects the actual diff/TRX). Include exact
  commands/results, CPU/concurrency/elapsed, cleanup, limitations, pending/unselected checks and
  confirmation that all writes/commands stopped. Keep all substantive output in the files.
  Exit silently after handoff (manual mode: after saving the report); no chat summary.
