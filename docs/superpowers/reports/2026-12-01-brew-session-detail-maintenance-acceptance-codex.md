# BrewSession detail maintenance acceptance

Codex independently accepted `PREP-BREW-DETAIL-01E` on 2026-12-01 on `feat/application` from `92b083b7c0056a986538872853cb36b0aefbe16e`. The user selected Antigravity for working session `cc1428e5-8b23-46c3-a6d7-dd3e6aa3cd7d`. The previous file exchange was terminal `DONE` at sequence 162, so the assignment used manual transport. Antigravity's report confirms that all task commands and writes stopped before the independent review. [Plan](../plans/2026-12-01-brew-session-detail-maintenance.md) · [Executor report](2026-12-01-brew-session-detail-maintenance-antigravity.md)

## Independent review

- The TestSupport CLI accepts only the new exact command name for this transition and shares the established strict argument handling and redacted failures. The new closed transition uses the accepted batch factory. The batch body, SQL and parameters remain byte-identical in the diff apart from adding the shared interface to its declaration. Normal update collects all 24 individual `RecordsAffected` results and rejects any result other than 1 before the grant or commit. The tests include a vector whose aggregate is 24 with two wrong individual results.
- The normal path proves the 22-table predecessor as the actual reader, with absent added-table privileges. Both paths lock all 25 candidate-covered tables with ACCESS EXCLUSIVE in a serializable transaction. Under those locks the full-profile classifier compares 21 unchanged table facts, two prior operations with all 22 fields, and three empty tables against the exact baseline. Codex separately encoded the two accepted operations and reproduced the full digest `8d734e6266ed1839b85181c4f7906bdcb745608eee8d1002256573d208782d1f`. A separate encoding in the older projection reproduced `deefdbf6ffa322b247c974acad663ce35392035de0e35c37de8410f3c153ea11`. The independent test verifies full-format baseline, individual operation-field drift, partial or mixed tables, counts and contents. Candidate equality compares all 25 fixed table facts, including eight operations, three steps, five usage headers and six revisions.
- The grant statement applies table-level SELECT to the pinned reader on `brew.brew_ingredient_usage`, `brew.brew_session_step` and `brew.brew_usage_revision`. Tests verify the exact statement and the table/column ACL decision matrix. The locked candidate requires the expected ACL and immediate constraints before commit. The transition also rechecks the ACL on a fresh reader after LOGIN restoration and before publication.
- Recovery validates the marker, six images and metadata provenance before connecting. Its locked state and ACL determine the side. The recovery branch returns before the normal batch, grant and commit path. Exact baseline and exact candidate publish the corresponding saved images after the fresh reader proof. Mixed data or mismatched ACLs fail before publication. If publication itself stops between files, recovery can accept each exact saved side and converge. Synthetic tests cover both sides, wrong transition or path, tampering, replay-safe metadata convergence, encoding fidelity, and the failed proof that leaves the marker and metadata unchanged.
- During acceptance Codex limited the new post-LOGIN candidate ACL check to SessionDetail to preserve the earlier commands' verification sequence. Codex also clarified the documented invocation and the difference between rejection before metadata publication and interruption during publication. The final style/build/tests ran after these edits. [Maintenance runbook](../../../server/tests/BrewBotApp.TestSupport/Fixtures/Reads/BrewSessionDetailMaintenance.md)

## Verification

Codex inspected the executor's TRX evidence. The first run compiled and discovered 730 tests. It recorded 60 failed cases in the new test classes and six file-copy collisions in the shared source-drift class. The missing CLI route and 24-command guard produced assertion failures. Scaffolding-related failures and the file-copy collisions are separate from that proof. The first combined GREEN run passed 723 tests with seven file-copy collisions in the source-drift class. The failing paths in the TRX are the test output's `.artifacts` directory, which the source mirror copies while existing recovery tests create or remove files. This is outside the maintenance code path. The plan now records sequential filter runs with unchanged xUnit and VSTest parallel settings.

Independent verification used SDK 10.0.401, Release / `net10.0`, and 16 logical processors. Both test runs used `--no-build --no-restore -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`.

| Gate | Independent result |
| --- | --- |
| `dotnet tool restore` | Exit 0, 0.33 s |
| `dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore` | Exit 0, 18.97 s |
| `dotnet csharpier format .` | Exit 0, 1.51 s |
| `powershell -NoProfile -NonInteractive -File scripts/check-code-style.ps1` | Exit 0, 522 files checked, 21.12 s |
| `dotnet build server/BrewBotApp.slnx -c Release -m` | Exit 0, zero warnings or errors, 8.35 s |
| Maintenance filter in the plan | Exit 0, 707 passed, zero failures/skips, 23.22 s |
| Source-drift filter in the plan | Exit 0, 23 passed, zero failures/skips, 18.16 s |
| Frozen assets and scope | All 12 prior frozen SHA-256 values plus the fixed candidate manifest matched. No changes to the accepted fixture data, schema or profile assets. |

The only selected tests were disconnected Infrastructure tests. Zero GET or round-trip integrations were selected because the task changes the maintenance command only. No database connection was opened, and no persistent database, role, registry, settings or credentials were touched. Actual application of the 24 commands, PostgreSQL affected-row confirmation and positive candidate reader proof remain pending separately authorized live execution.

## Cleanup

Codex removed all 14 verified step-owned logs and TRX files and their two empty evidence directories. Codex also removed the empty synthetic recovery-test parent. All cleanup completed via exact paths after a combined cleanup command was rejected as blocked by policy. The prior rollout preparation notes and unrelated user workspace changes were preserved. The focused commit excludes `AGENTS.md`, `GEMINI.md` and `docs/agent-collaboration.md`.
