# P2-USAGE-DURABILITY — 9b865c6daab3 P2 #2 / P3 #1 (usage paths)
Authority: 2026-12-25 external-reviews-followup-for-codex §1.3;
BrewSessionUsageWriteRepository, BrewActualResultAutoRecalculator, EfUnitOfWork.
Follow AGENTS/GEMINI, handoff, test-first, C#, verification, review rules.
Offline tests only. No commits. Exact allowlist:
server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewSessionUsageAutoRecalculationTests.cs
docs/superpowers/reports/2026-12-27-usage-durability-antigravity.md

- StageAsync_failure_rolls_back_cleanly_across_all_5_usage_paths currently
  injects a recalculator on a different empty UoW and only checks counters.
  Use the repository's SAME real EfUnitOfWork, context and auto-recalculator
  with failing writer only. Assert writer reached once after domain flush,
  unchanged error, one rollback, no commit or post-failure flush for record,
  standard correction, void, package swap and standalone association.
- Strengthen this fake's transaction model with compact immutable scalar
  snapshots: capture baseline on begin, separate tentative flushed state
  and durable state published only on commit; rollback discards tentative,
  never publish on flush. No shared mutable row references. Check actual
  tentative changes before failure, durable state unchanged after rollback:
  session version and CurrentCalculationId, usages/current revision pointers,
  revisions, allocations, ledger, operations/audits/events, calculations
  and input links. Assert both changed state reaching flush and durable
  success control incl. pointer and input links (not counters alone).
  Keep distinction from still-mutated in-memory entities of poisoned UoW.
  Include both package balances/stock effects and reservation state.
  Read durable state through a fresh reader after rollback, not CLR rows.
  On successful swap, observe tentative snapshot AT StageAsync entry
  via forwarding spy over real writer, assert old void and replacement
  current revision pointers BOTH already flushed (compare to results).
- In existing successful record -> correction -> swap -> void sequence,
  bind calculation inputs to exact returned RevisionId and resolve UsageId
  through UsageRevisions (input has no UsageId); original and correction
  same usage, replacement distinct, void excluded. Recheck history after
  later writes, keep exact IBU and existing assertions. Dispose new contexts.
- No production, unrelated tests, SQL, integrations or DB. Keep it concise.
  First show failing behavioral checks against current fake where feasible
  (e.g. inspect list state as durable after rollback before splitting stores).
  Do not manufacture failures. Report evidence and limitations honestly.
Final gates:
dotnet tool restore
dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore
dotnet csharpier format .
./scripts/check-code-style.ps1
git diff --check
git status --short
dotnet build server/BrewBotApp.slnx -c Release -m
Run both next commands concurrently after final build:
dotnet test server/tests/BrewBotApp.Application.Tests/BrewBotApp.Application.Tests.csproj -c Release --no-build --logger trx --results-directory <unique-app> -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0
dotnet test server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj -c Release --no-build --logger trx --results-directory <unique-infra> -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0
For focused coverage build Release -m first, then same test commands with
--filter "FullyQualifiedName~BrewSessionUsageAutoRecalculationTests|FullyQualifiedName~BrewSessionUsageCommandsTests" and unique directories.
Capture stdout/stderr under .artifacts/usage-durability-641/ per run.
Report files, commands, CPU, parallelism, elapsed, exit codes, TRX counters,
focused evidence, gaps, cleanup and evidence retained. Stop all writes/commands
before RESULT then scripted wait. Codex owns only ignored
.artifacts/phase2-641-prep/ for planning from committed HEAD while running.

## Codex review 644 — P2-USAGE-DURABILITY-C1
Test fixture correction only. No production edits. Keep original scope,
plan, report and gates; append C1 evidence in same report. Use fresh
.artifacts/usage-durability-645/ and Codex prep .artifacts/phase2-645-prep/.
- CommitAsync currently re-captures mutable working rows rather than
  publishing the last successful flush. A missing final pointer flush
  would still look durable. RED: focused fixture contract regression
  directly exercise Begin -> change session pointer -> Flush -> change
  pointer again WITHOUT flush -> Commit. Assert durable pointer is that
  of last flush, not latest CLR value. Also check reader sees baseline
  until commit (and no commit without flush can publish mutable state).
  GREEN: publish TentativeSnapshot only if present, otherwise leave
  durable unchanged; clear tentative on commit/rollback. Assert cleared
  on real failure and success paths. Avoid fresh CLR recapture at commit.
- Remove now-unused FailingWriter and redundant BaselineSnapshot if
  unused. Document that arrays are scalar copies, not immutable collections. Keep changes concise. No new dependencies.
