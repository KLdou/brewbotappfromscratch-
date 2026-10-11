# Codex review — APP-INV-02

Date: 2026-10-11. Worktree: `D:/Projects/brewbotappfromscratch/.worktrees/application-inventory`.
Branch: `feat/application-inventory`. Baseline: `1957ef0c696d9344a82119f89a5d2b87923e41d9`.
Status: **APP-INV-02-R1 accepted by Codex after independent final gates; user final acceptance pending**.

## Coordination and ownership

The user selected Gemini and explicitly activated file mode in both chats. The user relayed
Gemini's confirmation that all manual-task commands/writes stopped and partial work was saved.
Codex updated only transport/status paragraphs before READY, atomically changed session transport
to file and published READY APP-INV-02 sequence 1. Gemini claimed RUNNING sequence 2 and delivered
RESULT sequence 3 with completed/commands_stopped=true and the assigned report path. Codex's
shared monitor returned RESULT, then Codex atomically claimed REVIEWING sequence 4 before
reading source or report. No CLI/API/UI agent launch occurred.

During RUNNING the user separately requested tool descriptions for the previous common/detailed
slice and an Application/tool synchronization rule. Codex wrote only AGENTS.md and docs/agent-tools
for that parallel task, reading the already committed APP-INV-01 contracts through git show
1957ef0 rather than partial task source. All 18 local documentation links were verified; document
whitespace checks passed. No HEAD change occurred during Gemini's implementation.

## Independent initial review

Read actual new handlers/DTOs, repository/DI/fake/runner diffs, new behavioral/DI/PostgreSQL tests,
the implementer report, initial red log and final TRX/cleanup evidence. git diff --check passed.
The source matches approved public signatures, authorization/validation ordering, owner passing,
sequential counts/lists, live pagination and NotFound semantics. Shared repository predicates
preserve existing List semantics. No Domain/schema/dependency changes were found.

Initial retained runner evidence: `.artifacts/application-inventory/d7fd3bbf92e14c55a7f018d60565847c/`.
TRX counters: Application 87/87, Infrastructure 156/156, PostgreSQL 6/6, no failures or skips.
The new PostgreSQL class appears in the executed TRX. cleanup-report.json contains Findings=[]
and HasFailures=false. `.artifacts/application-inventory-packages/red-tests.log` records 51
behavioral failures and 2 constructor checks passing against missing handler implementation.
These are inspected implementer results, not an independent Codex execution of the final gates.

## Findings requiring one bounded correction

1. Application tests cover individual invalid inputs and pre-cancellation, but do not exercise
   competing invalid fields, repository-origin cancellation, or the required nullable/unit/
   canonical-only/reserved-field preservation. Successful card does not assert one UserId read.
2. PostgreSQL combined package filters use only matching Canonical/Kind data, so they do not
   distinguish AND from an incorrect OR. Reservation filters are never combined. Missing-card,
   stored/canonical Kind mismatch, reservation paging and distinct package properties need
   assertions. The existing InventoryGraph fixture has Active/FulfilledAmount=100/ReservedAmount=500
   with a past expiry; current tests assert inclusion but not preservation of those values.
3. CommandRecorder captures async reader/scalar/nonquery only. Exact command totals and
   zero-write/tracker checks are missing after several exercised operations. Strengthen evidence
   for every read operation, including synchronous execution capture.

The current evidence does not establish a production defect; the correction is limited to the
approved test/proof gaps. Full Codex gate execution is deferred until those final test edits,
avoiding an unnecessary complete run immediately before known required changes. Initial evidence
remains retained for unresolved acceptance. Correction round 1 of at most 3 is specified in the
existing plan. No acceptance, commit, merge, push or publication is claimed.

## Correction review and independent final verification

Gemini claimed correction RUNNING sequence 6 and delivered RESULT sequence 7, completed with
commands_stopped=true. Codex atomically claimed REVIEWING sequence 8 before source inspection.
The correction changes the two new Application test files, the new PostgreSQL test, plan and
report only. Production contracts and maintained runner did not change during correction.
All three initial findings are resolved: competing validation cases and repository cancellation;
nullable/unit/reservation preservation; discriminating real-database filters, paging, missing-card
parity and complete sync/async command capture with per-operation no-write/tracker assertions.

Codex executed these commands on final source from the feature worktree (each exit 0):

1. `dotnet tool restore`.
2. `dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore`.
3. `dotnet csharpier format .` — 282 files, 377 ms.
4. `powershell -NoProfile -ExecutionPolicy Bypass -File artifacts/reusable/verify-inventory-queries.ps1 -EnvFile D:/Projects/brewbotappfromscratch/.env`.
5. `git diff --check`.

The maintained runner executed code-style checks (282 files, 1180 ms), one final Release solution
build with bare `-m`, then independent test projects concurrently against net10.0 with
`--no-build --no-restore -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`.
Host and test-worker logical processor counts were both 16; runner elapsed time was 71.882 s.

Final Codex run identity: `217781254cdc476985ab8e3bf7e4b7fe`.
Codex inspected actual TRX counters: Application 116/116, Infrastructure 156/156, PostgreSQL 6/6;
278 passed in total, zero failed or skipped. The PostgreSQL TRX includes the new
InventoryPackageReservationDatabaseTests end-to-end case alongside existing repository/balance
cases. These tests use the real Npgsql owned-database fixture, not an in-memory substitute.
Cleanup exited 0, Findings=[], HasFailures=false; no ownership records remained.
No broad unrelated test-suite pass is claimed.

## Tool documentation and Cloud planning

Codex independently compared all five tool cards against committed summary contracts and final
package/reservation contracts, including actor exclusion, permissions, validation order, nullable
fields, units, filtering and pagination. AGENTS.md requires corresponding tool documentation in
the same task and commit as observable Application contract changes. Source and tool cards are
therefore committed together. Tool adapters/provider schemas remain future work.
Final documentation checks verified 31 local links/anchors across the catalog/cards/Cloud plan.
Staged whitespace checks also passed after Codex removed an extra blank line at the end of the
implementer report. No C# source changed after the final successful runner.

The separately authorized Cloud readiness document records the user's autonomous phone/PC-off
goal, actual Context7 and official documentation research, missing Git remote and a proposed
portable setup/PostgreSQL/CI pilot. No Cloud environment, remote, push or publication was created.

## Final acceptance and cleanup

Codex accepts APP-INV-02 after one correction round. No unresolved source defect was found.
Focused commits and their hashes are recorded in the ignored acceptance ledger and mailbox
before DONE; this does not constitute user final acceptance, merge into main or push.
Raw evidence was eligible for cleanup after its relevant results were preserved here; the implementer
report retains historical paths, which are not permanent deliverables. Durable reports, source, tool
cards, reusable runner and normal build caches are preserved. Only explicitly verified task-owned
raw files/directories are eligible for cleanup; unrelated run directories and mailbox watchers
remain untouched.

Cleanup of the following verified task-owned paths was attempted through one PowerShell command
with absolute containment and reparse-point checks, but execution was rejected by automatic tool
policy before the command ran. No raw files were deleted; no alternative deletion was attempted.
Retained because cleanup was blocked:

- `.artifacts/application-inventory/d7fd3bbf92e14c55a7f018d60565847c/` — initial implementer evidence.
- `.artifacts/application-inventory/2f2768a51c8f44068725b56077cf3376/` — implementer R1 evidence.
- `.artifacts/application-inventory/217781254cdc476985ab8e3bf7e4b7fe/` — independent Codex evidence.
- `.artifacts/application-inventory-packages/red-tests.log` — initial red evidence.
- `.artifacts/application-inventory-packages/codex-final-runner.log` — independent runner output.

This file cleanup failure does not change the successful owned PostgreSQL cleanup gate. Other
unattributed run folders remain untouched because task ownership was not established.
