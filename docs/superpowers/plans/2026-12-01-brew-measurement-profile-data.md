# Brew measurement profile data implementation plan

**Task** — `PREP-MEASURE-GET-01B` on `feat/application`, baseline `ec525a24db7f994d33d8afb9ae9460bf9c223d5e`.

**Goal** — build the expected table manifests and the SQL projections needed to compare a future measurement fixture profile with observed PostgreSQL rows.

**Architecture** — compose the current 25-table session-detail manifest with four measurement tables and replace its `domain_operation` digest. Use the existing deterministic encoding and the existing full operation projection. The new queries are deferred, explicit scalar projections. Antigravity owns behavioral tests and RED → GREEN. Codex owns independent acceptance and the commit.

**References** — [accepted fixture data](2026-12-01-brew-measurement-fixtures.md), [fixture acceptance](../reports/2026-12-01-brew-measurement-fixtures-acceptance-codex.md), [previous profile contract](2026-11-30-brew-session-detail-profile-data.md), [brewing schema](../../architecture/schema/modules/06-brewing.md#brew_measurement), [operation schema](../../architecture/schema/modules/01-identity.md#domain_operation), [targeted verification policy](../../decisions/2026-10-11-targeted-integration-tests.md).

## Encoder and projections

Create public static `BrewMeasurementFixtureEncoder` with `EncodeMeasurement(BrewMeasurementRow)`, `EncodeRevision(MeasurementRevisionRow)`, `EncodeCorrection(MeasurementCorrectionRow)` and `EncodeSelection(BrewMeasurementSelectionRow)`, each returning `string`. Each rejects a null row with `ArgumentNullException`. Use `DeterministicRowEncoder.EncodeRow` with all persisted scalar fields in the documented physical order. The tables have 8, 26, 13 and 9 fields respectively. Preserve nulls, `DateOnly`, UTC-normalized `DateTimeOffset`, exact decimal values and booleans. Encode the final stored measurement header, including its actual `CurrentRevisionId`. Reuse `BrewSessionDetailFixtureEncoder.EncodeOperation` for the complete 22-field operation shape.

Create public static `BrewMeasurementFixtureQueries` with `Measurements(BrewBotDbContext)`, `Revisions(BrewBotDbContext)`, `Corrections(BrewBotDbContext)` and `Selections(BrewBotDbContext)`. Each returns the corresponding typed `IQueryable<T>`, checks for a null context with `ArgumentNullException`, and performs `AsNoTracking()` with an explicit scalar `Select` into the same existing row type. Include every persisted scalar column from its one table. These are inventory queries for the complete fixed store, across all owners and all history. Use no predicates, joins, ordering, tracking or navigation loads. Leave context and connection ownership with the caller. The future registered profile will reuse `BrewSessionDetailFixtureQueries.Operations(context)` for the full `domain_operation` projection.

## Manifest contract

Create public static `BrewMeasurementFixtureProfileData`. `ComputeTableManifests()` returns `IReadOnlyList<ReadTableManifest>` from `BrewSessionDetailFixtureProfileData.ComputeTableManifests()`, the four accepted `BrewMeasurementFixtureData` row factories, and the concatenation of `ReadFixtureData.CreateOperations()`, `BrewSessionDetailFixtureData.CreateOperations()` and `BrewMeasurementFixtureData.CreateOperations()`.

The second entry point accepts supplied rows and makes no database calls.

```csharp
public static IReadOnlyList<ReadTableManifest> Compose(
    IReadOnlyList<ReadTableManifest> predecessor,
    IEnumerable<DomainOperationRow> operations,
    IEnumerable<BrewMeasurementRow> measurements,
    IEnumerable<MeasurementRevisionRow> revisions,
    IEnumerable<MeasurementCorrectionRow> corrections,
    IEnumerable<BrewMeasurementSelectionRow> selections
);
```

Reject null for each argument with `ArgumentNullException`. The predecessor must have 25 entries with distinct, nonblank ordinal table names, one `domain_operation`, and none of the four measurement table names below. A null entry, duplicate name, wrong count, missing operation table or candidate name collision produces `ArgumentException` on `predecessor`. Keep the other 24 predecessor entries, including whatever observed counts and hashes they carry. Replace `domain_operation` and add the four new entries. Return all 29 entries ordered by `TableName` ordinally.

For each replacement or addition, encode the exact supplied rows, sort the encodings ordinally, join them with LF and no terminal LF, and hash the UTF-8 bytes with SHA-256 in lowercase hexadecimal. Use the actual row count, including zero. Preserve duplicate supplied rows in the count and hash. `Compose` must surface actual drift in its outputs, including added or missing rows and a changed persisted field. `ComputeTableManifests()` must reproduce the following values. Codex independently derived these from the accepted fixture tables and confirmed the operation encoding against the predecessor's committed eight-row digest.

| Table | Rows | Content SHA-256 |
| --- | ---: | --- |
| `brew_measurement` | 10 | `666304884b026710fe4c908df68419229a673ce7c0d489ad2156a546585ac05a` |
| `brew_measurement_selection` | 3 | `1d13fed1be8782a3d73edd5abaedd0c0e4ec49aa62a5c7aa50d48ae89e17ee00` |
| `domain_operation` | 22 | `e7db69f57dcce625d50e8fc53df6b6121776663dcd52494ebdc28ae3b472376b` |
| `measurement_correction` | 4 | `861efb3ec8df378fb24cacf33d99c96fe04881b77a9349162a0cf44c0f1bf4c1` |
| `measurement_revision` | 11 | `b707ff734f4e40a78e9bd8a9bbf7fead84060913036e46dd5decc6f1e1feb589` |

## Test-first handoff and write scope

The following files form the complete executor allowlist.

- `server/tests/BrewBotApp.TestSupport/Fixtures/Reads/BrewMeasurementFixtureEncoder.cs`
- `server/tests/BrewBotApp.TestSupport/Fixtures/Reads/BrewMeasurementFixtureProfileData.cs`
- `server/tests/BrewBotApp.TestSupport/Postgres/Reads/BrewMeasurementFixtureQueries.cs`
- `server/tests/BrewBotApp.Infrastructure.Tests/Postgres/BrewMeasurementFixtureProfileDataTests.cs`
- `docs/superpowers/reports/2026-12-01-brew-measurement-profile-data-antigravity.md`

- [ ] Write behavioral tests and compiling scaffolds. Test the five fixed row counts and digests, 29 sorted names, and exact pass-through of predecessor entries against the checked-in session-detail manifest. Derive encoder column expectations from the schema and use representative rows with distinct values or nulls to detect omissions and reordering. Include a date-only and an instant measurement, decimal scale normalization, and a void revision. Build and record assertion RED for encoder output, manifest composition and SELECT projections. A broken build, translation throwing from a scaffold, or an unreachable database is insufficient RED. Use a valid but deliberately incomplete projection or empty manifest scaffold for the assertions.
- [ ] Test `Compose` with reordered supplied rows, a changed field, missing and extra rows, an empty table and a changed observed operation. Assert the right counts/digests change and that differences never fall back to fixture data. Cover every null argument and invalid predecessor shape. Include a deliberately changed predecessor count/digest for an unchanged table and assert it passes through.
- [ ] Use a disconnected Npgsql context for SQL translation. For all four queries assert table identity, every physical scalar column, explicit untracked projection and absence of joins and row filters. Verify the connection stays closed and a null context fails with the specified argument error. Compare columns with the checked-in definitions or independent explicit expected names. Keep the existing operation encoder and query unchanged.
- [ ] Implement the components and run the final gates below in order. Preserve the same tests from RED to GREEN. Record exact commands, exit codes, counts, timings, CPU and concurrency, selected check scope, changed files and cleanup. Preserve evidence needed for independent acceptance under ignored `.artifacts/`. Stop commands and writes before reporting completion.

```powershell
dotnet tool restore
dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore
dotnet csharpier format .
powershell -NoProfile -NonInteractive -File scripts/check-code-style.ps1
dotnet build server/BrewBotApp.slnx -c Release -m
dotnet test server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj -c Release -f net10.0 --no-build --no-restore --filter 'FullyQualifiedName~BrewMeasurementFixtureProfileDataTests|FullyQualifiedName~BrewMeasurementFixtureDataTests|FullyQualifiedName~BrewMeasurementFixtureBatchTests|FullyQualifiedName~BrewSessionDetailFixtureProfileDataTests' -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0
git diff --check
```

Selection is zero integration scenarios. The new projections are disconnected and have no active profile caller. Profile registration, source fingerprints, manifest assets, shared reader preflight, CLI, database access and fixture rollout, schema changes, Application queries and tool cards are outside the assignment. Preserve existing local changes. Codex reviews and stages only the approved task files after handoff.
