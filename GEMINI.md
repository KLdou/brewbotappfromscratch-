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
- **Pair mode (with Codex):** apply the deltas below. Read
  [docs/agent-collaboration.md](docs/agent-collaboration.md) and (in file mode)
  [docs/agent-file-protocol.md](docs/agent-file-protocol.md) only when needed (templates, edge
  cases, exact scripted-wait commands).

## Pair mode deltas (Gemini with Codex)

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
  writes and commands before publishing `RESULT`. During `RESULT`/`REVIEWING`, run the
  [shared PowerShell monitor](docs/agent-file-protocol.md#scripted-wait); repeat on `TIMEOUT`.
  Preserve mailbox state and other writers' locks. Report honestly if the IDE cannot keep waiting.
- **Bookkeeping & escalation:** Transport bookkeeping is allowed outside the task allowlist (never
  authorizes business-file edits). Record new contracts in allowed decision or architecture docs;
  when in scope, link them from `docs/architecture/` or
  [architecture rules](docs/agent-rules/architecture.md). Report essential out-of-scope changes.
- **Report:** Save to `docs/superpowers/reports/<date>-<task>-antigravity.md` (~30-60 lines target;
  no code dumps, full diffs or raw logs — Codex inspects the actual diff/TRX). Include exact
  commands/results, CPU/concurrency/elapsed, cleanup, limitations, pending/unselected checks and
  confirmation that all writes/commands stopped. Reply in chat with the report path and ~5-10 lines
  of status.
