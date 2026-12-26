# P2-FORECAST-TIMING | BRE-12 ed4d309aa452 #10

Primary checkout feat/application, base recorded in READY. Read AGENTS.md, GEMINI.md,
docs/agent-{file-protocol,collaboration}.md, docs/decisions/2026-10-07-product-clarifications.md
128–141, docs/superpowers/specs/2026-12-14-brew-session-usage-forecast-timeline-design.md,
docs/superpowers/reports/2026-12-24-forecast-sources-audit-acceptance-codex.md and tool card.
No commit, merge, push, agent launch. Context7 first for library questions per AGENTS.
Only edit these paths:
- server/src/BrewBotApp.Application/Recipes/HopStepTiming.cs (if needed expose pure rules)
- server/src/BrewBotApp.Application/BrewSessions/BrewSessionActualForecastCalculator.cs
- server/src/BrewBotApp.Application/BrewSessions/Models/Results/BrewSessionForecastSourceContext.cs
- server/src/BrewBotApp.Infrastructure/Repositories/BrewSessionAnalysisReadRepository.cs
- server/tests/BrewBotApp.Application.Tests/BrewSessions/BrewSessionActualForecastCalculatorTests.cs
- server/tests/BrewBotApp.Application.Tests/BrewSessions/BrewSessionForecastInputsTests.cs
- server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewSessionAnalysisReadRepositoryTests.cs
- server/tests/BrewBotApp.Get.IntegrationTests/Queries/BrewSessionAnalysisReadTests.cs
- docs/agent-tools/sessions/usage-and-analysis.md
- docs/superpowers/reports/2026-12-26-forecast-timing-antigravity.md

## Contract and tests
No schema/fixtures, actual-result writer, form parser, recipe/plan behavior changes,
corrections or reference lookup changes. Preserve query count and caller contracts.
Use only actor/plan/frozen revision rows. Replace guessed global Timed name "Boil" and
unordered First with ordered Position,Id linked candidates and their own ParentStepId.
Follow BrewPlanAdaptationQueries:1991-2027: shared HopStepTiming explicit duration
including 0 before parent minus relative offset; no offset -> parent duration;
offset > parent -> unresolved, continue to first duration-bearing candidate.
Temperature from SAME candidate then own parent via helper (range mean, one endpoint).
No fallback across steps or revisions. No per-usage SQL. Never subtract offset twice.
Use planned timing only, label provenance as plan (not measured), actual usage IDs.
Only Boil and Whirlpool contribute hot-side IBU (BrewPlanValidation AllowedStages;
adaptation:1698-1755); Fermentation/Packaging not boil even with positive duration,
no new DryHop token. Unlinked/ambiguous stage is not evidence of zero bitterness.
Test unsupported stages separately. Missing timing is not 0. Explicit boil 0 valid;
whirlpool time must be positive. No inferred 85 C. MissingWhirlpoolTemperature
(shared code) when absent; incomplete, null predicted IBU and unique exclusion for
unusable hot-side hops; preserve independent metrics. No false incomplete from
known cold-side usage alone. Test mixed, same-name steps, non-English names, two
parents, unusable first candidate, foreign plan/revision, offsets equal/excess,
temperature precedence and unknowns with real shared calculator and repository.
Capture hop request separately from final IBU; compare Russian and English labels.
Preserve explicit inputs/selected measurements, frozen comparisons, #11.
Treat Mash, WaterTreatment, Other, missing and unrecognized stages as unresolved (not boil),
diagnose by usage ID and mark incomplete. For Boil and Whirlpool include planned seconds
and if used, temperature in invariant assumptions keyed to usage; never invent measured timing.
Example: Кипячение parent 3600 s, child offset 3000 s => 600 s, regardless of other parents.

## Gates
Use separate unique log/TRX paths under .artifacts/forecast-timing-575/. Record actual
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
One build after final edit. In parallel with both unit projects run only this affected GET:
dotnet test server/tests/BrewBotApp.Get.IntegrationTests/BrewBotApp.Get.IntegrationTests.csproj -c Release --no-build --filter GetScenario=sessions.forecast --logger trx --results-directory <unique-get> -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0
Existing SELECT-only profile; no admin, provisioning or writes, no other integration.
Report gaps in fixture coverage. For RED build Release -m, then same unit commands with
--filter "FullyQualifiedName~BrewSessionForecastInputsTests|FullyQualifiedName~BrewSessionAnalysisReadRepositoryTests|FullyQualifiedName~BrewSessionActualForecastCalculatorTests" and unique directories.
Capture stdout/stderr under .artifacts/forecast-timing-575/ per run. Report files, commands,
exit codes, CPU, parallelism, elapsed, current TRX counters, RED causes, limitations,
cleanup, evidence retained for acceptance, confirmation commands/writes stopped.
No weakening tests. Stop commands/writes before RESULT then scripted wait.
