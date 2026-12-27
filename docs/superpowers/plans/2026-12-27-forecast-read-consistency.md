# P2-FORECAST-READ-CONSISTENCY — BRE-12 e05ba21cddac P2 #3
Authority: committed session concurrency marker on usage and measurement
commands, scoped read contract, QueryFailureKind.InvalidData, tool card.
AGENTS/GEMINI handoff, test-first, architecture, C#, database, verification
and cleanup rules. No commits. Exact allowlist:
server/src/BrewBotApp.Infrastructure/Repositories/BrewSessionAnalysisReadRepository.cs
server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewSessionAnalysisReadRepositoryTests.cs
docs/agent-tools/sessions/usage-and-analysis.md
docs/superpowers/reports/2026-12-27-forecast-read-consistency-antigravity.md

- RED deterministic offline test: U1 + selected current G1 initially.
  At first measurement query execution (use opt-in observer in local
  counting UoW) after usage materialization, simulate committed U2 then
  G2 with two session version bumps. Never return U1/G2. Require retry,
  U2/G2 exact amounts, measurement/revision IDs and raw. No timers.
  Also assert continuous change fails after 2 attempts, hidden archive or
  disappearance NotFound, stable path single measurement execution,
  foreign zero. Preserve cancellation, isolation and zero writes.
- GREEN: project session.ConcurrencyVersion in initial scoped read,
  recheck via owner/session/archive scoped AsNoTracking nullable scalar
  after measurements before success. Stable return as before. Missing
  or no longer visible => existing NotFound BrewSessionId. Mismatch =>
  discard entire attempt, retry fresh once only then return existing
  InvalidData on field BrewSessionId (no partial value). No recursion,
  ambient transactions, tracking, new public types, timeline or DB edits.
  Prefer extracting per-attempt helper; minimize diff. Preserve existing
  plan revision errors. Application already forwards repository errors.
- Update only forecast card in Russian, including retry and terminal error.
  Document marker scope: usage and measurement commands advance session
  via AdvanceSessionRowVersion / AdvanceSessionVersionOnce, EF modified
  row version on flush (suppression for subsequent pointer fixups only).
  Confirm writer assumptions. Not snapshot isolation for independent
  dictionary edits or inventory remapping. No claim of live concurrency test.
- Final gates also include only affected SELECT-only GET on existing child B.
  Set BREWBOT_TEST_READ_ENV_FILE only for GET child to absolute
  .artifacts/persistent-get-databases/session-analysis-v1/.env.get-tests.local
  without exposing secrets. No admin, provisioning, seeding, DB writes,
  config changes, other integration or changes to database directories.
Final gates:
dotnet tool restore
dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore
dotnet csharpier format .
./scripts/check-code-style.ps1
git diff --check
git status --short
dotnet build server/BrewBotApp.slnx -c Release -m
Run all three next commands concurrently after final build:
dotnet test server/tests/BrewBotApp.Application.Tests/BrewBotApp.Application.Tests.csproj -c Release --no-build --logger trx --results-directory <unique-app> -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0
dotnet test server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj -c Release --no-build --logger trx --results-directory <unique-infra> -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0
dotnet test server/tests/BrewBotApp.Get.IntegrationTests/BrewBotApp.Get.IntegrationTests.csproj -c Release --no-build --filter "GetScenario=sessions.forecast|GetScenario=sessions.forecast.analysis" --logger trx --results-directory <unique-get> -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0
For focused unit coverage build Release -m first, then same test commands with
--filter "FullyQualifiedName~BrewSessionForecast|FullyQualifiedName~BrewSessionActualForecast|FullyQualifiedName~BrewSessionAnalysisRead" and unique directories.
Capture stdout/stderr under .artifacts/forecast-read-consistency-737/ per run.
Report files, commands, CPU, parallelism, elapsed, exit codes, TRX counters,
focused evidence, gaps, cleanup and evidence retained. Stop all writes/commands
before RESULT then scripted wait. Codex owns only ignored
.artifacts/phase2-737-prep/ for planning from committed HEAD while running.

File protocol: RESULT is a state, not DONE. Use result.outcome="completed"
on success ("incomplete" or "blocked" otherwise), result.message (not
summary), result.commands_stopped=true and exact result.report_path.
Wait using scripted monitor.
