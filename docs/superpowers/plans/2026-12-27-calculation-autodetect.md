# P2-CALCULATION-AUTODETECT — 9b865c6daab3 P2 #1 sibling paths
Authority: follow-up §1.3, session-autodetect decision and three-phase
ActualResult transactions. Follow AGENTS/GEMINI, handoff, test-first,
architecture, C#, verification, review and cleanup rules. No commits.
Exact allowlist:
server/src/BrewBotApp.Infrastructure/Repositories/BrewSessionTransactionGuard.cs
server/src/BrewBotApp.Infrastructure/Repositories/BrewSessionBoilStepWriteRepository.cs
server/src/BrewBotApp.Infrastructure/Repositories/BrewActualResultWriteRepository.cs
server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewSessionBoilStepTransactionTests.cs
server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewSessionBoilStepTestSession.cs
server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewActualResultCommandTransactionTests.cs
docs/superpowers/reports/2026-12-27-calculation-autodetect-antigravity.md

Decision: apply the same disabled-detection precondition to explicit boil
selection and manual recalculation. Both use separate transaction gates and
ordinary tracked mutation. Do not change measurement here: it explicitly tests
successful retry with detection still off and needs separate treatment.
- RED first on both public commands ChangeBoilStepAsync (valid Set without
  confirmation) and RecalculateAsync (valid prior facts). Real EfUnitOfWork
  plus existing offline sessions. Attach unrelated Unchanged entity in clean
  context, disable automatic detection. Assert InvalidOperationException
  identifying AutoDetectChangesEnabled before begin (use OnBegin counter for
  actual result; add BeginCount to boil fake), zero flush/commit/rollback,
  unchanged domain, pointer/version, history and operation state, tracker
  and flag intact. Re-enable explicitly and retry same command on same scope,
  require success and correct persisted-in-fake selection/result pointer,
  history and version. Retain dirty guard and prior enabled coverage.
- GREEN: extract only disabled detection check into shared internal static
  helper in BrewSessionTransactionGuard. Reuse in all three gates after
  existing DetectChanges and pending rejection, before BeginTransactionAsync.
  Preserve pending messages, cancellation, flags and tracker. No global EF,
  UoW, measurement, Application/API or schema changes. No new dependencies.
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
--filter "FullyQualifiedName~BrewSessionStepsAutoRecalculationTests|FullyQualifiedName~BrewSessionBoilStep|FullyQualifiedName~BrewActualResultCommand" and unique directories.
Capture stdout/stderr under .artifacts/calculation-autodetect-665/ per run.
Report files, commands, CPU, parallelism, elapsed, exit codes, TRX counters,
focused evidence, gaps, cleanup and evidence retained. Stop all writes/commands
before RESULT then scripted wait. Codex owns only ignored
.artifacts/phase2-665-prep/ for planning from committed HEAD while running.
