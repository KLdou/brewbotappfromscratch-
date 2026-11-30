# APP-PLAN-GET-02 — saved plan resource query

**Goal** — expose equipment and water stored for one authorized plan revision through a separate Application query.

**Architecture** — a scoped Application service uses the shared query access service. A scoped repository uses the same `IUnitOfWork` and projects root, revision, equipment, water and linked saved ingredients. The query has a five-SELECT ceiling.

**Baseline** — `609b5650fa578ae1fd79ddcf995f3a0689227e8b`, `feat/application`, primary checkout. SDK 10.0.401, EF Core 10.0.12, Npgsql 10.0.3. The existing persistent reader has the verified `brew-plan-resources-v1` profile. The selected executor for this session is Antigravity, superseding older routing text in the design.

[Approved resource contract](../specs/2026-10-15-brew-plan-resources-design.md#read-contract) · [PostgreSQL rollout](../reports/2026-11-30-plan-resources-maintenance-execution-codex.md) · [Viewer data requirements](../../architecture/2026-10-07-ui-read-models.md) · [Test policy](../../decisions/2026-10-11-targeted-integration-tests.md)

## Contract and required behavior

- `IBrewPlanResourcesQueries.GetResourcesAsync(BrewPlanResourcesQuery, CancellationToken)`
  returns `QueryResult<BrewPlanResources>`. The scoped `BrewPlanResourcesQueries` constructor
  receives `IBrewPlanResourcesRepository` and `IQueryAccessService`. Check cancellation and
  trusted actor first. Then reject null query, empty plan ID, and explicitly empty revision ID
  with fields `query`, `BrewPlanId` and `RevisionId`, in that order. The base plan detail uses
  the same validation. The common validator contains pagination and ingredient selectors, so
  this three-field query does not need an unused dependency. Forward the trusted owner and
  original token and preserve repository errors.
- `IBrewPlanResourcesRepository.GetResourcesAsync(Guid ownerId, BrewPlanResourcesQuery,
  CancellationToken)` guards cancellation, empty owner and invalid direct arguments before I/O.
  Scope every root/revision/child/link SQL predicate by dependency context. Missing, foreign,
  hidden archived roots and missing, foreign or wrong-plan explicit revisions are the same
  `NotFound` shape. Use `BrewPlanReadGuard` to validate the exact root pointer and frozen
  context even when requesting an old revision. No latest-version fallback. Preserve separate
  root and selected recipe version IDs. Use ID equality for current/frozen flags.
- The compiled DTO scaffolds fix the contract under `BrewPlans/Models/`. `BrewPlanResourceContext`
  contains PlanId, RevisionId, RevisionNumber, PlanSourceRecipeVersionId, RevisionSourceRecipeVersionId,
  IsCurrent and IsFrozen. `BrewPlanEquipmentSnapshot` contains LinkId, EquipmentId, PowerId,
  Role, NameSnapshot, saved volumes, watts, stored heating/boil-off rates and CreatedAt.
  Sort equipment by ordinal Role then LinkId and preserve multiple roles using the same equipment.
- `BrewPlanWaterGroup` contains WaterGroupId, Kind, WaterProfileId, SourceName, VolumeMl,
  Source, Target, Predicted, TreatmentState, CalculationMethod, Notes, CreatedAt and Additions.
  `Source` holds typed six-ion ppm values plus `Ph`. `Target` holds six ranges with independently
  nullable `MinPpm`/`MaxPpm`. `Predicted` holds six nullable ppm values. Sort Mash then Sparge
  then WaterGroupId. Distinguish explicit zero, nullable values and partial ranges.
- Additions expose AdditionId/CreatedAt and the existing complete `BrewPlanIngredient` from the
  same revision. Reuse the existing identity mapper for canonical/declared kind. Source recipe
  provenance must agree with the selected revision. Each addition must link to a projected
  group and the exact projected ingredient from the owner/plan/revision. An ingredient line
  can only be added once. A missing or inconsistent link fails with `InvalidData/WaterAdditions`.
  Avoid silently dropping invalid links via an inner join. Sort by Position, IngredientId,
  AdditionId and keep unlinked plan ingredients out of this result. Projection errors use fields
  `RevisionId`, `Equipment`, `WaterGroups`, or `WaterAdditions` as applicable.
- All four child facts come from stored plan snapshots. No join to current Equipment, power or
  WaterProfile values, no current inventory lookup, no recalculation. Empty child lists follow
  successful scoped reads. Reuse scalar projections, no full entities, tracking, lazy loading,
  per-item SQL, or write commands. Do not fetch foreign records to diagnose invalid data.
  Existing `plans.list` and `plans.detail` contracts, shapes and budgets remain intact.

## Codex test-first work

Write the Application and PostgreSQL GET cases and disconnected registration check listed below.
Reuse the existing persistent GET fixture and SQL recorder. Expected values are constants from the
reviewed resource fixture design, independently asserted from actual PostgreSQL rather than loaded
from the fixture factory at runtime. Add `plans.resources` to `artifacts/reusable/get-test-scenarios.json`.
Freeze the tests and catalogue after actual RED failures from compiling contract scaffolds. Keep
invalid database/cross-owner row injection out of real fixtures. Useful extra corruption cases may
exercise a pure projection guard if an implementation seam is needed.
[Confirmed RED and frozen paths](../reports/2026-11-30-brew-plan-resource-queries-red-codex.md)

## Antigravity write scope

- `server/src/BrewBotApp.Application/BrewPlans/Queries/BrewPlanResourcesQueries.cs`
- `server/src/BrewBotApp.Infrastructure/Repositories/BrewPlanResourcesRepository.cs`
- Optional new `server/src/BrewBotApp.Infrastructure/Repositories/BrewPlanResourcesReadGuard.cs`
  and `server/tests/BrewBotApp.Infrastructure.Tests/BrewPlanResourcesReadGuardTests.cs` for a pure
  guard and explicit fail-closed cases. Keep projected context authoritative.
- `docs/agent-tools/README.md` and new `docs/agent-tools/plans/resources.md` for future
  `brew_plan_get_resources`, with arguments, units, nullability, examples, errors and ownership.
- `docs/superpowers/reports/2026-11-30-brew-plan-resource-queries-antigravity.md`.

Freeze the new DTOs and interfaces, `DependencyInjection.cs`, `PersistentGetFixture.cs`,
`BrewPlanResourcesQueriesTests.cs`, `BrewPlanResourcesRegistrationTests.cs`,
`BrewPlanResourcesReadTests.cs` and the named scenario catalogue after Codex prep. Report any
contract conflict outside the allowlist. Leave base query code, migrations, profile manifests,
fixtures, real settings/registry and unrelated workspace files untouched. No mutation, CLI
maintenance, admin connections, runtime tool registration, commit, merge or push.

## Verification and handoff

Restore tools, run solution style (`IDE0011 IDE0009 IDE1006 --no-restore`),
`dotnet csharpier format .`, `scripts/check-code-style.ps1` and one final
`dotnet build server/BrewBotApp.slnx -c Release --no-restore -m`. Run these project tests
concurrently against the same Release/net10.0 build with `--no-build --no-restore` and
`-- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`.

| Project | Filter |
| --- | --- |
| `server/tests/BrewBotApp.Application.Tests/BrewBotApp.Application.Tests.csproj` | `FullyQualifiedName~BrewPlan` |
| `server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj` | `FullyQualifiedName~BrewPlanResourcesRegistrationTests\|FullyQualifiedName~BrewPlanResourcesReadGuardTests\|FullyQualifiedName~BrewPlanQueriesRegistrationTests\|FullyQualifiedName~BrewPlanIngredientIdentityMapperTests` |
| `server/tests/BrewBotApp.Get.IntegrationTests/BrewBotApp.Get.IntegrationTests.csproj` | `GetScenario=plans.resources\|GetScenario=plans.list\|GetScenario=plans.detail` |

GET includes the new query and checks that adding scoped registrations preserves both existing plan
query paths. Use only the persistent `brew-plan-resources-v1` reader through both explicit
process-local file selectors at `.env.get-tests.local`, with no conflicting process or user
connection/generation/profile overrides. Verify SELECT-only preflight. Exclude unrelated GET and
all mutating/round-trip suites. Run `git diff --check` and keep raw evidence in
`.artifacts/brew-plan-resource-queries-antigravity/`. Record all test counts, commands, CPU,
concurrency, wall times, cleanup and remaining limits. Use Context7 first for new EF/Npgsql
documentation questions and cite official primary sources if coverage is unavailable. Publish
the stopped `RESULT` with the report and use scripted wait. Codex independently verifies the
behavior and scopes, removes exact step-owned evidence, and commits only reviewed files.
[Independent acceptance](../reports/2026-11-30-brew-plan-resource-queries-acceptance-codex.md)
