# Phase 2 | BRE-04/05 bind stock policy and replacement facts to the actual ingredient

Scope ed4d309aa452 #7-8. Read docs/requirements/ai_first_homebrewing_architecture_spec.md
(household stock, examples A/B/E), docs/decisions/2026-10-07-{fresh-start,product-clarifications}.md
(physical stock, unknown alpha), docs/architecture/schema/modules/{04-recipes-plans,05-inventory,06-brewing}.md,
docs/superpowers/specs/2026-12-14-brew-session-usage-forecast-timeline-design.md and current tool card.
Allowlist server/src/BrewBotApp.Infrastructure/Repositories/BrewSessionUsageWriteRepository{,.Helpers,.Corrections}.cs,
server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewSessionUsage{AutoRecalculationTests,WriteReplayTests,IngredientIdentityTests}.cs
(new test file optional; reuse real write fixture, partial test class OK),
docs/agent-tools/sessions/usage-and-analysis.md and docs/superpowers/reports/2026-12-23-usage-ingredient-identity-antigravity.md.

RED -> GREEN, exercise real repository paths. Preserve authorization, version checks, idempotency,
lock order, transaction atomicity, recalculation and history. No new API parameters or schema.
1. AssumedAvailable record: resolve canonical identity from explicit ID or owned current frozen line.
Do not transfer line permission across identities. Mismatch between a canonical line and supplied ID
=> InvalidRequest CanonicalIngredientId. Missing foreign line remains NotFound PlanIngredientId.
Global canonical must exist when supplied/resolved (NotFound CanonicalIngredientId before FK).
Evaluate owner policy for resolved ID even if command omitted ID; Tracked vetoes, AssumedAvailable allows,
otherwise only the matching explicit AssumedAvailable plan line authorizes. No canonical-less line
can confer permission to an unrelated ID; no match/permission => Conflict StockMode.
Persist resolved ID on usage and immutable revision. Remain stock-free (no inventory transaction
or allocation), correct result and exact replay. Preserve explicit owner policy independent of other owners.
Project necessary fields only. Keep tracked record/association behavior unchanged.
Tests: salt line + malt ID denied, omitted canonical uses salt and honors explicit tracked override;
owned user policy vs other owner; unknown ID; no writes on failures. Update valid fixtures with actual canonical rows.
2. Replacement snapshot: for ALL package-derived properties prefer explicit patch (incl explicit null
where allowed), else B's value INCLUDING null. No fallback to old A except same-package ordinary edit
and common event fields (occurred time and notes). Preserve paired basis checks, original immutable
revision, canonical-at-use, both ledger effects and warning behavior on replay. A hop 12% to B unknown
=> null AA, UnknownHopAlphaAcid and no invented IBU. Explicit 14% wins; B known wins without patch.
Cover nullable manufacturer, form, crop, color/extract/basis, moisture, concentration/basis, density, state;
retain A data on ordinary partial edit. No change to plan or usage accounting algorithm, forecast,
plan reassignment, reservation choice, GET, confirmation, unrelated files, or other review items.
Update tool card for observable semantics and errors. Record exact red failures and final evidence.
Base 7b608e110f0ba42fce425885bb83eb749e09fc64. Follow AGENTS.md and GEMINI.md. Final gates:
dotnet tool restore
dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore
dotnet csharpier format .
./scripts/check-code-style.ps1
git diff --check
git status --short
dotnet build server/BrewBotApp.slnx -c Release -m
dotnet test server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj -c Release --no-build --logger trx --results-directory <unique> -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0
One final build after last edit. No affected GET or schema, no integration or DB runs.
Capture stdout/stderr under .artifacts/usage-497/ per run. Report files, commands,
exit codes, CPU, parallelism, elapsed, current TRX counters, RED causes, limitations,
cleanup, evidence retained for acceptance, confirmation commands/writes stopped.
No weakening tests. Stop commands/writes before RESULT then scripted wait.
