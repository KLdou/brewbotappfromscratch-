# Scripted mailbox waiting — Codex acceptance

User explicitly authorized Codex to implement this tooling/documentation change while
Gemini completed INF-01. Session: `447a8bcb-40b0-47cf-827c-bfacc9671255`.
Plan: [agent mailbox monitor](../plans/2026-10-09-agent-mailbox-monitor.md).

## Scope

- Shared [PowerShell monitor](../../../scripts/wait-agent-mailbox.ps1) for Codex and Gemini.
- Real-process [smoke tests](../../../scripts/tests/test_wait_agent_mailbox.py), stdlib only.
- Updated AGENTS.md, GEMINI.md, collaboration policy and file protocol. Detailed waiting
  contract has one home: [scripted wait](../../agent-file-protocol.md#scripted-wait).
- Synchronized only these protocol documents and two scripts to the main working checkout;
  preserved its unrelated AGENTS rules. No merge/commit on main, no domain source changes.

## Verification

Environment: Windows PowerShell `5.1.26100.9168`, 16 logical processors. Independent
synthetic-root test cases use `ThreadPoolExecutor(max_workers=16)`; no collection locks,
application builds, PostgreSQL connections or live-mailbox mutation in the tests.

Exact command: `python scripts/tests/test_wait_agent_mailbox.py`.

- Initial RED: 0/20 passed because monitor did not exist; suite exit 1, 1.723 seconds.
- Added policy-version and monotonicity regressions: 20/22 before guards, exit 1.
- Final GREEN: **23/23**, exit **0**, **15.393 seconds**. Includes an actual delayed event
  detected with the default 10-second poll, as well as faster isolated negative controls.
- Evidence: `.artifacts/agent-mailbox-monitor-{red,regression-red,green}.log` and
  `.artifacts/agent-mailbox-tests/b0f5d9919b094977a44ee9a8ec9c78c0/summary.json`.
- A Windows PowerShell long temporary-path failure discovered in the first smoke run was
  fixed by using a short unique temporary filename in the same heartbeat directory.
- PowerShell AST validation passed. Final documentation gate passed: 6 documents, 18 local
  links, 5 synchronized files (main AGENTS retains other local rules), `git diff --check`.
  Commit hash is recorded in mailbox review after that gate, before any next assignment.

Live Codex-side command (no credentials):

```powershell
powershell -NoProfile -NonInteractive -File scripts/wait-agent-mailbox.ps1 -Worktree D:/Projects/brewbotappfromscratch/.worktrees/full-persistence -SessionId 447a8bcb-40b0-47cf-827c-bfacc9671255 -Role Codex -TaskId 20261009-infra-01-c1-35a35d7d79 -AfterSequence 6
```

Exit **0**; returned fresh `RESULT`, sequence **7**, `commands_stopped=true`, exact matching
task/report, interval **10**, elapsed **0.544 seconds** (event was already available).
Monitor did not claim or modify mailbox. Codex then separately claimed REVIEWING sequence 8
under exclusive lock after revalidation. This is delivery proof, **not acceptance of INF-01**.

## Limits and cleanup

No LLM watcher, SQL, agent launcher or automatic claim. Each monitor run is bounded to at
most 50 seconds of intended local waiting; TIMEOUT continues the active agent workflow.
Host scheduling/I/O adds latency. Returned JSON reaches the active shell tool; a stopped
IDE turn cannot be guaranteed to resume through this script alone. Gemini-role behavior
has real-process synthetic proof; adoption inside the external Gemini IDE is not yet verified.

Test child processes are joined or killed/joined on timeout. Synthetic control roots and
finished heartbeat records remain in ignored artifacts for review. The interrupted earlier
temporary watcher was polled to completion (session 8035, exit 0) before starting this work.
No foreign locks, databases, task source, active assignment or user secrets were modified.
All monitor test processes and Codex writes have stopped before the focused commit.
