# P2-FORECAST-MASH-BASIS — BRE-12 45bc9038e2c8 P2 #3
Authority: current forecast volume policy, shared batch behavior,
BrewSessionActualForecastCalculator and BrewSessionForecastVolumeTests.
Follow AGENTS/GEMINI, handoff, test-first, architecture, C#, verification,
review and cleanup rules. No commits. Exact allowlist:
server/src/BrewBotApp.Application/BrewSessions/BrewSessionActualForecastCalculator.cs
server/tests/BrewBotApp.Application.Tests/BrewSessions/BrewSessionForecastVolumeTests.cs
docs/superpowers/reports/2026-12-27-forecast-mash-basis-antigravity.md

- RED first using existing real batch via SpyCalc: MashExtraction, missing
  kettle loss. Forecast withholds aliased fermenter volume but still exposes
  MashExtractionVolumeBasis saying it equals post-boil volume. Require no
  such key or contradictory explanation, keep unrelated real assumptions,
  missing-loss diagnostic, target OG and post-boil volume, no fermenter
  metrics or summary. Pin explicit zero loss as known (valid fermenter
  prediction equal to post-boil, summary runs, no missing-loss diagnostic).
- GREEN filter only the misleading batch assumption when
  isMashExtractionMissingLoss via existing AppendAssumptions skipParameterName.
  Do not alter shared calculator, diagnostics, other assumptions, values,
  summary policy, public contracts or persistence.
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
Capture stdout/stderr under .artifacts/forecast-mash-basis-689/ per run.
Report files, commands, CPU, parallelism, elapsed, exit codes, TRX counters,
focused evidence, gaps, cleanup and evidence retained. Stop all writes/commands
before RESULT then scripted wait. Codex owns only ignored
.artifacts/phase2-689-prep/ for planning from committed HEAD while running.

File protocol: RESULT is a state, not DONE. Use result.outcome="completed"
on success ("incomplete" or "blocked" otherwise), result.message (not
summary), result.commands_stopped=true and exact result.report_path.
Wait using scripted monitor.
