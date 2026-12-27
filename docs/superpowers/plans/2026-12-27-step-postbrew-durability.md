# P2-STEP-POSTBREW-DURABILITY — 9b865c6daab3 P2 #2 (remaining paths)
Authority: 2026-12-25 external-reviews-followup-for-codex §1.3;
EfUnitOfWork, BrewActualResultAutoRecalculator and the two repositories.
Follow AGENTS/GEMINI, handoff, test-first, C#, verification, review rules.
Offline tests only. No commits. Exact allowlist:
server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewSessionStepsAutoRecalculationTests.cs
server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewSessionPostBrewAutoRecalculationTests.cs
server/tests/BrewBotApp.Infrastructure.Tests/Repositories/StepRecalculationTestStore.cs
docs/superpowers/reports/2026-12-27-step-postbrew-durability-antigravity.md

- Strengthen both existing StageAsync_failure_* tests (CompleteStepAsync,
  TransitionStageAsync completing selected boil step). Replace the unrelated
  empty UoW with the repository's SAME real EfUnitOfWork, dummy DbContext
  and real auto-recalculator; inject failure only at writer. Dispose new
  contexts. Check writer called once, AFTER one successful domain flush,
  same error returned, one rollback, no subsequent flush or commit.
- Use a compact shared test store for these scenarios, not two large copies.
  Capture independent scalar snapshots of seeded baseline at begin and
  tentative state on successful flush. Commit publishes only last flush;
  rollback discards tentative. Never recapture CLR rows on commit. Read durable state via fresh reader; no
  reference to mutable rows or disposed JSON. Preserve existing fixtures,
  identity resolution mode, replay, fault injection and conflict assertions.
  Don't conflate invalidated UoW objects with durable database contents.
- Assert actual tentative changes AT writer entry: selected step completion
  and times, Fermenting transition where applicable, operation/audit/event
  additions. Check baseline durable state after rollback: session + step
  status, timings, versions, CurrentCalculationId, operations/audits/events,
  calculations, input links, equipment uses where applicable. Verify durable
  success control per path with real writer, including new calculation +
  final pointer and matching domain changes. Do not claim EF-generated
  version increments or physical transaction coverage from a fake.
- No production, unrelated tests, SQL, integrations or DB. First demonstrate
  behavioral failure on original fake where feasible, e.g. reading existing
  lists after rollback. Don't manufacture failures. Report limitations.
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
--filter "FullyQualifiedName~BrewSessionStepsAutoRecalculationTests|FullyQualifiedName~BrewSessionPostBrewAutoRecalculationTests" and unique directories.
Capture stdout/stderr under .artifacts/step-postbrew-durability-649/ per run.
Report files, commands, CPU, parallelism, elapsed, exit codes, TRX counters,
focused evidence, gaps, cleanup and evidence retained. Stop all writes/commands
before RESULT then scripted wait. Codex owns only ignored
.artifacts/phase2-649-prep/ for planning from committed HEAD while running.
