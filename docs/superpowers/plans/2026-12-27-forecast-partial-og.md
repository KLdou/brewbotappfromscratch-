# P2-FORECAST-PARTIAL-OG — BRE-12 45bc9038e2c8 P2 #2 and #4
Authority: current BRE-12 public forecast, 2026-12-26-forecast-inputs,
shared recipe summary metric statuses. Follow AGENTS/GEMINI, handoff,
test-first, architecture, C#, verification and review rules. No commits.
Exact allowlist:
server/src/BrewBotApp.Application/BrewSessions/BrewSessionActualForecastCalculator.cs
server/tests/BrewBotApp.Application.Tests/BrewSessions/BrewSessionForecastInputsTests.cs
docs/superpowers/reports/2026-12-27-forecast-partial-og-antigravity.md

- RED first via public forecast query with real calculator. Valid 4500 g
  malt, additional malt with known mass but no extract (lot or reference),
  valid timed AA boil hop, 20 L IntoFermenter, 76% attenuation, direct
  boil SG 1.050. Require null predicted FG SG/Brix and ABV, preserve
  missing-extract diagnostic, affected actual usage ID once, positive IBU
  without incomplete. Restore extract: FG/ABV return.
- Second RED: valid malt and boil hop plus 500 ml fermentable Adjunct
  with extract but no resolvable mass, 25 L pre-boil volume, no direct
  gravity. Exclude actual usage once, null IBU and incomplete, no false
  DerivedBoilGravitySg; with direct SG or Brix and known volume, retain
  IBU and no incomplete. No FG/ABV from silently reduced grain bill in
  either case. Restore mass => derived gravity and metrics available.
- GREEN gate FG/ABV on calculated original gravity, not merely returned
  fermentation data. Track real fermentables skipped before summary for
  missing/nonpositive mass (not hop exclusions or unrelated ingredients).
  Prevent derivation from that incomplete extract by withholding pre-boil
  volume from summary when needed, preserving resolved direct gravity,
  existing provenance and other independent diagnostics. No blanket
  suppression on unrelated exclusions. No changes to shared math, batch
  volume policy, persistence or public contracts.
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
Capture stdout/stderr under .artifacts/forecast-partial-og-693/ per run.
Report files, commands, CPU, parallelism, elapsed, exit codes, TRX counters,
focused evidence, gaps, cleanup and evidence retained. Stop all writes/commands
before RESULT then scripted wait. Codex owns only ignored
.artifacts/phase2-693-prep/ for planning from committed HEAD while running.

File protocol: RESULT is a state, not DONE. Use result.outcome="completed"
on success ("incomplete" or "blocked" otherwise), result.message (not
summary), result.commands_stopped=true and exact result.report_path.
Wait using scripted monitor.
