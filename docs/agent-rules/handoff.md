# Assignment and acceptance

- Shared pair policy: [agent collaboration](../agent-collaboration.md). Only Antigravity file mode
  uses the [file protocol](../agent-file-protocol.md); skip it for manual handoff and native Luna.
- Codex owns architecture, plan approval, task selection, independent acceptance, and commits (may
  make trivial fixes directly). Prefer Antigravity/Gemini for implementation, discovery, drafts,
  audits and diagnosis. Luna (`gpt-6-luna`, `high` reasoning, isolated context) is the internal
  alternative. Use review subagents only for high risk or explicit user requests.
- Assign one bounded task at a time (prefer cohesive vertical slices over micro-steps unless
  schema/risk/disjoint ownership justifies splitting) with exact paths, exclusions, checks, a
  compact inline contract (signatures, invariants, scenarios — so executors avoid re-reading large
  specs), only the relevant `docs/agent-rules/*.md` files (especially for Luna subagents), and
  report path `docs/superpowers/reports/<date>-<task>-<executor>.md` (`antigravity`|`luna`).
  Include objective, authority, criteria and scenarios or frozen RED evidence.
- Keep implementer reports concise (~30-60 lines target; no code dumps, full diffs or raw logs —
  Codex reviews the actual diff and TRX). Report task, changed files, exact commands/results,
  limitations, cleanup and confirmed stop of commands/writes. Return only the report path and a
  ~5-10 line summary in chat. Checkboxes are not proof.
- Request Gemini's [tests_final flag and evidence](verification.md#gemini-final-test-handoff)
  in every round. Verify them before deciding which tests, if any, Codex needs to run.

## Transport

- Antigravity: explicit file-mode opt-in in existing IDE sessions; both agents use [scripted
  wait](../agent-file-protocol.md#scripted-wait), never spawn models merely to poll, and never
  launch agents via CLI/API/UI automation. Repeat on timeout. In manual mode provide a copyable
  assignment and wait for forwarded completion.

## Continuation and commits

- Neither implementer commits. Codex makes focused Conventional Commits after diff review and gates
  (staging only reviewed files) and records the hash before the next handoff. After explicit
  **user** final acceptance of a feature, Codex may merge verified work into `main` ("master")
  without separate merge permission (no unaccepted work). Push, publication, and remote changes
  require authorization.
- Auto-continuation: after acceptance, verification, cleanup, and commit hash, start the next task
  in the active workstream without asking (in file mode, publish next `READY` directly from
  `REVIEWING`). Max 3 correction rounds per task family, then ask the user. Honor stop requests and
  `.agent-exchange/STOP`.
