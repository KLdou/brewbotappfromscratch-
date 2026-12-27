# P2-FORECAST-EXCLUSIONS — BRE-12 45bc9038e2c8 P3 #2
Authority: BRE-12 actual usage IDs, stable first-exclusion order.
Follow AGENTS/GEMINI, handoff, test-first, architecture, C#, verification,
review and cleanup rules. No commits. Exact allowlist:
server/src/BrewBotApp.Application/BrewSessions/BrewSessionActualForecastCalculator.cs
server/tests/BrewBotApp.Application.Tests/BrewSessions/BrewSessionForecastInputsTests.cs
docs/superpowers/reports/2026-12-27-forecast-exclusions-antigravity.md

- Performance RED before production: capture a Release baseline comparing
  1000 vs 10000 unique actual malt usages in ml without density (no batch
  or summary), same fixtures before/after. Exclude setup, warm up, repeat,
  compare medians and document environment, not a CI time limit. Record
  deterministic work issue: current growing List.Contains scans n(n-1)/2
  prior IDs on those distinct exclusions. Do not fake functional RED or
  mutate production for evidence. No committed benchmark harness.
- Test first via query: first-seen order with non-sorted IDs from skipped
  mass and unusable timing, missing Whirlpool temperature also excluded by
  shared calculator, later calculator exclusions (e.g. missing AA), valid
  inputs retained. Exact unique usage ID sequence, no plan IDs, diagnostics
  and incomplete preserved. Exercise 10k distinct missing-mass IDs with
  exact order, no wall clock assertions. Existing output should be green.
- Replace per-item List.Contains with separate HashSet<Guid> membership
  and list append only when added. Keep actualUsageIds distinct to filter
  calculator output. One ordered collection per forecast shared across
  local, batch, summary and hops-only paths. No relying on set enumeration.
  Avoid public changes or new packages. Verify before/after and report
  measured growth separately from theoretical counts.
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
Capture stdout/stderr under .artifacts/forecast-exclusions-709/ per run.
Report files, commands, CPU, parallelism, elapsed, exit codes, TRX counters,
focused evidence, gaps, cleanup and evidence retained. Stop all writes/commands
before RESULT then scripted wait. Codex owns only ignored
.artifacts/phase2-709-prep/ for planning from committed HEAD while running.

File protocol: RESULT is a state, not DONE. Use result.outcome="completed"
on success ("incomplete" or "blocked" otherwise), result.message (not
summary), result.commands_stopped=true and exact result.report_path.
Wait using scripted monitor.
