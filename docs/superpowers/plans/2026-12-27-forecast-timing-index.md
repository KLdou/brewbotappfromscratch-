# P2-FORECAST-TIMING-INDEX — BRE-12 29710d5dc2d7 P3 #2
Authority: existing hop timing contract, 2026-12-27-forecast-step-order,
current read model. AGENTS/GEMINI handoff, test-first, architecture, C#,
database, verification and cleanup rules. No commits. Exact allowlist:
server/src/BrewBotApp.Infrastructure/Repositories/BrewSessionAnalysisReadRepository.cs
server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewSessionAnalysisReadRepositoryTests.cs
docs/superpowers/reports/2026-12-27-forecast-timing-index-antigravity.md

- Behavior-preserving performance refactor. Characterize first: multiple
  actual usages with same plan ingredient, late valid step after invalid
  ones, and repeated all-invalid/missing candidates. Assert exact duration
  and paired temperature for each ID, null pair on misses; changing steps
  between calls must affect all uses. Preserve existing tie/order,
  ownership and parent tests. Expect green; no artificial behavioral RED.
- Keep SQL ordering Position then Id; no second sort per ingredient.
  Resolve once per distinct used plan ingredient per call including null
  results; no global cache or evaluating steps for unused ingredients.
  Can build lookup preserving ordered input then memoize pair on demand.
  Preserve existing parent, duration and temperature semantics and SQL,
  no changes to contract/query count. Show cost via deterministic visit
  counts or local before/after experiment (no flaky time assertions or
  production instrumentation). Include repeated miss case.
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
Capture stdout/stderr under .artifacts/forecast-timing-index-733/ per run.
Report files, commands, CPU, parallelism, elapsed, exit codes, TRX counters,
focused evidence, gaps, cleanup and evidence retained. Stop all writes/commands
before RESULT then scripted wait. Codex owns only ignored
.artifacts/phase2-733-prep/ for planning from committed HEAD while running.

File protocol: RESULT is a state, not DONE. Use result.outcome="completed"
on success ("incomplete" or "blocked" otherwise), result.message (not
summary), result.commands_stopped=true and exact result.report_path.
Wait using scripted monitor.
