# Brew session detail profile data plan

**Goal** — compute and verify the table contents for a future `brew-session-detail-v1` persistent GET profile. This bounded step prepares the data contract and SELECT projections.

**Baseline** — `6a2f241e0f41eae294ec7e45a3fd462ced9d9a9a` on `feat/application`. Antigravity uses the current file session. Codex owns RED tests, acceptance and commit.

[Accepted fixtures](2026-11-30-brew-session-detail-fixtures.md) · [Accepted batch](2026-11-30-brew-session-detail-fixture-batch.md) · [Brewing schema](../../architecture/schema/modules/06-brewing.md) · [Domain operations](../../architecture/schema/modules/01-identity.md#domain_operation) · [GET policy](../../decisions/2026-10-11-targeted-integration-tests.md)

## PREP-BREW-DETAIL-01C

Create three small components scoped to the candidate dataset:

- `BrewSessionDetailFixtureEncoder` provides `EncodeOperation(DomainOperationRow)`, `EncodeStep(BrewSessionStepRow)`, `EncodeUsage(BrewIngredientUsageRow)` and `EncodeRevision(BrewUsageRevisionRow)`, returning `string`. Protect each against a null row with `ArgumentNullException`. Use the existing `DeterministicRowEncoder` and all persisted fields in physical catalogue order: 22 operation, 20 step, 13 usage and 29 revision columns. The parameter list describes the exact physical schema in the frozen tests. Normalize non-null `ConfirmationCallbackDigest` bytes into invariant lowercase hexadecimal before passing them to the shared encoder. Keep null as null, and encode non-null empty bytes as empty text. The baseline encoder remains as committed.
- `BrewSessionDetailFixtureProfileData.ComputeTableManifests()` returns `IReadOnlyList<ReadTableManifest>` composed from accepted `BrewPlanResourcesFixtureProfileData.ComputeTableManifests()`, both baseline and detail `CreateOperations()` and accepted detail steps/usages/revisions. Its second entry point, `Compose(IReadOnlyList<ReadTableManifest> predecessor, IEnumerable<DomainOperationRow> operations, IEnumerable<BrewSessionStepRow> steps, IEnumerable<BrewIngredientUsageRow> usages, IEnumerable<BrewUsageRevisionRow> revisions)`, computes the same result shape for a caller's materialized PostgreSQL rows. All five inputs are required. The predecessor must contain 22 distinct table names, including `domain_operation` and excluding the three new table names. Reject an invalid shape with `ArgumentException`. Return 25 table manifests ordered by `TableName` ordinally. Pass through the unchanged 21 table manifests. Compute the four replacements/additions via SHA-256 over UTF-8 of the ordinally sorted encoded rows joined by LF, with no terminal LF. Use lowercase hex. The expected counts are `domain_operation` 8, `brew_session_step` 3, `brew_ingredient_usage` 5, `brew_usage_revision` 6. When composing live rows, record their actual counts and hashes, including any drift. Never fill them from fixture data.
- `BrewSessionDetailFixtureQueries.Operations(BrewBotDbContext)`, `Steps(...)`, `Usages(...)` and `Revisions(...)` return typed `IQueryable<T>` for the respective rows, without executing. Use `AsNoTracking()` and an explicit scalar `Select` into the existing row type. The projections read every persisted scalar field from the one specified table. They include all owners so the manifest covers the full fixed store. Reject a null context with `ArgumentNullException` and leave the context lifetime to the caller. No joins, predicates, tracking, full navigation graphs or database connections are needed to translate the projections.

Expected manifests preserve the exact final `CurrentRevisionId` selected on each fixture header: revisions 2, 3, 5, 6 and null. History contains the earlier positive revision even when the current one is void. There is no query of actual ingredient visibility in this step. Existing preflight, profile registry, manifests, settings, CLI and live DB are outside the task. Profile registration will be separate because the two predecessor source fingerprints include registry and fingerprint-helper bytes. Their table data hashes must remain compatible through registration.

## Files and ownership

Codex creates compiling empty scaffolds in the new implementation files and writes `server/tests/BrewBotApp.Infrastructure.Tests/Postgres/BrewSessionDetailFixtureProfileDataTests.cs`. Tests derive expected persisted fields independently from the schema and expected rows from accepted factories. They assert byte encoding and drift, complete untracked SQL projections, source table compatibility, exact manifest hashing and invalid shape handling. Accepted fixture data, tests, plan and RED report are frozen at handoff.

Antigravity may edit only:

- `server/tests/BrewBotApp.TestSupport/Fixtures/Reads/BrewSessionDetailFixtureEncoder.cs`
- `server/tests/BrewBotApp.TestSupport/Fixtures/Reads/BrewSessionDetailFixtureProfileData.cs`
- `server/tests/BrewBotApp.TestSupport/Postgres/Reads/BrewSessionDetailFixtureQueries.cs`
- `docs/superpowers/reports/2026-11-30-brew-session-detail-profile-data-antigravity.md`

The tests use a disconnected Npgsql context for SQL translation. Normal GET and mutating integration selection is empty because this step changes no reachable reader or schema. A later registered-profile task must run existing affected GET readers against the current persistent profile with the reader preflight. Data load remains separately authorized.

## Verification

1. Codex runs the new tests against the scaffolds and records behavioral RED before publishing the assignment. [Confirmed RED](../reports/2026-11-30-brew-session-detail-profile-data-red-codex.md).
2. Run `dotnet tool restore`, `dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore`, `dotnet csharpier format .`, `powershell -File scripts/check-code-style.ps1` and `dotnet build server/BrewBotApp.slnx -c Release -m`.
3. Run `dotnet test server/tests/BrewBotApp.Infrastructure.Tests -c Release --no-build --no-restore --filter 'FullyQualifiedName~BrewSessionDetailFixtureProfileDataTests|FullyQualifiedName~BrewSessionDetailFixtureDataTests|FullyQualifiedName~BrewSessionDetailFixtureBatchTests|FullyQualifiedName~BrewPlanResourcesFixtureProfileTests' -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`. Keep logs under `.artifacts/`. Report the actual commands, timings, counts, concurrency, and cleanup. Confirm all writes and commands have stopped before RESULT.
