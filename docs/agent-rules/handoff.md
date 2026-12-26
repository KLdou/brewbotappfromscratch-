# Assignment and acceptance

- Full policy: [docs/agent-collaboration.md](../agent-collaboration.md) and
  [docs/agent-file-protocol.md](../agent-file-protocol.md).
- Codex owns architecture, plan approval, task selection, independent acceptance, and commits (may
  make trivial fixes directly). Prefer Antigravity/Gemini for implementation, discovery, drafts,
  audits and diagnosis. Luna (`gpt-6-luna`, `high` reasoning, isolated context) is the internal
  alternative. Use review subagents only for high risk or explicit user requests.
- Assign one bounded task at a time (prefer cohesive vertical slices over micro-steps unless
  schema/risk/disjoint ownership justifies splitting) with exact paths, contracts, exclusions,
  checks, and report path `docs/superpowers/reports/<date>-<task>-<executor>.md`
  (`antigravity`|`luna`). Include objective, authority, criteria and scenarios or frozen RED
  evidence. Report task, files, exact commands/results, limitations, cleanup and confirmed stop of
  commands/writes. Checkboxes are not proof.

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
