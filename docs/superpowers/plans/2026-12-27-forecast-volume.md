# P2-FORECAST-VOLUME — BRE-12 4cc3870fffca P2 #1 and #2
Authority: BRE-12 current forecast contract, volume normalization,
BrewSessionActualForecastCalculator, BrewSessionForecastVolumeTests.
Follow AGENTS/GEMINI, handoff, test-first, architecture, C#, verification,
review and cleanup rules. No commits. Exact allowlist:
server/src/BrewBotApp.Application/BrewSessions/BrewSessionActualForecastCalculator.cs
server/tests/BrewBotApp.Application.Tests/BrewSessions/BrewSessionForecastVolumeTests.cs
docs/superpowers/reports/2026-12-27-forecast-volume-antigravity.md

- RED first for missing target: valid malt, valid other inputs and actual
  usages, both TargetVolumeMl and TargetVolumeBasis null. Require exactly one
  TargetVolumeMissing, not TargetVolumeBasisMissing or TargetVolumeNotPositive;
  independent positive predicted volume and summary survive; no original-volume
  OG (SG/Brix) or volume delta. Raw targets stay null. Also cover no usages
  with same target pair: keep NoActualIngredients early return, no new target
  diagnostic, no batch/summary calls. Preserve all other diagnostics.
- Pin existing precedence with the local delegating SpyCalc, no mock math.
  For PostBoil 22000 ml and kettle loss 2000 ml, 4000 g malt, cover efficiency
  bases IntoFermenter and MashExtraction. Require real batch receives 20000 ml
  OriginalTargetVolumeMl, real summary receives exact predicted into-fermenter
  volume (positive and different from 20000), not original target. Keep
  equivalent-basis, raw target and hops-only fallback coverage. This part is
  expected green on baseline; no need to mutate production to induce a failure.
- GREEN after missing diagnostic RED: add TargetVolumeMissing at existing
  null-target normalization return. No change to volume math, query, persistence,
  public shape, dependencies or other diagnostics. Offline only, no DB read
  path changes; defer P3 formatting/spy consolidation.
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
Capture stdout/stderr under .artifacts/forecast-volume-673/ per run.
Report files, commands, CPU, parallelism, elapsed, exit codes, TRX counters,
focused evidence, gaps, cleanup and evidence retained. Stop all writes/commands
before RESULT then scripted wait. Codex owns only ignored
.artifacts/phase2-673-prep/ for planning from committed HEAD while running.
