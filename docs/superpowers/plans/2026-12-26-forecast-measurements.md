# P2-FORECAST-MEASUREMENTS | BRE-12, ed4d309aa452 #9

Primary checkout feat/application, base recorded in READY. Read AGENTS.md, GEMINI.md,
docs/agent-{file-protocol,collaboration}.md, docs/decisions/2026-10-07-product-clarifications.md
128–141, docs/superpowers/specs/2026-12-14-brew-session-usage-forecast-timeline-design.md,
docs/superpowers/reports/2026-12-24-forecast-sources-audit-acceptance-codex.md and tool card.
No commit, merge, push, agent launch. Context7 first for library questions per AGENTS.
Only edit these paths:
- server/src/BrewBotApp.Application/BrewSessions/Models/Results/BrewSessionForecastMeasurement.cs (optional new typed measurement ID, revision ID and BrewMeasurementCorrectionInput)
- server/src/BrewBotApp.Application/BrewSessions/Models/Results/BrewSessionForecastSourceContext.cs
- server/src/BrewBotApp.Application/BrewSessions/Queries/BrewSessionAnalysisQueries.cs
- server/src/BrewBotApp.Application/BrewSessions/BrewSessionActualForecastCalculator.cs
- server/src/BrewBotApp.Infrastructure/Repositories/BrewSessionAnalysisReadRepository.cs
- server/src/BrewBotApp.Infrastructure/Repositories/BrewSessionAnalysisReadRepository.Measurements.cs (optional partial)
- server/tests/BrewBotApp.Application.Tests/BrewSessions/BrewSessionAnalysisQueriesTests.cs
- server/tests/BrewBotApp.Application.Tests/BrewSessions/BrewSessionForecastInputsTests.cs
- server/tests/BrewBotApp.Application.Tests/BrewSessions/BrewSessionForecastOptionsTests.cs
- server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewSessionAnalysisReadRepositoryTests.cs
- server/tests/BrewBotApp.Get.IntegrationTests/Queries/BrewSessionAnalysisReadTests.cs
- docs/agent-tools/sessions/usage-and-analysis.md
- docs/superpowers/reports/2026-12-26-forecast-measurements-antigravity.md

## Contract and required tests
User decision: explicit first, then current pre-boil measurements. Finish #9 only;
exclude timing #10, references #12, history #15, schema, grants, fixtures and shared formulas.
Use constructor-injected IBrewMeasurementCorrectionService.ComputeCorrection in Application.
Use only Calculated outcomes in supported units (SG or Brix, ml) within valid bounds;
never label measurements ExplicitInput. Keep attenuation and #11 unchanged. No N+1.
Test real calculation + unavailable corrections and provenance. Preserve existing tests.
No migrations, no fixture changes. Read BrewMeasurementRoleRules:43-49,
BrewActualResultWriter.Measurements.cs as reference only (do not invoke writer).
Project both roles in one bounded owner/session scoped query with current revisions,
strict identity and role compatibility. PreBoilGravity Density PreBoil BeforeAlcohol;
PreBoilVolume Volume PreBoil. Never choose unselected latest by time, void,
foreign, superseded or incompatible revision. No FG, post-boil or current recipe.
Prefer explicit gravity, otherwise corrected selected pre-boil gravity, then shared
derivation using explicit volume before selected normalized volume. Preserve unknowns
and identify which value and revision actually supplied each input. Diagnostics on
unusable selection; no hidden fallback raw refractometer value. Never persist corrections.
RED selection, newer unselected/void/foreign revision exclusion, correction vs raw,
overrides by field, no FG effect, archive and owner boundary, no writes, query count.

## Gates
Use separate unique log/TRX paths under .artifacts/forecast-measurements-571/. Record actual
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
--filter "FullyQualifiedName~BrewSessionForecastInputsTests|FullyQualifiedName~BrewSessionAnalysisReadRepositoryTests|FullyQualifiedName~BrewSessionAnalysisQueriesTests" and unique directories.
Capture stdout/stderr under .artifacts/forecast-measurements-571/ per run. Report files, commands,
exit codes, CPU, parallelism, elapsed, current TRX counters, RED causes, limitations,
cleanup, evidence retained for acceptance, confirmation commands/writes stopped.
No weakening tests. Stop commands/writes before RESULT then scripted wait.
