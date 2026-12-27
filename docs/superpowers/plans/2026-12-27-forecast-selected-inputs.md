# P2-FORECAST-SELECTED-INPUTS — BRE-12 e05ba21cddac P2 #2 and P3 #1
Authority: current selected pre-boil provenance, 2026-12-26-forecast-measurements
and 2026-12-27-forecast-partial-og. Follow AGENTS/GEMINI, handoff, test-first,
architecture, C#, verification, review and cleanup rules. No commits.
Exact allowlist:
server/src/BrewBotApp.Application/BrewSessions/BrewSessionActualForecastCalculator.cs
server/tests/BrewBotApp.Application.Tests/BrewSessions/BrewSessionForecastInputsTests.cs
docs/superpowers/reports/2026-12-27-forecast-selected-inputs-antigravity.md

- RED first through public forecast with real measurement correction and
  shared math: selected hydrometer readings 1.0450004 vs 1.0450000 SG,
  same valid metadata. Require exact distinct invariant Raw=1.0450004 SG
  vs Raw=1.045 SG in Notes under ru-RU (restore culture in finally).
  Preserve measurement and revision IDs, formula, source, and corrected
  numeric inputs. GREEN change raw provenance formatting only to full
  decimal without trailing zeroes.
- Test existing mass guard 987ead2 with selected volume not just explicit:
  4500g malt, valid 30 g 6.5% 60m boil hop, 1000 ml Adjunct with AsIs 80%
  and no density, 20 L target. Selected 25 L pre-boil (Volumetric) only:
  null IBU, incomplete, excluded actual adjunct ID once, no false derived
  gravity. Add selected valid corrected SG: positive IBU, complete, SG
  and provenance verified. Keep FG/ABV withheld in both. Expect already
  green; report honestly. No changes to formulas, selection, database,
  public contracts or normalisation.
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
Capture stdout/stderr under .artifacts/forecast-selected-inputs-717/ per run.
Report files, commands, CPU, parallelism, elapsed, exit codes, TRX counters,
focused evidence, gaps, cleanup and evidence retained. Stop all writes/commands
before RESULT then scripted wait. Codex owns only ignored
.artifacts/phase2-717-prep/ for planning from committed HEAD while running.

File protocol: RESULT is a state, not DONE. Use result.outcome="completed"
on success ("incomplete" or "blocked" otherwise), result.message (not
summary), result.commands_stopped=true and exact result.report_path.
Wait using scripted monitor.
