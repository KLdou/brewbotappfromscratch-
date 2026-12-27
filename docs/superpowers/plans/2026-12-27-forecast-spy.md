# P2-FORECAST-SPY — BRE-12 4cc3870fffca P3 duplicated calculator spies
Authority: four current BRE-12 test suites, C1 regression in
2026-12-27-forecast-hops-only. Test-only, no production edits. Follow
AGENTS/GEMINI, handoff, test-first, architecture, C#, verification,
review and cleanup rules. No commits. Exact allowlist:
server/tests/BrewBotApp.Application.Tests/BrewSessions/BrewSessionForecastCalculatorSpy.cs
server/tests/BrewBotApp.Application.Tests/BrewSessions/BrewSessionForecastOptionsTests.cs
server/tests/BrewBotApp.Application.Tests/BrewSessions/BrewSessionForecastVolumeTests.cs
server/tests/BrewBotApp.Application.Tests/BrewSessions/BrewSessionForecastInputsTests.cs
server/tests/BrewBotApp.Application.Tests/BrewSessions/BrewSessionActualForecastCalculatorTests.cs
docs/superpowers/reports/2026-12-27-forecast-spy-antigravity.md

- Test fixture RED first: through Compute with a single spy exercise two
  valid malt+hop forecasts with distinct direct gravities, then a hops-only
  valid direct-gravity forecast. Assert ordered batch and summary histories
  (two each, verify distinguishing request values), direct bitterness once,
  last/count consistent and separate fresh spy empty. Confirm real metrics.
  Minimal empty history scaffolding on existing Volume SpyCalc allowed
  before RED. Record actual expected vs missing history, not compile errors.
- Consolidate the four real-calculator delegating spies into one internal
  sealed BrewSessionForecastCalculatorSpy. Record incoming batch, summary
  and direct bitterness requests in instance-only ordered lists exposed
  read-only; derive count and last from these (no manually synced counters).
  Delegate all operations to real calculator unchanged. Keep existing
  assertions including C1. Use one LastBatchRequest name. Leave distinct
  null-data diagnostic stubs alone. Remove unused imports. No formula
  duplication, reflection, shared mutable state or production changes.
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
--filter "FullyQualifiedName~BrewSessionForecast|FullyQualifiedName~BrewSessionActualForecast|FullyQualifiedName~BrewSessionAnalysisRead" and unique directories.
Capture stdout/stderr under .artifacts/forecast-spy-713/ per run.
Report files, commands, CPU, parallelism, elapsed, exit codes, TRX counters,
focused evidence, gaps, cleanup and evidence retained. Stop all writes/commands
before RESULT then scripted wait. Codex owns only ignored
.artifacts/phase2-713-prep/ for planning from committed HEAD while running.

File protocol: RESULT is a state, not DONE. Use result.outcome="completed"
on success ("incomplete" or "blocked" otherwise), result.message (not
summary), result.commands_stopped=true and exact result.report_path.
Wait using scripted monitor.
