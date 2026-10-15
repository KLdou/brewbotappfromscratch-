# Saved-plan resource fixture batch implementation plan

> **For agentic workers:** Use subagent-driven-development for this bounded task. Repository
> roles override skill defaults: primary checkout, Luna High implements, Codex tests/reviews/commits.

**Goal:** PREP-PLAN-RESOURCES-01C prepares exactly28 typed fixture INSERT commands without
connecting to or changing a database.

**Architecture:** A fresh disconnected NpgsqlBatch carries only the accepted A resource facts.
The later reviewed updater supplies identity checks, inventory, transaction, execution and recovery.
No active profile, manifest publication or maintenance wiring belongs to this factory step.

**Tech stack:** SDK10.0.401, net10.0, Npgsql10.0.3, EF10.0.12 model metadata, xUnit2.9.3.
**Spec:** [saved plan resource sections](../specs/2026-10-15-brew-plan-resources-design.md).
Accepted dependencies: A a5b85720ee03e5ad80c8332b17d4ab45cd774a66 and
B55f9ebb905b5bd46fdfe5662287051de72a06324. Read the original requirements35–39,51–54,
fresh-start/UI decisions, AGENTS/GEMINI, collaboration and targeted-integration policy.

## Global constraints and review focus

Primary checkout feat/application; one active implementer, no worktrees or worker-spawned agents.
Preserve all accepted facts/codecs/IDs and current18-table profile, settings, fingerprints,
manifests, models/schema/dependencies, old batch/updater and client contracts. No DB access,
execution, SELECT/DML suite, migration, grant, create/drop, parent update/unfreeze or profile wiring.
No secret/configuration reads, actor input, fallback, commit/push/merge by implementer.
Never retry any earlier cleanup-rejected resources; record retention rather than bypass policy.

Review complete physical scalar/type coverage; all nullable facts versus known0; dependency/ID
ordering; safe parameter binding without conflict suppression; fresh ownership/disposal and no
hidden database/configuration side effects. SQL object construction is not PostgreSQL proof.

## Task 1: Codex tests and actual RED

- [x] Integrate/reconcile the ignored C draft after accepted/committed B, while Codex owns source.
- [x] Create frozen `server/tests/BrewBotApp.Infrastructure.Tests/Postgres/BrewPlanResourcesFixtureBatchTests.cs`.
- [x] Supply compiling interface/concrete returning only an empty new NpgsqlBatch; no real commands.
- [x] Run style/build and actual behavioral RED; record results in
  `docs/superpowers/reports/2026-10-15-plan-resources-fixture-batch-red-codex.md`.

Tests name real required breaks: omitted/extra commands, wrong scalar/owner/revision/value/type,
invented null values, missing parameters, reordered dependencies, mutation leaking across calls.
One disconnected/default-barrier control can already pass; setup/compiler failures are not RED.

## Task 2: Luna High bounded implementation

Exact editable paths:

- `server/tests/BrewBotApp.TestSupport/Postgres/Reads/IBrewPlanResourcesFixtureBatchFactory.cs`
- `server/tests/BrewBotApp.TestSupport/Postgres/Reads/BrewPlanResourcesFixtureBatchFactory.cs`
- `server/tests/BrewBotApp.TestSupport/Fixtures/Reads/BrewPlanResourcesFixtureBatch.md`
- optional `server/tests/BrewBotApp.Infrastructure.Tests/Postgres/BrewPlanResourcesBatchAdditionalTests.cs`
- stopped report `docs/superpowers/reports/2026-10-15-plan-resources-fixture-batch-luna.md`

The interface has `NpgsqlBatch CreateBatch()`. Concrete class implements it, with no constructor
dependencies/configuration. Every call returns a fresh batch, commands and parameters. Connection
and Transaction are null; EnableErrorBarriers=false. No execution, connection creation/opening,
DI registration, CLI or updater changes. Keep static/private helpers proportionate.

Exactly28 one-row parameterized INSERTs in this fixed order, each table ordered by literal ID:
2water_profile,8brew_plan_equipment,8brew_plan_water,5brew_plan_ingredient,
5brew_plan_water_addition. Consume only `BrewPlanResourcesFixtureData.Create*` new facts;
never insert combined21ingredients or existing source equipment/powers/roots/revisions. No root
freeze changes. All accepted source/parent references already belong to the predecessor.

Use explicit complete physical column lists in16/16/37/31/7 order and matching named parameter
placeholders. Identifiers are fixed source literals; no data interpolated into SQL, wildcard,
ON CONFLICT/upsert, RETURNING, second statement or calculation/default substitution. Give every
parameter its explicit NpgsqlDbType: Guid=>Uuid, string=>Text, decimal=>Numeric, int=>Integer,
long=>Bigint, DateTimeOffset=>TimestampTz, unwrapping nullable types. Null values=>DBNull.Value.
Preserve exact fixed decimals, known0, UTC timestamps, canonical units and owner/revision IDs.
Ingredient3.Stage=WaterTreatment; its linked group Kind=Sparge. Do not repeat the rejected old
stage expectation. Fresh batch must survive unrelated caller mutation/disposal of an earlier one.

Gates: `dotnet tool restore`; `dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011
IDE0009 IDE1006 --no-restore`; `dotnet csharpier format .`; `scripts/check-code-style.ps1`;
final `dotnet build server/BrewBotApp.slnx -c Release --no-restore -m`. Then Infrastructure only,
Release/net10.0 --no-build --no-restore, CPU/xUnit0, filter
`FullyQualifiedName~BrewPlanResourcesFixtureBatchTests|FullyQualifiedName~BrewPlanResourcesFixtureCoreTests|FullyQualifiedName~BrewPlanResourcesFixtureCompositionTests|FullyQualifiedName~BrewPlanFixtureBatchFactoryTests`
(plus any added tests). Record actual counts/exit/elapsed/processors. No GET/integration suite
selected because no active database read path/schema change. Live insert/constraint/ACL proof
remains pending later separately approved maintenance. Report changed files, limits and exact
cleanup outcomes; stop all writes/commands before return. No edits to frozen tests.

## Task 3: Codex independent acceptance

- [x] Check stopped report, actual full diff, protected/frozen hashes and original requirements.
- [x] Request one independent task-scoped code review; fix material gaps with max3 family rounds
  (one correction used in A); do not silently expand scope or switch models.
- [x] Run relevant independent final build/tests; compare code behavior beyond green tests.
- [x] Clean only verified C-owned artifacts or record policy rejection, retaining needed evidence.
- [ ] Focused Conventional Commit and hash in exchange before next handoff. Preserve user files.

Next separate step: reviewed recoverable profile/maintenance wiring with exact predecessor
inventory and source provenance plus profile-aware GET expectations. Prepare its concrete code
before requesting approval to update the existing GET store. Current4table counts remain unknown,
not assumed0; unknown/mixed state must fail closed. No existing database deletion is authorized.

## Documentation evidence

Context7 first resolve failed with an unexpected search error; retry resolved `/websites/npgsql_doc`,
then actual query returned [NpgsqlBatch API](https://www.npgsql.org/doc/api/Npgsql.NpgsqlBatch.html),
[batch-command API](https://www.npgsql.org/doc/api/Npgsql.NpgsqlBatchCommand.html) and
[typed parameters](https://www.npgsql.org/doc/api/Npgsql.NpgsqlParameterCollection.html).
It documents optional null connection/transaction, typed parameters and default error barriers=false.
Corpus is current, not a pinned10.0.3 snapshot; real compiled tests against the repository pins
must verify API compatibility. No fallback browsing was needed after the successful retry.
