# P2-FORECAST-INPUTS | BRE-12, ed4d309aa452 #9, Application

Primary checkout feat/application, base recorded in READY. Read AGENTS.md, GEMINI.md,
docs/agent-{file-protocol,collaboration}.md, docs/decisions/2026-10-07-product-clarifications.md
128–141, docs/superpowers/specs/2026-12-14-brew-session-usage-forecast-timeline-design.md,
docs/superpowers/reports/2026-12-24-forecast-sources-audit-acceptance-codex.md and tool card.
No commit, merge, push, agent launch. Context7 first for library questions per AGENTS.
Only edit these paths:
- server/src/BrewBotApp.Application/BrewSessions/Models/Queries/BrewSessionActualForecastQuery.cs
- server/src/BrewBotApp.Application/BrewSessions/Queries/BrewSessionAnalysisQueries.cs
- server/src/BrewBotApp.Application/BrewSessions/BrewSessionActualForecastCalculator.cs
- server/tests/BrewBotApp.Application.Tests/BrewSessions/BrewSessionForecastInputsTests.cs (new)
- server/tests/BrewBotApp.Application.Tests/BrewSessions/BrewSessionForecastOptionsTests.cs
- docs/agent-tools/sessions/usage-and-analysis.md
- docs/superpowers/reports/2026-12-26-forecast-inputs-antigravity.md

## Contract and checklist
- [ ] User decision: explicit inputs first, then current session pre-boil measurements,
  never actual FG for prediction. This slice supplies explicit inputs and diagnostics;
  automatic measurement selection is the next repository slice, NOT claimed here.
  Do not touch persistence, shared formulas, schema, timing #10 or mapping #12.
- [ ] Append optional decimal? PreBoilVolumeMl, BoilGravitySg, BoilGravityBrix,
  YeastApparentAttenuationPercent (default null) after IncludeArchived. Keep existing
  access, ID, archive and normalized option precedence. Validate before repository:
  volume 0.000001..999999999999.999999 ml and attenuation 0..110% as in plan
  adaptation (same numeric normalization); SG 0.980..1.250 or Brix -5..50 per
  shared bitterness calculator. At most one gravity unit (both => BoilGravityBrix
  error); InvalidRequest + offending property. No actor input.
- [ ] Pass inputs to real recipe summary, explicit gravity over derived; use shared
  extract/volume derivation, no new formula. Explicit attenuation (including 0)
  over source. Preserve #11, #13, empty usage and raw plan. Expose applied inputs
  and provenance as invariant assumptions; no silent plan OG/FG as boil gravity
  or attenuation. Preserve shared assumptions and stable distinct ordinal diagnostic
  codes for errors, missing inputs and warnings from batch and summary even if no data.
- [ ] For relevant hops flag incomplete and withhold partial IBU for missing mass,
  AA, timing, gravity, excluded hops or unavailable calculation. Include excluded
  actual usage IDs once, not recipe IDs. No false incomplete from missing attenuation
  alone or absence of hops. Keep independent valid metrics. Update tool card.
- [ ] RED then GREEN through public query with real calculator, complete malt, known
  AA timed boil hop, 20 L fermenter target, null source attenuation. With 25 L
  pre-boil + 76% require derived gravity assumption, positive IBU, FG and ABV.
  Omit each separately: MissingBoilGravity vs MissingYeastAttenuation, expected
  nulls, flags and unaffected outputs. Verify direct SG/Brix vs derivation, source
  precedence, exclusions by ID, errors/deduplication, no-hop, missing hop data,
  null/boundaries/invalid before load, owner denial, no writes. Minimal compiling
  signature scaffolding before RED is allowed; report actual failed assertions.
  Focus filter: --filter FullyQualifiedName~BrewSessionForecastInputsTests

## Gates
Use separate unique log/TRX paths under .artifacts/forecast-inputs-567/. Record actual
behavioral RED before implementation (not compilation/setup), exact filtered
commands and counters, then GREEN. Stop commands/writes before RESULT; scripted wait.
dotnet tool restore
dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore
dotnet csharpier format .
./scripts/check-code-style.ps1
git diff --check
git status --short
dotnet build server/BrewBotApp.slnx -c Release -m
Run both next commands concurrently (separate unique results paths):
dotnet test server/tests/BrewBotApp.Application.Tests/BrewBotApp.Application.Tests.csproj -c Release --no-build --logger trx --results-directory <unique-app> -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0
dotnet test server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj -c Release --no-build --logger trx --results-directory <unique> -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0
One final build after last edit. No changed SQL, database read path or schema, no integration or DB runs.
Capture stdout/stderr under .artifacts/forecast-inputs-567/ per run. Report files, commands,
exit codes, CPU, parallelism, elapsed, current TRX counters, RED causes, limitations,
cleanup, evidence retained for acceptance, confirmation commands/writes stopped.
No weakening tests. Stop commands/writes before RESULT then scripted wait.
