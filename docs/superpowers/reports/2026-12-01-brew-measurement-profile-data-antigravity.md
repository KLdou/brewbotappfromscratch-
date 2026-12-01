# Brew measurement profile data implementation report (`PREP-MEASURE-GET-01B`)

## Assignment

- **Task ID**: `PREP-MEASURE-GET-01B` — Measurement row encoding, manifest composition, and disconnected scalar `SELECT` projections
- **Executor**: Antigravity/Gemini
- **Worktree / Branch**: `D:\Projects\brewbotappfromscratch` on `feat/application`
- **Baseline Commit**: `ec525a24db7f994d33d8afb9ae9460bf9c223d5e`
- **Plan**: [2026-12-01-brew-measurement-profile-data.md](../plans/2026-12-01-brew-measurement-profile-data.md)

## Implemented Changes

Implemented deterministic measurement row encoding, manifest composition, four disconnected scalar `IQueryable<T>` projections, and independent behavioral tests in strict TDD (`RED -> GREEN`):

1. **Row Encoder (`BrewMeasurementFixtureEncoder`)** in [BrewMeasurementFixtureEncoder.cs](../../../server/tests/BrewBotApp.TestSupport/Fixtures/Reads/BrewMeasurementFixtureEncoder.cs):
   - `EncodeMeasurement(BrewMeasurementRow)` (8 fields), `EncodeRevision(MeasurementRevisionRow)` (26 fields), `EncodeCorrection(MeasurementCorrectionRow)` (13 fields), and `EncodeSelection(BrewMeasurementSelectionRow)` (9 fields).
   - Each checks `ArgumentNullException.ThrowIfNull(row)` and delegates to `DeterministicRowEncoder.EncodeRow(...)` in documented physical column order ([06-brewing.md](../../architecture/schema/modules/06-brewing.md#brew_measurement)), preserving nulls, `DateOnly`, UTC-normalized `DateTimeOffset`, `G29`-normalized decimal scale values, booleans, and actual `CurrentRevisionId` on measurement headers.
   - Leaves `BrewSessionDetailFixtureEncoder.EncodeOperation` unchanged and reuses it for the 22-field `domain_operation` encoding.

2. **Manifest Composition (`BrewMeasurementFixtureProfileData`)** in [BrewMeasurementFixtureProfileData.cs](../../../server/tests/BrewBotApp.TestSupport/Fixtures/Reads/BrewMeasurementFixtureProfileData.cs):
   - `ComputeTableManifests()` composes `BrewSessionDetailFixtureProfileData.ComputeTableManifests()`, the concatenated 22 `DomainOperationRow` rows (`ReadFixtureData.CreateOperations()`, `BrewSessionDetailFixtureData.CreateOperations()`, `BrewMeasurementFixtureData.CreateOperations()`), and the four `BrewMeasurementFixtureData` factories (`CreateMeasurements()`, `CreateRevisions()`, `CreateCorrections()`, `CreateSelections()`).
   - `Compose(...)` validates non-null inputs with `ArgumentNullException.ThrowIfNull`, validates `predecessor` (`ArgumentException` on `predecessor` for wrong count != 25, null entry, blank/duplicate table name, missing `domain_operation`, or collision with any of the four measurement candidate table names), preserves the 24 unchanged predecessor entries verbatim, replaces `domain_operation` and adds the 4 measurement tables using ordinal-sorted LF-joined UTF-8 SHA-256 digests (preserving actual counts including 0 and duplicates), and returns all 29 entries sorted ordinally by `TableName`.
   - Verified fixed digests match the plan specification:
     - `brew_measurement`: 10 rows, `666304884b026710fe4c908df68419229a673ce7c0d489ad2156a546585ac05a`
     - `brew_measurement_selection`: 3 rows, `1d13fed1be8782a3d73edd5abaedd0c0e4ec49aa62a5c7aa50d48ae89e17ee00`
     - `domain_operation`: 22 rows, `e7db69f57dcce625d50e8fc53df6b6121776663dcd52494ebdc28ae3b472376b`
     - `measurement_correction`: 4 rows, `861efb3ec8df378fb24cacf33d99c96fe04881b77a9349162a0cf44c0f1bf4c1`
     - `measurement_revision`: 11 rows, `b707ff734f4e40a78e9bd8a9bbf7fead84060913036e46dd5decc6f1e1feb589`

3. **Scalar Projections (`BrewMeasurementFixtureQueries`)** in [BrewMeasurementFixtureQueries.cs](../../../server/tests/BrewBotApp.TestSupport/Postgres/Reads/BrewMeasurementFixtureQueries.cs):
   - `Measurements(BrewBotDbContext)`, `Revisions(BrewBotDbContext)`, `Corrections(BrewBotDbContext)`, and `Selections(BrewBotDbContext)`.
   - Each checks `ArgumentNullException.ThrowIfNull(context)` and returns `context.Set<TRow>().AsNoTracking().Select(row => new TRow { ... })` projecting every persisted scalar column from its single table with no predicates, joins, ordering, tracking, or navigation loads.
   - Leaves `BrewSessionDetailFixtureQueries.Operations` unchanged.

4. **Behavioral Tests (`BrewMeasurementFixtureProfileDataTests`)** in [BrewMeasurementFixtureProfileDataTests.cs](../../../server/tests/BrewBotApp.Infrastructure.Tests/Postgres/BrewMeasurementFixtureProfileDataTests.cs) (20 test cases: 8 Facts + 12 Theory cases):
   - Physical schema column/property verification via `IDesignTimeModel` (`8`, `26`, `13`, `9` columns), field-by-field mutation sensitivity (omission/reordering detection), `ArgumentNullException` guards, actual vs null `CurrentRevisionId`, `Date` vs `Instant` precision with UTC offset normalization, decimal scale normalization (`G29`) and 12-decimal preservation, and `IsVoid` encoding.
   - Manifest verification against the checked-in `brew-session-detail-fixtures.manifest.json` (24 unchanged pass-throughs, 29 sorted names, 5 exact digests), order invariance, drift detection (missing, extra, duplicate, empty, modified fields, modified operation, modified unchanged predecessor pass-through), null arguments, and every invalid predecessor shape.
   - Disconnected Npgsql SQL translation checks (`ToQueryString()`, `ConnectionState.Closed` before/after, `AsNoTracking`, `MemberInitExpression` bindings, single `SELECT` into `brew.<table>`, absence of `JOIN`/`WHERE`/`LIMIT`/`OFFSET`/`ORDER BY`/`GROUP BY`/`SELECT *`, empty `ChangeTracker`, and `ArgumentNullException` on null `context`).

## Files Within Scope

Created strictly within the assigned allowlist:

1. [BrewMeasurementFixtureEncoder.cs](../../../server/tests/BrewBotApp.TestSupport/Fixtures/Reads/BrewMeasurementFixtureEncoder.cs)
2. [BrewMeasurementFixtureProfileData.cs](../../../server/tests/BrewBotApp.TestSupport/Fixtures/Reads/BrewMeasurementFixtureProfileData.cs)
3. [BrewMeasurementFixtureQueries.cs](../../../server/tests/BrewBotApp.TestSupport/Postgres/Reads/BrewMeasurementFixtureQueries.cs)
4. [BrewMeasurementFixtureProfileDataTests.cs](../../../server/tests/BrewBotApp.Infrastructure.Tests/Postgres/BrewMeasurementFixtureProfileDataTests.cs)
5. [2026-12-01-brew-measurement-profile-data-antigravity.md](2026-12-01-brew-measurement-profile-data-antigravity.md)

Pre-existing local changes in `AGENTS.md`, `GEMINI.md`, `docs/agent-collaboration.md`, `docs/architecture/2026-10-09-infrastructure-review.md`, `docs/superpowers/plans/2026-12-01-brew-measurement-profile-data.md`, and `external knowledge/` were preserved untouched. No predecessor encoders, queries, fixtures, profiles, source fingerprints, manifests, schemas, or Application code were modified.

## Documentation Lookup Note

- Context7 MCP tools were not present in the session's tool allowlist; EF Core (`10.0.12`) `IDesignTimeModel`, `AsNoTracking`, scalar `Select` projections, and PostgreSQL column definitions were verified directly against the pinned repository packages, EF configurations, and schema specifications ([01-identity.md](../../architecture/schema/modules/01-identity.md#domain_operation), [06-brewing.md](../../architecture/schema/modules/06-brewing.md#brew_measurement)).

## Verification

- **Environment**: .NET SDK `10.0.401`, `16` logical processors (`[Environment]::ProcessorCount`), `Release` configuration (`net10.0`).
- **Concurrency settings**: `dotnet build -m` (bare `-m`), test execution `-- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`.

### Stage 1: Behavioral RED (compiling scaffolds)

Against compiling scaffolds (`BrewMeasurementFixtureEncoder` returning `string.Empty`, `BrewMeasurementFixtureProfileData` returning `[]`, and `BrewMeasurementFixtureQueries` returning `context.Set<TRow>().Select(row => new TRow { Id = row.Id })` without `AsNoTracking` or null checks):

- **Style, format, and build (RED)**: `dotnet tool restore`, `dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore`, `dotnet csharpier format .`, `powershell -NoProfile -NonInteractive -File scripts/check-code-style.ps1`, `dotnet build server/BrewBotApp.slnx -c Release -m` -> all exited `0` (540 files checked, 0 warnings, 0 errors, total prep `50.005 s`, MSBuild `00:00:09.86`).
- **Tests (RED)**:
  - Command: `dotnet test server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj -c Release -f net10.0 --no-build --no-restore --filter 'FullyQualifiedName~BrewMeasurementFixtureProfileDataTests|FullyQualifiedName~BrewMeasurementFixtureDataTests|FullyQualifiedName~BrewMeasurementFixtureBatchTests|FullyQualifiedName~BrewSessionDetailFixtureProfileDataTests' --results-directory .artifacts/prep-measure-get-01b --logger 'trx;LogFileName=profile-data-red.trx' -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`
  - Exit Code: `1` (`8.105 s` wall time; TRX `6.797 s`, test execution `5 s`).
  - Result: Total `50`, Failed `20`, Passed `30`, Skipped `0`.
  - Per class:
    - `BrewMeasurementFixtureProfileDataTests`: `0` passed, `20` failed (all behavioral assertion failures: `Assert.Equal` string/count mismatches on encoder and manifest scaffolds, missing `ArgumentNullException`/`ArgumentException` in `Assert.Throws`, `Assert.Matches` missing `user_id` in valid translated `SELECT b.id AS "Id"` SQL, and `NullReferenceException` instead of `ArgumentNullException` on null `context`).
    - `BrewMeasurementFixtureDataTests`: `8/8` passed.
    - `BrewMeasurementFixtureBatchTests`: `9/9` passed.
    - `BrewSessionDetailFixtureProfileDataTests`: `13/13` passed.

### Stage 2: Implementation & GREEN Verification

After implementing `BrewMeasurementFixtureEncoder`, `BrewMeasurementFixtureProfileData`, and `BrewMeasurementFixtureQueries`, all commands from the plan were executed in exact order:

| Step | Command | Exit Code | Result & Timing |
| --- | --- | --- | --- |
| Tool restore | `dotnet tool restore` | `0` | Restored `dotnet-ef` `10.0.12` and `csharpier` `1.3.0`; `0.371 s` |
| Analyzer style fix | `dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore` | `0` | Clean; `18.376 s` |
| Formatter | `dotnet csharpier format .` | `0` | Formatted `540` files in `769 ms`; `1.164 s` wall time |
| Style verification | `powershell -NoProfile -NonInteractive -File scripts/check-code-style.ps1` | `0` | Checked `540` files in `2003 ms`; `21.637 s` wall time |
| Solution build | `dotnet build server/BrewBotApp.slnx -c Release -m` | `0` | `0` warnings, `0` errors; MSBuild `00:00:13.53` (`13.894 s` wall time) |
| Unit tests (GREEN) | `dotnet test server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj -c Release -f net10.0 --no-build --no-restore --filter 'FullyQualifiedName~BrewMeasurementFixtureProfileDataTests\|FullyQualifiedName~BrewMeasurementFixtureDataTests\|FullyQualifiedName~BrewMeasurementFixtureBatchTests\|FullyQualifiedName~BrewSessionDetailFixtureProfileDataTests' --results-directory .artifacts/prep-measure-get-01b --logger 'trx;LogFileName=profile-data-green.trx' -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0` | `0` | Failed: `0`, Passed: `50`, Skipped: `0`, Total: `50`, Duration: `5 s` (`7.892 s` wall time; TRX `6.571 s`). Per class: `BrewMeasurementFixtureProfileDataTests` `20/20` passed; `BrewMeasurementFixtureDataTests` `8/8` passed; `BrewMeasurementFixtureBatchTests` `9/9` passed; `BrewSessionDetailFixtureProfileDataTests` `13/13` passed |
| Diff whitespace check | `git diff --check` | `0` | Clean (`0.056 s`); `0` trailing-whitespace lines verified across all 4 untracked C# files |

## Targeted Integration Policy & Exclusions

- Under the [targeted integration policy](../../decisions/2026-10-11-targeted-integration-tests.md), zero integration scenarios were selected because the new projections are disconnected and have no active profile caller.
- No database connections, migrations, seeds, profile registrations, source fingerprint updates, manifest asset additions, CLI updates, Application queries, or tool card edits were performed.
- No files were staged, committed, merged, or pushed.

## Cleanup and Retained Evidence

- **Deleted**: None required (no temporary files were created outside `.artifacts/prep-measure-get-01b/`).
- **Retained**:
  - `.artifacts/prep-measure-get-01b/profile-data-red.trx` (`142,010` bytes) — retained for Codex independent verification of the behavioral RED run.
  - `.artifacts/prep-measure-get-01b/profile-data-green.trx` (`84,960` bytes) — retained for Codex independent verification of the GREEN run.
  - Both TRX files are owned by `PREP-MEASURE-GET-01B` and should be removed by Codex after acceptance.
- **Cleanup failures**: None.

## Confirmation

All task writes and commands for `PREP-MEASURE-GET-01B` have stopped.
