# P2-FORECAST-HOPS-ONLY — BRE-12 45bc9038e2c8 P2 #1
Authority: 2026-12-26-forecast-inputs, 2026-12-27-forecast-volume,
existing shared CalculateBitterness, public forecast. Follow AGENTS/GEMINI,
handoff, test-first, architecture, C#, verification, review rules. No commits.
Exact allowlist:
server/src/BrewBotApp.Application/BrewSessions/BrewSessionActualForecastCalculator.cs
server/tests/BrewBotApp.Application.Tests/BrewSessions/BrewSessionForecastInputsTests.cs
server/tests/BrewBotApp.Application.Tests/BrewSessions/BrewSessionForecastVolumeTests.cs
docs/superpowers/reports/2026-12-27-forecast-hops-only-antigravity.md

- RED first via public query with real math: only 30 g Pellet 6.5% AA
  60 min boil, target 20 L IntoFermenter, explicit SG 1.050. Assert
  positive IBU equal to separate CalculateBitterness using independent
  expected inputs, complete, no EmptyCollection, no invented OG/FG/ABV,
  color or predicted volume. Also direct Brix and non-default supported
  method. With no gravity or only pre-boil volume: incomplete, null IBU,
  MissingBoilGravity. Missing AA alongside good hop: no partial IBU,
  exact actual exclusion. Preserve prior cold-only and unsafe cases.
- GREEN use existing CalculateBitterness instead of CalculateRecipeSummary
  when no usable fermentables but forwarded hops remain and volume safe.
  Preserve normalized volume and method, resolved SG/Brix including
  selected measurement precedence, timing, assumptions and diagnostics.
  Share bitterness status/exclusion handling with summary route. No
  bypass of incomplete flags or missing loss, no new formula or invented
  gravity. Do not call both calculators or change shared math/contracts.
- Update existing hops-only volume spy assertion to require direct
  bitterness (not an invalid empty-grist summary), same 20000 ml from
  22000 minus 2000, one call and no summary; unsafe calls neither.
  Preserve all unrelated assertions. Report RED behavior separately from
  updated call routing assertions.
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
Capture stdout/stderr under .artifacts/forecast-hops-only-697/ per run.
Report files, commands, CPU, parallelism, elapsed, exit codes, TRX counters,
focused evidence, gaps, cleanup and evidence retained. Stop all writes/commands
before RESULT then scripted wait. Codex owns only ignored
.artifacts/phase2-697-prep/ for planning from committed HEAD while running.

File protocol: RESULT is a state, not DONE. Use result.outcome="completed"
on success ("incomplete" or "blocked" otherwise), result.message (not
summary), result.commands_stopped=true and exact result.report_path.
Wait using scripted monitor.

## Codex review 700 — P2-FORECAST-HOPS-ONLY-C1
Test fixture correction only. No production edits. Keep original scope,
plan, report and gates; append C1 evidence in same report. Use fresh
.artifacts/forecast-hops-only-701/ and Codex prep .artifacts/phase2-701-prep/.
- Only change BrewSessionForecastInputsTests.cs and append report.
  SpyRecipeCalculator.SummaryCallCount is never incremented, so the
  five new zero checks cannot detect a double call. RED: extend existing
  Forecast_with_preboil_volume_and_attenuation_derives_gravity_and_computes_ibu_fg_abv_invariantly
  (valid malt + hop) to assert SummaryCallCount == 1 and
  BitternessCallCount == 0 at spy boundary. Confirm expected 1 actual 0.
  GREEN increment SummaryCallCount in spy CalculateRecipeSummary alongside
  LastSummaryRequest assignment. Keep all prior assertions. Repeat gates.
  In report append accurate final git diff --numstat counts for all three files to supersede initial diff stats.
  RESULT outcome completed, message, commands_stopped true, then wait.
