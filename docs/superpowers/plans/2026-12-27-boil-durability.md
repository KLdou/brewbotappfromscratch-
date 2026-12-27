# P2-BOIL-DURABILITY — 9c6e117ab6d2 P2 #3 (boil selection)
Authority: external-reviews-followup-for-codex 2026-12-25 §1.3,
EfUnitOfWork, BrewSessionBoilStepWriteRepository, BrewActualResultAutoRecalculator.
Follow AGENTS/GEMINI, handoff, test-first, C#, verification and review rules.
Offline tests only, no commits. Exact allowlist:
server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewSessionBoilStepAutoRecalculationTests.cs
server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewActualResultCommandTestSession.cs
docs/superpowers/reports/2026-12-27-boil-durability-antigravity.md

- Strengthen StageAsync_failure_inside_ChangeBoilStepAsync... for first Set.
  Same real EfUnitOfWork and dummy context for repo and auto-recalculator;
  failing writer only. Check one writer call after one domain flush, exact
  error, one rollback, no commit or extra flush. Preserve existing disposed
  audit assertion on working row, separately prove no durable audit.
- Use opt-in test store via minimal lifecycle hooks on shared fake, keeping
  existing OnFlush/FlushFailureAt and other suites intact. Independent scalar
  snapshots detached from rows/JSON. Begin with seeded durable state.
  Only successful flush updates tentative; commit only publishes last flush
  (never recapture live rows); rollback clears tentative only. Assert actual
  changes reached tentative state at writer entry. Fresh durable reader must
  see baseline after rollback: session version, BoilStepId, CurrentCalculationId,
  operations, audits, events, corrections, calculations and input links.
- Also fail final pointer flush (real writer) on confirmed Replace A -> B
  after successful Set A. Verify first commit published exact A calculation,
  version, pointer and inputs. Inject distinct unmapped exception after B
  calculation + inputs flushed, before B pointer flush succeeds. Prove
  preceding tentative snapshot has B calculation and links but A pointer;
  assert exact exception, single rollback relative to preview, no additional
  commit, disposed audit, A durable baseline preserved, no leaked B rows.
  Dispose new contexts. Do not reuse poisoned UoW.
- Behavioral RED first against original fake (e.g. inspect lists as durable
  reader after rollback). No manufactured failures. Report limitations.
  No production edits, SQL, integrations, DB writes or unrelated changes.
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
--filter "FullyQualifiedName~BrewSessionBoilStepAutoRecalculationTests|FullyQualifiedName~BrewActualResult|FullyQualifiedName~BrewSessionBoilStepCommandsTests" and unique directories.
Capture stdout/stderr under .artifacts/boil-durability-657/ per run.
Report files, commands, CPU, parallelism, elapsed, exit codes, TRX counters,
focused evidence, gaps, cleanup and evidence retained. Stop all writes/commands
before RESULT then scripted wait. Codex owns only ignored
.artifacts/phase2-657-prep/ for planning from committed HEAD while running.
