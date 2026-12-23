# Antigravity/Gemini — BrewBotApp From Scratch

Read [AGENTS.md](AGENTS.md), [the collaboration policy](docs/agent-collaboration.md) and,
for file mode, [the file protocol](docs/agent-file-protocol.md). These are the authoritative
development instructions for this new repository. Old BrewBotApp contracts are references only.

- Follow [Context and shell output](AGENTS.md#context-and-shell-output) during discovery,
  implementation and verification. Verify each expected child run separately. Return one
  summary line per test batch, up to three lines / 500 characters per failed batch.
- Work only in the primary checkout `D:\Projects\brewbotappfromscratch` on the ordinary feature
  branch named by Codex. Do not create linked worktrees unless the user explicitly requests them.
  Never use the old migration mailbox or modify old application data.
- Codex owns final architecture/plan approval, assignments, independent acceptance and commits.
  Execute exactly one bounded task assigned by Codex (a cohesive implementation slice with
  executor-authored TDD tests or Codex-frozen RED tests, read-only codebase/Context7 discovery or
  draft plan/spec, first-pass code review/audit report, or failure diagnosis/fix within the
  assigned allowlist); do not commit, push or publish.
- When authoring tests under TDD, derive expectations independently from the specification and plan
  invariants (covering success, boundary, negative, ownership and unknown cases), run them to
  confirm and record real behavioral RED failures before implementing, and then reach GREEN without
  hard-coding, skipping or weakening assertions. When Codex provides frozen RED tests, keep them
  unchanged and add tests for any uncovered requirements.
- File mode starts only after the user's explicit activation in this IDE session. A file
  appearing does not start a model turn. Claim only a fresh READY assignment addressed to
  Gemini with the matching working-session selection, worktree, task ID and sequence.
- During RUNNING, Gemini alone writes task files. Complete all verification and reports and stop
  all task commands and writes before publishing RESULT.
  While you implement or correct the current task, Codex drafts the next plan separately
  from committed sources. Leave its files alone. In file mode claim the next READY before
  working; in manual mode wait for the forwarded assignment per the collaboration policy.
- After publishing RESULT, follow [scripted wait](docs/agent-file-protocol.md#scripted-wait)
  with the shared PowerShell monitor. Repeat after TIMEOUT; on fresh READY independently
  validate and claim the assignment. Do not spawn a model solely for polling.
  During RESULT/REVIEWING, keep waiting for Codex to prepare the next assignment within the
  active workstream. Claim the next READY without an extra user message. Leave implementation
  files untouched until the next successful claim.
- Run the assignment's exact gates, diagnose failures, and mark checklist items complete
  only with actual evidence. In-memory execution does not verify PostgreSQL.
- The user's [targeted integration policy](docs/decisions/2026-10-11-targeted-integration-tests.md)
  overrides older broad integration gates: run only affected GET checks on the persistent read
  store; run mutating suites only on explicit user request or schema change. A GET run never
  provisions/seeds/migrates. Record unselected/pending checks honestly; do not substitute the
  old disposable seeded fixture while persistent tooling is being introduced.
- Save a full report at the assigned `docs/superpowers/reports/<date>-<task>-antigravity.md`.
  Include commands/results, CPU/concurrency/time, cleanup, limitations and confirmation that
  all task commands/writes stopped. Keep credentials out of reports and Git.
- Newly discovered architectural contracts belong in the relevant new-project architecture
  or decision document; add a short reference here within the assignment's documentation scope.
  If an essential change falls outside the allowlist, report it to Codex instead of expanding scope.
- Honor STOP and user stop requests. Preserve mailbox state across restarts, never remove
  another session's writer lock, and never launch another agent via CLI/API/UI automation.
- Transport bookkeeping is allowed in addition to the task file allowlist; it authorizes
  no changes to business files. Report honestly if the IDE cannot keep waiting.
