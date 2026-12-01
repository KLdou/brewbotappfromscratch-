# Brew measurement fixture implementation plan

**Task** — `PREP-MEASURE-GET-01A` on `feat/application`, baseline `eead9ad6370ba745f784d0dcd6ddf42f95fefa23`.

**Goal** — prepare deterministic measurement fixtures and a disconnected batch for future PostgreSQL GET verification of `APP-MEASURE-GET-01`.

**Architecture** — the fixture factory produces persisted row shapes using the existing session and device anchors. The batch factory turns those facts into typed Npgsql commands in foreign-key order. Antigravity owns the tests and RED → GREEN cycle. Codex owns independent acceptance and the commit.

**References** — [measurement roadmap](2026-10-13-next-query-scenarios.md#5-измерения-и-сохранённые-поправки), [brewing schema](../../architecture/schema/modules/06-brewing.md#brew_measurement), [operation schema](../../architecture/schema/modules/01-identity.md#domain_operation), [product requirements](../../requirements/ai_first_homebrewing_architecture_spec.md), [fresh start](../../decisions/2026-10-07-fresh-start.md), [UI read models](../../architecture/2026-10-07-ui-read-models.md), [UI reuse](../../decisions/2026-10-07-reuse-existing-ui.md), [product clarifications](../../decisions/2026-10-07-product-clarifications.md), [verification policy](../../decisions/2026-10-11-targeted-integration-tests.md).

## Fixture contract

Use `ReadFixtureIds.OwnerA` throughout and existing `BrewPlanFixtureIds` for sessions and plans. `S2` is `Session2` / `Plan4`, `S4` is the archived `Session4` / `Plan6`, and `S5` is the cancelled `Session5` / `Plan7`. `Session1` has no measurement fixtures. Authenticate `OwnerB` in future GET tests to exercise isolation against `OwnerA` data. `M9` and `M10` give concrete IDs for wrong-session requests by the same actor. This task tests facts and relationships in the data. Viewer visibility and filtering rules belong to the later query contract.

Use stable UUIDs of the form `000000pp-0000-0000-0000-nnnnnnnnnnnn`, where `pp` is the prefix below and `n` is a zero-padded decimal row number. Use `2026-10-16T09:00:00Z` as `B`, the recording base. All clocks in the fixture are fixed. `D13`, `D14` and `D15` are 13, 14 and 15 October 2026. `T(r)` is `B + r minutes` and identifies the recording time for revision `r`. For every factory, return fresh lists and row instances in ascending fixture ID order.

### Measurement headers (prefix `36`)

| ID | Session | Kind | Current revision |
| --- | --- | --- | --- |
| M1 | S2 | Density | R2 |
| M2 | S2 | Density | R3 |
| M3 | S2 | Density | R4 |
| M4 | S2 | Density | R5 |
| M5 | S2 | Volume | R6 |
| M6 | S2 | PH | R7 |
| M7 | S2 | Density | R9 |
| M8 | S2 | Other | null |
| M9 | S4 | Density | R10 |
| M10 | S5 | Temperature | R11 |

`CreatedAt` is the first revision's recording time and `UpdatedAt` is the pointed revision's recording time. For M8 both are `B`. `ConcurrencyVersion = 1` for every header. M1 and M7 retain earlier rows with independent revision numbers. M8 has no revision rows.

### Revisions (prefix `37`)

| ID | Header | Number | Raw value | Raw unit | Stage | Method | Observed on | Observed UTC time | Context |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| R1 | M1 | 1 | 12.125 | Brix | PostBoil | Refractometer | D13 | null | BeforeAlcohol |
| R2 | M1 | 2 | 12.375 | Brix | IntoFermenter | Refractometer | D13 | null | BeforeAlcohol |
| R3 | M2 | 1 | 6.234567891234 | Brix | Fermentation | Refractometer | D14 | 05:15 | AlcoholPresent |
| R4 | M3 | 1 | 1.011 | SG | Fermentation | Hydrometer | D15 | null | AlcoholPresent |
| R5 | M4 | 1 | 1.013 | SG | Fermentation | Hydrometer | D14 | 05:15 | AlcoholPresent |
| R6 | M5 | 1 | 21450.125 | ml | PreBoil | Volumetric | D13 | 10:00 | BeforeAlcohol |
| R7 | M6 | 1 | 5.31 | pH | Mash | PhMeter | D13 | null | BeforeAlcohol |
| R8 | M7 | 1 | 1.019 | SG | Fermentation | Hydrometer | D14 | null | AlcoholPresent |
| R9 | M7 | 2 | 1.019 | SG | Fermentation | Hydrometer | D14 | null | AlcoholPresent |
| R10 | M9 | 1 | 1.050 | SG | PostBoil | Hydrometer | D13 | 09:45 | BeforeAlcohol |
| R11 | M10 | 1 | 0 | C | Unknown | Thermometer | D13 | 09:20 | Unknown |

Use `ObservedTimeZone = Europe/Minsk` on all revisions. `TimePrecision` is `Date` for a null instant and `Instant` otherwise. Store each instant with offset zero on the indicated date. Set `CreatedAt = T(r)` and `OperationId = O(r)`. Every revision shares the header's owner and session. Use `IsVoid = true` only for R9. All optional fields are null with the following exceptions.

- R1, R2 and R3 use `ReadFixtureIds.OwnerAEquipmentDeviceRefractometer`, `DeviceNameSnapshot = Fixture Refractometer at Use`, `TemperatureC = 20.5`, `InstrumentOffset = -0.25`, `InstrumentOffsetUnit = Brix`, `CalibrationTemperatureC = 19.5` and `WortCorrectionFactor = 1.08`. These values intentionally differ from the live equipment fixture. R2 has notes `Corrected original reading`.
- R4 uses `ReadFixtureIds.OwnerAEquipmentDeviceArchived` and `DeviceNameSnapshot = Fixture Archived Hydrometer at Use`. It has no saved calibration values.
- R9 has notes `Duplicate reading voided`. R11 uses the existing S5 actual step ID `0000002e-0000-0000-0000-000000000003`.

### Corrections (prefix `38`) and selections (prefix `39`)

| ID | Raw revision | FormulaKey | FormulaVersion | State | Corrected value / unit | OriginalExtractRevisionId / Brix | UnavailableReason | CreatedAt |
| --- | --- | --- | --- | --- | --- | --- | --- | --- |
| C1 | R3 | fixture-fermentation-gravity | 1 | Calculated | 1.012345678912 / SG | R2 / 12.375 | null | B + 25 min |
| C2 | R3 | fixture-fermentation-gravity | 2 | Calculated | 1.013 / SG | R2 / 12.375 | null | B + 25 min |
| C3 | R3 | fixture-temperature | 1 | Unavailable | null / null | null / null | MissingReferenceTemperature | B + 26 min |
| C4 | R1 | fixture-instrument | 1 | Calculated | 12 / Brix | null / null | null | B + 1 min |

Formula identifiers and saved values are synthetic. All corrections belong to S2, with the same owner and session as both their raw and optional source revision. C4 stays attached to superseded R1. Preserve both formulas/versions saved for R3 at the same instant, plus its unavailable result.

Selections 1–3 are S2 / M1 / `OG`, S2 / M2 / `FG`, and S2 / M5 / `PreBoilVolume`. The FG selection intentionally points to the older observation M2 even though a later unselected density observation exists. Set `OperationId = O(11 + n)`, `CreatedAt = UpdatedAt = T(11 + n)`, `ConcurrencyVersion = 1`. Leave the other roles unselected.

### Operations (prefix `3a`)

For each revision create O1–O11 with `Kind = FixtureRecordMeasurement` except O2 `FixtureCorrectMeasurement` and O9 `FixtureVoidMeasurement`. Create O12–O14 with `Kind = FixtureSelectMeasurement` for the three selections. Set `IdempotencyKey = fixture-brew-measurement:n` with decimal `n` and `RequestHash` to the lower-case SHA-256 hex of its UTF-8 bytes. Set `Status = Committed`, `ConcurrencyVersion = 1`, `TargetSessionId` and `TargetPlanId` from the associated row, and `CreatedAt = UpdatedAt = CommittedAt = T(n)`. Remaining nullable operation fields are null.

## Disconnected batch contract

`IBrewMeasurementFixtureBatchFactory.CreateBatch()` returns a fresh `NpgsqlBatch`. Its connection and transaction are unset and error barriers are disabled. Commands and parameters have independent mutable instances between calls. Use a single parameterized statement per command and the exact physical column order from the brewing and identity schema tables. Emit 51 commands in this order.

| Statement | Count | Order and scope |
| --- | ---: | --- |
| `INSERT brew.domain_operation` | 14 | O1–O14 |
| `INSERT brew.brew_measurement` | 10 | M1–M10, all with typed SQL NULL for `current_revision_id` |
| `INSERT brew.measurement_revision` | 11 | R1–R11 |
| `UPDATE brew.brew_measurement` | 9 | M1–M7, M9–M10, exact current pointer from the fixture |
| `INSERT brew.measurement_correction` | 4 | C1–C4 |
| `INSERT brew.brew_measurement_selection` | 3 | Selections 1–3 |

The current-pointer update sets `current_revision_id = @current_revision_id` and predicates on `id = @id AND user_id = @user_id AND brew_session_id = @brew_session_id AND current_revision_id IS NULL`. All four parameters are UUIDs. The split insert/update follows the immediate circular foreign keys. Use `DBNull.Value` for nullable SQL values, with types set even for nulls. Map `uuid`, `char(64)`, `varchar`, `text`, `integer`, `bigint`, `numeric`, `date`, `timestamptz`, `boolean` and `bytea` to `Uuid`, `Char`, `Varchar`, `Text`, `Integer`, `Bigint`, `Numeric`, `Date`, `TimestampTz`, `Boolean` and `Bytea` respectively. Keep `DateOnly`, `DateTimeOffset` and `decimal` values typed. Use the established disconnected batch pattern in `BrewSessionDetailFixtureBatchFactory.cs` as a local example.

## Write scope and verification

- `server/tests/BrewBotApp.TestSupport/Fixtures/Reads/BrewMeasurementFixtureData.cs` — public static `BrewMeasurementFixtureData` with `CreateMeasurements()`, `CreateRevisions()`, `CreateCorrections()`, `CreateSelections()` and `CreateOperations()`, returning `IReadOnlyList<T>` of their existing EF row types.
- `server/tests/BrewBotApp.TestSupport/Postgres/Reads/IBrewMeasurementFixtureBatchFactory.cs` and `server/tests/BrewBotApp.TestSupport/Postgres/Reads/BrewMeasurementFixtureBatchFactory.cs` — the disconnected batch contract and implementation.
- `server/tests/BrewBotApp.Infrastructure.Tests/Postgres/BrewMeasurementFixtureDataTests.cs` and `server/tests/BrewBotApp.Infrastructure.Tests/Postgres/BrewMeasurementFixtureBatchTests.cs` — behavioral tests.
- `docs/superpowers/reports/2026-12-01-brew-measurement-fixtures-antigravity.md` — the full handoff report. The plan and all predecessor code/fixtures are outside executor write scope.

- [ ] Write test expectations directly from the tables above and from the physical schema. Cover exact row counts, unique IDs, matching owner/session/plan links, current versus superseded versus unset and void revisions, date and instant precision, tied observation and correction instants, audit date, raw precision and zero, archived device snapshots, correction inputs and states, and exact selections. Verify fresh rows and batches on repeated calls without opening a connection.
- [ ] Check batch order, one fixed statement per command, exact columns and parameter types, representative non-null and null values for every table, all nine scoped updates and every reference needed for insertion. Derive expectations from the reviewed schema and dataset. Verify the unopened batch's settings and command independence. Build and run both new test classes against compiling empty factory scaffolds. Record behavioral RED with actual assertion failures from both classes.
- [ ] Implement the two factories, run the format and build commands below in order and verify GREEN against the same tests. Verify changed-file scope and `git diff --check`. Record CPU count, test concurrency, elapsed times and exit codes. Clean owned temporary files as required by `AGENTS.md`, record retained acceptance evidence, and confirm all commands and writes have stopped. Codex reviews and commits after handoff.

```powershell
dotnet tool restore
dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore
dotnet csharpier format .
powershell -NoProfile -NonInteractive -File scripts/check-code-style.ps1
dotnet build server/BrewBotApp.slnx -c Release -m
dotnet test server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj -c Release -f net10.0 --no-build --no-restore --filter 'FullyQualifiedName~BrewMeasurementFixtureDataTests|FullyQualifiedName~BrewMeasurementFixtureBatchTests|FullyQualifiedName~BrewSessionDetailFixtureDataTests|FullyQualifiedName~BrewSessionDetailFixtureBatchTests' -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0
git diff --check
```

This step has zero selected integration scenarios. It adds only disconnected test data and command construction. Profile registration, live table manifests, CLI wiring, database access and maintenance, schema changes, Application queries, tool cards and runtime adapters are outside the assignment. Any later database rollout requires separate authorization. Preserve existing local changes and write temporary evidence only under ignored `.artifacts/`.
