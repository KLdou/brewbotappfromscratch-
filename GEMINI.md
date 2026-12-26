# Antigravity/Gemini — BrewBotApp From Scratch

Follow [AGENTS.md](AGENTS.md), [docs/agent-collaboration.md](docs/agent-collaboration.md), and
(in file mode) [docs/agent-file-protocol.md](docs/agent-file-protocol.md). Only Gemini-specific
deltas are listed here.

- Follow [Context and shell output](AGENTS.md#context-and-shell-output) throughout. Use only
  the primary checkout and feature branch named by Codex. In manual mode wait for the forwarded
  assignment. Never launch agents by CLI/API/UI automation.
- **Scope & boundaries:** Execute one bounded Codex assignment (implementation slice with TDD or
  Codex-frozen RED tests, read-only discovery/Context7, draft plan/spec, first-pass audit, or
  failure diagnosis/fix in the allowlist). Never commit, push, publish, use the old migration
  mailbox, modify old app data, or touch Codex's parallel draft files.
- **Verification:** Run exact assigned gates, diagnose failures and mark completion only from
  evidence. Apply the targeted integration policy over older gates. For executor-authored tests,
  derive expectations independently and record behavioral RED before implementing to GREEN.
- **Frozen RED tests:** Keep Codex-provided frozen tests unchanged; add tests for uncovered
  requirements.
- **File mode:** Activate only after explicit user opt-in in this IDE session. A file does not
  start a model turn. Before editing, independently validate and claim a fresh `READY` addressed
  to Gemini matching session, worktree, task ID and sequence. No extra user prompt is needed.
  Only Gemini writes task files during `RUNNING`. Finish verification and the report and stop
  all task writes and commands before publishing `RESULT`. During `RESULT`/`REVIEWING`, use the
  [shared PowerShell monitor](docs/agent-file-protocol.md#scripted-wait); repeat on `TIMEOUT`.
  Honor `STOP` and user stop requests. Preserve mailbox state and other writers' locks.
  Report if the IDE cannot keep waiting.
- **Bookkeeping & escalation:** Transport bookkeeping is allowed outside the task allowlist (never
  authorizes business-file edits). Record new contracts in allowed decision or architecture docs.
  When in scope, link them from the relevant document under `docs/architecture/` or the
  [architecture rules](docs/agent-rules/architecture.md). Report essential out-of-scope changes to Codex.
- **Report:** Save to the assigned `docs/superpowers/reports/<date>-<task>-antigravity.md` with
  commands/results, CPU/concurrency/elapsed, cleanup, limitations, pending/unselected checks, and
  confirmation that all writes/commands stopped.
