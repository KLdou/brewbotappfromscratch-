# PREP-PLAN-RESOURCES-01B — disconnected composition and scalar projections

Prerequisite accepted A: `a5b85720ee03e5ad80c8332b17d4ab45cd774a66`. Follow original resource
design, requirements35–39, accepted schema/models, collaboration/test-first and targeted GET
policy. Scope is one unregistered22-table candidate plus four read projection builders; it is
neither active-profile registration nor approval to touch a database.

Implementer editable files only:

- `server/tests/BrewBotApp.TestSupport/Fixtures/Reads/BrewPlanResourcesFixtureProfileData.cs`
- `server/tests/BrewBotApp.TestSupport/Postgres/Reads/BrewPlanResourcesFixtureQueries.cs`
- `server/tests/BrewBotApp.TestSupport/Fixtures/Reads/BrewPlanResourcesFixtureComposition.md`
- optional extra tests `server/tests/BrewBotApp.Infrastructure.Tests/Postgres/BrewPlanResourcesCompositionAdditionalTests.cs`
- stopped report `docs/superpowers/reports/2026-10-15-plan-resources-fixture-composition-luna.md`

Codex owns frozen `Postgres/BrewPlanResourcesFixtureCompositionTests.cs` and
`Postgres/BrewPlanResourcesFixtureProjectionTests.cs`, and supplies compiling empty candidate /
ID-only query scaffolds. Derive implementation from the intended behavior, not hard-coded test
answers. Preserve A factories/IDs/encoders, all old factories, source fingerprint helper, selector,
manifest files, schema/model, settings, maintenance tooling, existing GET tests and dependencies.

Static candidate API: `CreateBrewPlanIngredients():IReadOnlyList<BrewPlanIngredientRow>` returns
fresh full old16 + new5 facts, no duplicates or mutation bleed. `ComputeTableManifests()` returns
the accepted18-table set, replacing only brew_plan_ingredient with the full21-row manifest and
adding exactly brew_plan_equipment8, water_profile2, brew_plan_water8, brew_plan_water_addition5.
All22 table names unique and sorted ordinal. Preserve every old fact and every unchanged hash.
Reuse accepted codecs. Hash full encoded rows sorted ordinal, UTF8/LF/no trailing LF. Never
substitute the new-only5ingredient hash for the full21 or produce duplicate manifest entries.
Use A directly for the four new datasets; artificial pass-through factory methods are unnecessary.
This pure utility does not read snapshots/configuration, register a profile or open a connection.

Static `BrewPlanResourcesFixtureQueries` has typed `Equipment`, `WaterProfiles`, `WaterGroups`,
`WaterAdditions(BrewBotDbContext)` methods returning IQueryable of the corresponding persistence
row. Null context => ArgumentNullException. Use AsNoTracking and explicit scalar Select before
materialization: every16/16/37/7 persisted scalar maps from its same-named field, no navigations.
One table, no joins/filters/limits/calculation/write/connection-opening. This inventories complete
fixed tables for a future profile; it is not a client query and must not take an actor argument.
The future profile caller imposes deterministic hash ordering. Existing profile remains closed;
provenance/manifest registration is a separate reviewed step because modifying that closure would
invalidate source fingerprints even when old content is unchanged.

Acceptance: exact22 names/counts, preserved old16rows and all unaffected17manifests, independent
full21ingredient hash, four exact new manifest facts, fresh mutable rows and culture invariance.
Real pinned Npgsql query translation validates all scalar columns and bindings, one SELECT/table,
no filtering/navigation/tracking, plus null argument behavior. Disconnected SQL translation is
not physical PostgreSQL proof. No active/shared GET path changes, so no integration suite is
selected and no DB connection is authorized in B.

Gates: tool restore; solution style IDE0011/IDE0009/IDE1006 --no-restore; CSharpier format .;
scripts/check-code-style.ps1; final solution Release build --no-restore bare-m. Then Infrastructure
Release/net10.0 --no-build --no-restore, CPU/xUnit0, filter:
`FullyQualifiedName~BrewPlanResourcesFixtureCompositionTests|FullyQualifiedName~BrewPlanResourcesFixtureProjectionTests|FullyQualifiedName~BrewPlanResourcesFixtureCoreTests|FullyQualifiedName~BrewPlanFixtureProjectionTests`
(plus any extra tests). Record actual counts, elapsed time and logical CPUs; do not run GET,
mutating or round-trip suites. Do not claim database behavior from translation. Report all writes
and commands stopped; no commit/push/merge. Clean only new step-owned resources. All previously
rejected cleanup paths, including all five plan-resources-core directories, remain untouched.

Next separately: typed insert batch, recoverable profile/maintenance wiring and exact profile-aware
GET fixture expectations, explicit approval of concrete maintenance, then client resource query
RED/implementation/future tool card. B neither implements nor grants execution of those steps.
