# P2-FORECAST-CORRECTION-MAPPING — BRE-12 e05ba21cddac P2 #4
Authority: current measurement schema, projection and correction contract.
Follow AGENTS/GEMINI, handoff, test-first, architecture, C#, database,
verification and cleanup. Test-only coverage; no production or commits.
Exact allowlist:
server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewSessionAnalysisReadRepositoryTests.cs
server/tests/BrewBotApp.Application.Tests/BrewSessions/BrewSessionForecastInputsTests.cs
docs/superpowers/reports/2026-12-27-forecast-correction-mapping-antigravity.md

- Exercise both selected roles through real LoadForecastSourceAsync and
  real BrewMeasurementCorrectionService in the same offline repository
  fixture. Retain superseded, unselected, archived and owner checks.
  Prefer extending existing positive case with two variants, e.g. theory.
  Set distinct legal sample and calibration temperatures and nonzero SG
  offset with unit for Hydrometer. Separately use Refractometer Brix
  BeforeAlcohol with nondefault WCF e.g. 12.48 Brix / 1.04. Keep
  Volumetric 25 L. Use Instant, not Exact, for timestamped revisions.
  Check real valid values vs schema (including stage and units).
- Assert both measurement IDs and current revision IDs including input
  and outcome revision, exact raw and correction metadata, Calculated,
  formula, unit and concrete corrected results incl 25000 ml and Brix.
  For hydrometer may compare against real correction of independent
  literal input (not a copy of projection); demonstrate nonidentity.
  Must detect swapped temperatures or missing WCF/offset. Preserve
  existing SQL shape coverage and limitations; don't claim live DB.
- Replace invalid volume methods SightGlass/KettleSightGlass/KettleScale
  in positive Application forecast examples with Volumetric. No changes
  to deliberate corrupt relationships. Coverage gap, not a production bug;
  focused green expected; report honestly, no artificial production RED.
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
Capture stdout/stderr under .artifacts/forecast-correction-mapping-725/ per run.
Report files, commands, CPU, parallelism, elapsed, exit codes, TRX counters,
focused evidence, gaps, cleanup and evidence retained. Stop all writes/commands
before RESULT then scripted wait. Codex owns only ignored
.artifacts/phase2-725-prep/ for planning from committed HEAD while running.

File protocol: RESULT is a state, not DONE. Use result.outcome="completed"
on success ("incomplete" or "blocked" otherwise), result.message (not
summary), result.commands_stopped=true and exact result.report_path.
Wait using scripted monitor.
