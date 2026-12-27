# P2-FORECAST-DERIVED-RANGE — BRE-12 e05ba21cddac P2 #1
Authority: existing BRE-12 independent metrics, shared CalculateRecipeSummary,
ResolveGravityPair and selected pre-boil provenance. Follow AGENTS/GEMINI,
handoff, test-first, architecture, C#, verification, review and cleanup rules.
No commits. Exact allowlist:
server/src/BrewBotApp.Application/BrewSessions/BrewSessionActualForecastCalculator.cs
server/tests/BrewBotApp.Application.Tests/BrewSessions/BrewSessionForecastInputsTests.cs
docs/superpowers/reports/2026-12-27-forecast-derived-range-antigravity.md

- RED first via public query and real calculators. Valid 4500 g dry-basis
  malt (80% / 4% moisture, 75% efficiency), timed AA boil hop, 20 L
  IntoFermenter target, attenuation 76%. Compare no measurement vs selected
  3.75 L Volumetric pre-boil only. 3750 ml leads to derived boil SG above
  limit, not bad OG. Require nonnull equal FG SG/Brix, ABV and color,
  null IBU and incomplete, OutOfRangeGravity and selected provenance but
  no claim rejected DerivedBoilGravitySg was applied. Cover explicit 3750 ml
  too. Positive control selected 25 L computes IBU once. Assert direct SG
  wins over small volume, no retry; unrelated invalid gravity not retried.
- GREEN isolate in forecast adapter, no recalculation of shared formulas.
  If null summary data and only OutOfRangeGravity error(s) on BoilGravitySg,
  no direct SG/Brix, pre-boil volume supplied to summary, retry summary
  once with just PreBoilVolumeMl cleared (same request with-expression).
  Retain original error and selected/explicit provenance; use retry for
  independent metrics and normal status/exclusion logic. No duplicate
  assumptions, no invented fallback gravity or clamping, no broad retry
  or loops. Retain existing guard against partial grist. Preserve other
  behavior including no-hop status, null data diagnostics and safe volumes.
  No changes to shared math, DB, persistence, validation or public contracts.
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
Capture stdout/stderr under .artifacts/forecast-derived-range-721/ per run.
Report files, commands, CPU, parallelism, elapsed, exit codes, TRX counters,
focused evidence, gaps, cleanup and evidence retained. Stop all writes/commands
before RESULT then scripted wait. Codex owns only ignored
.artifacts/phase2-721-prep/ for planning from committed HEAD while running.

File protocol: RESULT is a state, not DONE. Use result.outcome="completed"
on success ("incomplete" or "blocked" otherwise), result.message (not
summary), result.commands_stopped=true and exact result.report_path.
Wait using scripted monitor.
