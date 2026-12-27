# P2-FORECAST-PRECISION — BRE-12 45bc9038e2c8 P3 #1 + 4cc3870fffca P3 precision
Authority: public BrewSessionAnalysisQueries validation and forecast input
assumptions. Follow AGENTS/GEMINI, handoff, test-first, architecture, C#,
verification, review and cleanup rules. No commits. Exact allowlist:
server/src/BrewBotApp.Application/BrewSessions/BrewSessionActualForecastCalculator.cs
server/tests/BrewBotApp.Application.Tests/BrewSessions/BrewSessionForecastInputsTests.cs
server/tests/BrewBotApp.Application.Tests/BrewSessions/BrewSessionForecastVolumeTests.cs
docs/superpowers/reports/2026-12-27-forecast-precision-antigravity.md

- RED first, ru-RU culture restored in finally. Through public query with
  valid malt and timed boil hop compare explicit 1.0500001 vs 1.0500004 SG
  and 12.3456789 Brix (separate queries). Require exact invariant assumption
  text with correct units, unchanged values at summary request and unchanged
  precedence/provenance. Preserve compact spelling of inputs with trailing
  zeroes. In volume suite, post-boil 22000 ml, override 1500.0000004 ml
  instead of plan 2000 ml, check exact text including converted
  20499.9999996 ml, ExplicitInput and exact original batch target.
- GREEN format explicit SG, Brix, target, converted and loss in those
  explanations with full decimal precision without trailing zeros, as
  HopTiming does. No new rounding, math, validation, changes to selected
  measurements or to other assumptions. No persistence/contract changes.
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
Capture stdout/stderr under .artifacts/forecast-precision-705/ per run.
Report files, commands, CPU, parallelism, elapsed, exit codes, TRX counters,
focused evidence, gaps, cleanup and evidence retained. Stop all writes/commands
before RESULT then scripted wait. Codex owns only ignored
.artifacts/phase2-705-prep/ for planning from committed HEAD while running.

File protocol: RESULT is a state, not DONE. Use result.outcome="completed"
on success ("incomplete" or "blocked" otherwise), result.message (not
summary), result.commands_stopped=true and exact result.report_path.
Wait using scripted monitor.
