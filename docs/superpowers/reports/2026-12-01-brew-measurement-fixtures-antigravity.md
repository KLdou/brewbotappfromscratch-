# Brew measurement fixture implementation report (`PREP-MEASURE-GET-01A`)

## Assignment

- **Task ID**: `PREP-MEASURE-GET-01A` — Synthetic measurement fixture dataset and disconnected `NpgsqlBatch` factory
- **Executor**: Antigravity/Gemini (`manual` transport)
- **Worktree / Branch**: `D:\Projects\brewbotappfromscratch` on `feat/application`
- **Baseline Commit**: `eead9ad6370ba745f784d0dcd6ddf42f95fefa23`
- **Plan**: [2026-12-01-brew-measurement-fixtures.md](../plans/2026-12-01-brew-measurement-fixtures.md)

## Implemented Changes

Implemented deterministic measurement fixture data, the disconnected `NpgsqlBatch` factory contract/implementation, and independent behavioral tests in strict TDD (`RED -> GREEN`):

1. **Fixture Data (`BrewMeasurementFixtureData`)** in [BrewMeasurementFixtureData.cs](../../../server/tests/BrewBotApp.TestSupport/Fixtures/Reads/BrewMeasurementFixtureData.cs):
   - `CreateMeasurements()` (`00000036-...-000000000001..10`): 10 `BrewMeasurementRow` headers owned by `ReadFixtureIds.OwnerA`, anchored to `BrewPlanFixtureIds.Session2` (M1–M8), archived `Session4` (M9), and cancelled `Session5` (M10); `Session1` has no measurement rows. Preserves `CreatedAt` = first revision `T(r)`, `UpdatedAt` = pointed revision `T(r)` (both `2026-10-16T09:00:00Z` for M8), `CurrentRevisionId = null` for M8, and `ConcurrencyVersion = 1`.
   - `CreateRevisions()` (`00000037-...-000000000001..11`): 11 `MeasurementRevisionRow` entries covering superseded and current revisions (M1→R1/R2, M7→R8/R9), `IsVoid = true` only on R9 (`"Duplicate reading voided"`), `RawValue = 0m` (`C`) on R11 linked to existing `Session5` step `0000002e-0000-0000-0000-000000000003`, 12-decimal precision (`6.234567891234m` Brix) on R3, `Europe/Minsk` timezone, `Date` vs `Instant` precision with UTC offset zero, tied observation instants on R3 and R5 (`2026-10-14T05:15:00Z`), historical refractometer snapshots (`TemperatureC = 20.5`, `InstrumentOffset = -0.25`, `Brix`, `CalibrationTemperatureC = 19.5`, `WortCorrectionFactor = 1.08`) intentionally distinct from live `EquipmentReadFixtureData`, and archived hydrometer snapshot on R4 with null calibration fields.
   - `CreateCorrections()` (`00000038-...-000000000001..4`): 4 `MeasurementCorrectionRow` entries in `Session2`, covering two formulas/versions on R3 at the tied instant `B + 25 min` (`1.012345678912` SG and `1.013` SG from `R2` / `12.375` Brix), unavailable temperature correction (`MissingReferenceTemperature`) at `B + 26 min`, and `C4` attached to superseded `R1` (`12` Brix) at `B + 1 min`.
   - `CreateSelections()` (`00000039-...-000000000001..3`): 3 `BrewMeasurementSelectionRow` entries for `Session2` (`M1`/`OG`, `M2`/`FG`, `M5`/`PreBoilVolume`) with `OperationId = O(11 + n)`, `CreatedAt = UpdatedAt = T(11 + n)`, `ConcurrencyVersion = 1`, leaving later `Session2` density observations (`M3`, `M4`, `M7`), other roles, and `Session4`/`Session5` unselected.
   - `CreateOperations()` (`0000003a-...-000000000001..14`): 14 `Committed` `DomainOperationRow` entries (`FixtureRecordMeasurement`, `FixtureCorrectMeasurement` on O2, `FixtureVoidMeasurement` on O9, `FixtureSelectMeasurement` on O12–O14) with `IdempotencyKey = fixture-brew-measurement:n`, lowercase SHA-256 `RequestHash`, matching `TargetPlanId`/`TargetSessionId`, `CreatedAt = UpdatedAt = CommittedAt = T(n)`, and null remaining nullable fields.
   - All five factory methods return fresh list and row instances in ascending fixture ID order on every call.

2. **Disconnected Batch Contract & Implementation** in [IBrewMeasurementFixtureBatchFactory.cs](../../../server/tests/BrewBotApp.TestSupport/Postgres/Reads/IBrewMeasurementFixtureBatchFactory.cs) and [BrewMeasurementFixtureBatchFactory.cs](../../../server/tests/BrewBotApp.TestSupport/Postgres/Reads/BrewMeasurementFixtureBatchFactory.cs):
   - `CreateBatch()` returns a fresh disconnected `NpgsqlBatch` (`Connection = null`, `Transaction = null`, `EnableErrorBarriers = false`) with 51 independent parameterized single-statement commands in physical column and dependency order: 14 `INSERT INTO brew.domain_operation`, 10 `INSERT INTO brew.brew_measurement` (typed `Uuid` `DBNull.Value` for `current_revision_id`), 11 `INSERT INTO brew.measurement_revision`, 9 `UPDATE brew.brew_measurement` (`current_revision_id = @current_revision_id WHERE id = @id AND user_id = @user_id AND brew_session_id = @brew_session_id AND current_revision_id IS NULL` for M1–M7 and M9–M10, omitting M8), 4 `INSERT INTO brew.measurement_correction`, and 3 `INSERT INTO brew.brew_measurement_selection`.
   - Preserves typed `DateOnly` (`Date`), `DateTimeOffset` (`TimestampTz`), `decimal` (`Numeric`), `bool` (`Boolean`), `int` (`Integer`), `long` (`Bigint`), `Guid` (`Uuid`), `char(64)` (`Char`), `varchar` (`Varchar`), `text` (`Text`), and `bytea` (`Bytea`), setting `NpgsqlDbType` even for `DBNull.Value` parameters.

3. **Behavioral Tests** in [BrewMeasurementFixtureDataTests.cs](../../../server/tests/BrewBotApp.Infrastructure.Tests/Postgres/BrewMeasurementFixtureDataTests.cs) (8 Facts) and [BrewMeasurementFixtureBatchTests.cs](../../../server/tests/BrewBotApp.Infrastructure.Tests/Postgres/BrewMeasurementFixtureBatchTests.cs) (4 Facts + 5 Theory cases = 9 test cases).

## Files Within Scope

Created/implemented strictly within the assigned write scope (plus this report):

1. [BrewMeasurementFixtureData.cs](../../../server/tests/BrewBotApp.TestSupport/Fixtures/Reads/BrewMeasurementFixtureData.cs)
2. [IBrewMeasurementFixtureBatchFactory.cs](../../../server/tests/BrewBotApp.TestSupport/Postgres/Reads/IBrewMeasurementFixtureBatchFactory.cs)
3. [BrewMeasurementFixtureBatchFactory.cs](../../../server/tests/BrewBotApp.TestSupport/Postgres/Reads/BrewMeasurementFixtureBatchFactory.cs)
4. [BrewMeasurementFixtureDataTests.cs](../../../server/tests/BrewBotApp.Infrastructure.Tests/Postgres/BrewMeasurementFixtureDataTests.cs)
5. [BrewMeasurementFixtureBatchTests.cs](../../../server/tests/BrewBotApp.Infrastructure.Tests/Postgres/BrewMeasurementFixtureBatchTests.cs)
6. [2026-12-01-brew-measurement-fixtures-antigravity.md](2026-12-01-brew-measurement-fixtures-antigravity.md)

Pre-existing uncommitted changes in `AGENTS.md`, `GEMINI.md`, `docs/agent-collaboration.md`, `docs/architecture/2026-10-09-infrastructure-review.md`, `docs/superpowers/plans/2026-12-01-brew-measurement-fixtures.md`, and `external knowledge/` were left untouched. No predecessor fixtures, manifests, profiles, CLI wiring, schemas, or Application code were modified.

## Documentation Lookup Note

- Context7 MCP tools were not present in the session's tool allowlist; Npgsql (`10.0.3`) and EF Core (`10.0.12`) row types, physical column ordering, and `NpgsqlBatch` patterns were verified directly against the pinned repository configurations and schema specifications ([01-identity.md](../../architecture/schema/modules/01-identity.md#domain_operation), [06-brewing.md](../../architecture/schema/modules/06-brewing.md#brew_measurement), and [BrewSessionDetailFixtureBatchFactory.cs](../../../server/tests/BrewBotApp.TestSupport/Postgres/Reads/BrewSessionDetailFixtureBatchFactory.cs)).

## Verification

- **Environment**: .NET SDK `10.0.401`, `16` logical processors (`[Environment]::ProcessorCount`), `Release` configuration (`net10.0`).
- **Concurrency settings**: `dotnet build -m` (bare `-m`), test execution `-- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`.

### Stage 1: Behavioral RED (compiling empty factory scaffolds)

Against compiling empty scaffolds (`BrewMeasurementFixtureData` returning `[]` for all 5 methods; `BrewMeasurementFixtureBatchFactory.CreateBatch()` returning `new NpgsqlBatch()`):

| Step | Command | Exit Code | Result & Timing |
| --- | --- | --- | --- |
| Style & format (RED) | `dotnet tool restore`, `dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore`, `dotnet csharpier format .`, `powershell -NoProfile -NonInteractive -File scripts/check-code-style.ps1` | `0`, `0`, `0`, `0` | Formatted and checked 536 files cleanly; `42.29 s` wall time |
| Build (RED) | `dotnet build server/BrewBotApp.slnx -c Release -m` | `0` | 0 warnings, 0 errors; MSBuild `00:00:10.21` |
| Tests (RED) | `dotnet test server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj -c Release -f net10.0 --no-build --no-restore --filter 'FullyQualifiedName~BrewMeasurementFixtureDataTests\|FullyQualifiedName~BrewMeasurementFixtureBatchTests\|FullyQualifiedName~BrewSessionDetailFixtureDataTests\|FullyQualifiedName~BrewSessionDetailFixtureBatchTests' --results-directory .artifacts/prep-measure-get-01a --logger 'trx;LogFileName=fixture-red.trx' -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0` | `1` | Failed: `16`, Passed: `14`, Skipped: `0`, Total: `30`, Duration: `105 ms`. Per class: `BrewMeasurementFixtureDataTests` 8/8 failed (`Assert.Equal`/`Assert.NotEmpty` on empty lists); `BrewMeasurementFixtureBatchTests` 8/9 failed (`Expected: 51, Actual: 0` across 5 insert theories + 3 facts) and 1 passed (`A_batch_is_disconnected_without_error_barriers`); `BrewSessionDetailFixtureDataTests` 6/6 passed; `BrewSessionDetailFixtureBatchTests` 7/7 passed |

### Stage 2: Implementation & GREEN Verification

After implementing `BrewMeasurementFixtureData` and `BrewMeasurementFixtureBatchFactory`, all plan commands were executed in exact order:

| Step | Command | Exit Code | Result & Timing |
| --- | --- | --- | --- |
| Tool restore | `dotnet tool restore` | `0` | Restored `dotnet-ef` `10.0.12` and `csharpier` `1.3.0`; `0.36 s` |
| Analyzer style fix | `dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore` | `0` | Clean; `18.80 s` |
| Formatter | `dotnet csharpier format .` | `0` | Formatted 536 files in `843 ms`; `1.24 s` wall time |
| Style verification | `powershell -NoProfile -NonInteractive -File scripts/check-code-style.ps1` | `0` | Checked 536 files in `2009 ms`; `20.87 s` wall time |
| Solution build | `dotnet build server/BrewBotApp.slnx -c Release -m` | `0` | 0 warnings, 0 errors; MSBuild `00:00:13.06` (`13.49 s` wall time) |
| Unit tests (GREEN) | `dotnet test server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj -c Release -f net10.0 --no-build --no-restore --filter 'FullyQualifiedName~BrewMeasurementFixtureDataTests\|FullyQualifiedName~BrewMeasurementFixtureBatchTests\|FullyQualifiedName~BrewSessionDetailFixtureDataTests\|FullyQualifiedName~BrewSessionDetailFixtureBatchTests' --results-directory .artifacts/prep-measure-get-01a --logger 'trx;LogFileName=fixture-green.trx' -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0` | `0` | Failed: `0`, Passed: `30`, Skipped: `0`, Total: `30`, Duration: `130 ms` (`2.65 s` wall time). Per class: `BrewMeasurementFixtureDataTests` 8/8 passed; `BrewMeasurementFixtureBatchTests` 9/9 passed; `BrewSessionDetailFixtureDataTests` 6/6 passed; `BrewSessionDetailFixtureBatchTests` 7/7 passed |
| Diff whitespace check | `git diff --check` | `0` | Clean (and 0 trailing-whitespace lines verified across all 5 untracked C# files) |

## Targeted Integration Policy & Exclusions

- Under the [targeted integration policy](../../decisions/2026-10-11-targeted-integration-tests.md), zero integration scenarios were selected and zero database connections, migrations, seeds, profile registrations, or table manifest updates were performed.
- No files were staged, committed, merged, or pushed.

## Cleanup and Retained Evidence

- **Deleted**: None required (no temporary files were created outside `.artifacts/prep-measure-get-01a/`).
- **Retained**:
  - `.artifacts/prep-measure-get-01a/fixture-red.trx` (88,112 bytes) — retained for Codex independent verification of the behavioral RED run.
  - `.artifacts/prep-measure-get-01a/fixture-green.trx` (49,033 bytes) — retained for Codex independent verification of the GREEN run.
  - Both TRX files are owned by `PREP-MEASURE-GET-01A` and should be removed by Codex after acceptance.
- **Cleanup failures**: None.

## Confirmation

All task writes and commands for `PREP-MEASURE-GET-01A` have stopped.
