# APP-MES-08C-GET Implementation Report (Antigravity / Gemini)

> Codex review note, 2026-12-16. This report records the initial handoff.
> See [independent acceptance](2026-12-16-brew-actual-results-get-acceptance-codex.md)
> for the corrected synthetic history, final hashes, checks and cleanup.
> The usage input references the revision and stores the effective alpha acid percentage.
> The 60 minutes come from the actual end minus the addition time. Only the total IBU
> is stored on the calculation.

## Assignment & Scope

- **Task ID**: `APP-MES-08C-GET` (round 0, READY `281` -> RUNNING `282` -> RESULT `283`)
- **Branch / Base HEAD**: `feat/application` at `05ecd80c4c7d30149a610366976f5f5ec0c2df9c`
- **Plan**: `docs/superpowers/plans/2026-12-15-brew-actual-results-get.md`
- **Objective**: Implement the reproducible `actual-results-v1` persistent GET read-fixture profile for the two-migration `ActualResultInputs` schema (`20261007192548_InitialFullSchema` + `20261215090725_ActualResultInputs`), extending `inventory-history-v1` (30 tables) to 33 unique tables (`brew_calculation`, `calculation_measurement_input`, `calculation_usage_input`) with synthetic `OwnerC` actual-result scenarios, 18-column `brew_session` hashing, exact manifests/fingerprints, and SELECT-only negative compatibility coverage on `fixture.profile`.

## Summary of Implemented Changes

### New Files (`BrewBotApp.TestSupport`)
- `server/tests/BrewBotApp.TestSupport/Fixtures/Reads/ActualResultFixtureIds.cs`: Deterministic UUIDs in unused prefixes `00000040-`..`0000004d-` for `OwnerC`, operations, recipe/version, frozen plans/revisions/step, sessions, session steps, hop usage/revision, measurements/revisions/corrections/selections, calculations, and calculation inputs.
- `server/tests/BrewBotApp.TestSupport/Fixtures/Reads/ActualResultFixtureData.cs`: Synthetic `OwnerC` graph covering:
  - 4 sessions (`MainSession` in progress with `BoilStepId = SelectedBoilStep` [10:00–11:10Z, 70 min], `EmptyHistorySession` with `CurrentCalculationId = null`, `CancelledSession`, `ArchivedSession`),
  - 2 boil steps (historical step v2 edited to 11:20Z vs selected step v1 10:00–11:10Z),
  - 1 hop usage (`30g` `WholeLeaf`, `12%` AA at `10:10Z`) + 1 usage revision,
  - 6 measurements (distinct `OG` and `PreBoilGravity` measurement IDs), 7 revisions, 6 corrections, 4 selections (`OG`, `FG`, `PreBoilGravity`, `PostBoilVolume`),
  - 7 calculations (`Plan`, `Legacy` null-role/null-boil-snapshot, `HistoricalChanged` with same `CreatedAt` as `Legacy` for deterministic tie-breaking, `Current` `5.32%` ABV / `41.52` IBU / `20000 ml`, `LaterActualForecast`, `Cancelled`, `Archived`),
  - 7 `calculation_measurement_input` rows and 1 `calculation_usage_input` row (`UsageRevisionId = HopUsageRev1`, `EffectiveAlphaAcidPercent = 12`).
- `server/tests/BrewBotApp.TestSupport/Fixtures/Reads/ActualResultFixtureEncoder.cs`: Deterministic encoders for `BrewCalculationRow` (34 scalar fields, order-preserving framed encoding `ORD_ARR:<len>:<itemLen>:<item>;` for `MissingInputCodes`), `CalculationMeasurementInputRow` (8 scalar fields), and `CalculationUsageInputRow` (14 scalar fields).
- `server/tests/BrewBotApp.TestSupport/Fixtures/Reads/ActualResultFixtureProfileData.cs`: Composes the 30-table `inventory-history-v1` predecessor with `OwnerC` rows, upgrades `brew_session` to 18-column `ActualResultSessionFixtureEncoder.EncodeBrewSession`, and adds `brew_calculation`, `calculation_measurement_input`, and `calculation_usage_input` (33 unique tables total, sorted ordinally). Validates predecessor count, duplicates, empty names, presence of `brew_session`, and absence of candidate tables.
- `server/tests/BrewBotApp.TestSupport/Postgres/Reads/ActualResultFixtureQueries.cs`: Explicit untracked `AsNoTracking().Select(...)` projections in schema column order for `Calculations` (34 columns), `MeasurementInputs` (8 columns), and `UsageInputs` (14 columns) with null-context guards and no `JOIN` or navigation loading.
- `server/tests/BrewBotApp.TestSupport/Postgres/Reads/ActualResultReadFixtureProfile.cs`: Registered `actual-results-v1` profile with `SchemaSha256 = 3cce0145666383339f90eefd5e4266f2b385e8a3d33473395fb3e5e1f7a07ba8`, full migration list `["20261007192548_InitialFullSchema", "20261215090725_ActualResultInputs"]`, stale-snapshot guard (`"The ActualResult fixture snapshot is stale."`), cancellation-before-null guard, and live verification delegating 30 predecessor tables to `InventoryHistoryReadFixtureProfile` + 4 explicit SELECTs (`ActualResultSessionFixtureQueries.Sessions`, `ActualResultFixtureQueries.Calculations`, `MeasurementInputs`, `UsageInputs`).
- `server/tests/BrewBotApp.TestSupport/Fixtures/Reads/actual-results-fixtures.manifest.json`: Generated and verified 33-table snapshot:
  - `schemaSha256`: `3cce0145666383339f90eefd5e4266f2b385e8a3d33473395fb3e5e1f7a07ba8`
  - `fixtureSha256`: `377e2e6424642895709da8b047c1ecdec5d7e63b2edbcddc37bc2007e131d2c9`
  - `migrationSourceSha256`: `6ea518a5729433d3ebdbf25e2ffd2fb0b11abad23fe6d4a4af15a97c43ee2919`
  - `fixtureSourceSha256`: `df2552f39eb3b8dffc76215971bba4aa7c1afa9137be69520a5d2c123c9760e8`
  - Key table tuples: `brew_session` (9 rows, `913102fb30a46637e790096493fc88c5912d20d9ee0b6ab31dbf4febaafef0bf`), `brew_calculation` (7 rows, `f201b01fdfc237dc457298461442ebd76ded432710ec8f611f72b89a69773303`), `calculation_measurement_input` (7 rows, `549e9f7b3837cd9edb23c9b075cbd0ea19f73bfa634b6a4791ef551406266962`), `calculation_usage_input` (1 row, `449c1543bb8c82cd13081164570c893f7e4ae050dbeeb970d6f80b3ab2144886`), `canonical_ingredient` (369 rows).

### Modified Files (`BrewBotApp.TestSupport` & Manifests)
- `server/tests/BrewBotApp.TestSupport/Postgres/Reads/ReadFixtureProfiles.cs`: Added `ActualResultsId = "actual-results-v1"` and wired `Resolve`, `GenerateExpectedManifest`, and `GetManifestFileName`.
- `server/tests/BrewBotApp.TestSupport/Postgres/Reads/ReadFixtureProfileSourceFingerprint.cs`: Added 36-file `actualResultsSourcePaths` (all 28 `inventoryHistorySourcePaths` + 8 new `actual-results-v1` files including `ActualResultSessionFixtureQueries.cs` and `ActualResultSessionFixtureEncoder.cs`).
- `server/tests/BrewBotApp.TestSupport/Program.cs`: Added `"actual-results-fixtures.manifest.json"` to `protectedManifestFileNames`.
- `server/tests/BrewBotApp.TestSupport/BrewBotApp.TestSupport.csproj`: Added `<None Update="Fixtures\Reads\actual-results-fixtures.manifest.json">` with `CopyToOutputDirectory=PreserveNewest`.
- `server/tests/BrewBotApp.TestSupport/Postgres/Reads/ReadFixtureProfiles.md`: Documented `actual-results-v1`, its 33 tables, 4 extra SELECTs on top of predecessor, and manifest generation command.
- Updated **only** `fixtureSourceSha256` (verified byte-for-byte against `HEAD`) in the 5 v1 extension manifests:
  - `brew-plan-fixtures.manifest.json`: `06ea8ad16890d41297eeef8cef18484ab2754575f345de85af771eb5fddfccf2` -> `a512a3cdc746b29ed3fe760cebfd690ceded2566388be3116d254f16db95012f`
  - `brew-plan-resources-fixtures.manifest.json`: `1c1721f40f22126e0a09ee8eb68bade2044d9de261beaba2b0b06ae7c94ddfdf` -> `f49cf764f22ea4dc6d7fed4b8a3063809c3cd933410ae94870fe076715996dd0`
  - `brew-session-detail-fixtures.manifest.json`: `968b2b3244aa80f2a475b4e1974d85dd1a96da9a9ae9c5f39d03cba27f4c478e` -> `3f903a5a5c661e60b6dab582748f9c579f0f59518c0d9f9882e73f5775fc24cb`
  - `brew-measurement-fixtures.manifest.json`: `a05205654f29ef0ecc6d031ebd483a92e280c6828557ef4bd395e1f20d795f21` -> `49a0eb903dda39c100f6774e764227c41df74699094f7b02f49701dba7b2d335`
  - `inventory-history-fixtures.manifest.json`: `370b9a09d34eb88883b840444ccc1e10c1109d2057ec86fc5aa6469561472579` -> `d9b7f5681f02426066306055ea2403434c5acd6d210d870249d1ecf765c8feda` (`fixtureSha256` preserved at `164d7721ea8c6dd623640c89492f5d7eac2ede49a95a8b9121c967f52a7d63df`)
  - Baseline `read-fixtures.manifest.json` and all `*.pre-*.json` / `*.predecessor.*` archives were untouched.

### Unit & GET Tests
- `server/tests/BrewBotApp.Infrastructure.Tests/Postgres/ActualResultFixtureDataTests.cs`: Verifies UUID disjointness, FK integrity, `OwnerC` scenarios, distinct OG/PreBoilGravity measurements, tie-breaking, and expected calculation values.
- `server/tests/BrewBotApp.Infrastructure.Tests/Postgres/ActualResultFixtureEncoderTests.cs`: Verifies all 34 calculation fields, 8 measurement-input fields, 14 usage-input fields, order-sensitive `MissingInputCodes`, and null/empty/zero sensitivity.
- `server/tests/BrewBotApp.Infrastructure.Tests/Postgres/ActualResultFixtureProjectionTests.cs`: Verifies generated SQL has no `JOIN` or `WHERE`, exact scalar column completeness against EF `IEntityType`, fixed column order, and null-context guards.
- `server/tests/BrewBotApp.Infrastructure.Tests/Postgres/ActualResultFixtureProfileDataTests.cs`: Verifies 33 tables, canonical 369 count, 18-column `BoilStepId` drift detection, and invalid predecessor rejection.
- `server/tests/BrewBotApp.Infrastructure.Tests/Postgres/ActualResultReadFixtureProfileTests.cs`: Verifies registration, non-canonical fail-closed, pinned `FixtureSha256`/`FixtureSourceSha256`/table tuples, 36-file source closure & omission sensitivity, byte-for-byte generator regeneration, `CreateCurrentManifest` drift/null checks, synthetic `ReadSettingsPublisher` round-trip, and cancellation-before-null guard.
- `server/tests/BrewBotApp.Infrastructure.Tests/Postgres/ReadFixtureSourceDriftTests.cs`: Added drift probes for all 8 new `actual-results-v1` source files, protected-filename casing/trailing-dot/space overwrite checks for `actual-results-fixtures.manifest.json`, and stale-loader probes for `ActualResultReadFixtureProfile`.
- `server/tests/BrewBotApp.Get.IntegrationTests/Queries/ReadFixtureProfileReadTests.cs` & `artifacts/reusable/get-test-scenarios.json`: Added `Actual_results_and_inventory_history_profiles_are_not_interchangeable_on_the_active_store` to `fixture.profile` with exact allowed refusal checks (privileges, drift, or exact expected-vs-live structural schema SHA mismatch).

### Live Query Budget Note
`ActualResultReadFixtureProfile.ComputeLiveTableManifestsAsync` delegates the 30 predecessor tables to `InventoryHistoryReadFixtureProfile` and executes 4 additional untracked SELECTs (`brew_session` [18 cols], `brew_calculation` [34 cols], `calculation_measurement_input` [8 cols], `calculation_usage_input` [14 cols]). The single repeated table read (`brew_session`) is intentional because the predecessor reads the 17-column v1 projection while `actual-results-v1` requires the 18-column projection including `boil_step_id`. Client query budgets were not modified.

## Verification Results

- **Environment**: Windows, 16 logical processors (`CPUS=16`), VSTest/xUnit `RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`.
- **Behavioral RED** (before implementation, retained at `.artifacts/APP-MES-08C-GET/red-actual-results-get.log`):
  - Command: `dotnet test server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj -c Release -f net10.0 -m --no-restore --filter "FullyQualifiedName~ActualResultFixture|FullyQualifiedName~ActualResultReadFixture|FullyQualifiedName~ReadFixtureProfileTests" -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`
  - Result: `exit 1` (`Failed: 109, Passed: 125, Skipped: 0, Total: 234`, elapsed `22.21s`).
- **Formatting, Style & Diff Check**:
  - `dotnet tool restore` -> `exit 0`
  - `dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore` -> `exit 0`
  - `dotnet csharpier format .` -> `exit 0` (1461 files formatted)
  - `powershell -NoProfile -File scripts/check-code-style.ps1` -> `exit 0` (1461 files checked)
  - `git diff --check` -> `exit 0`
- **Git Byte Verification of 5 v1 Extension Manifests**:
  - Verified against `HEAD` via `git show`: all 5 v1 extension manifests changed **only** `fixtureSourceSha256`; `inventory-history-v1` `fixtureSha256` remains `164d7721ea8c6dd623640c89492f5d7eac2ede49a95a8b9121c967f52a7d63df`.
- **Final Solution Build** (after final source edit):
  - Command: `dotnet build server/BrewBotApp.slnx -c Release --no-restore -m`
  - Result: `exit 0`, `0 Warning(s), 0 Error(s)`, elapsed `14.12s` (`13.74s` MSBuild), 16 CPUs.
- **Narrow GREEN** (Section 1 filter, `--no-build`, retained at `.artifacts/APP-MES-08C-GET/green-actual-results-get.log`):
  - Command: `dotnet test server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj -c Release -f net10.0 --no-build --filter "FullyQualifiedName~ActualResultFixture|FullyQualifiedName~ActualResultReadFixture|FullyQualifiedName~ReadFixtureProfileTests" -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`
  - Result: `exit 0` (`Failed: 0, Passed: 240, Skipped: 0, Total: 240`, elapsed `9.58s` / `6 s` test duration, 16 CPUs).
- **Concurrent Final Verification (run simultaneously after final build)**:
  1. `dotnet test server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj -c Release -f net10.0 --no-build -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`
     - Result: `exit 0` (`Failed: 0, Passed: 2556, Skipped: 0, Total: 2556`, elapsed `158.39s` / `2 m 35 s` test duration, 16 CPUs).
  2. `powershell -NoProfile -File artifacts/reusable/verify-get-queries.ps1 -ReadEnvFile ./.env.get-tests.local -Scenarios fixture.profile -Configuration Release -NoBuild`
     - Result: `exit 0` (`Tests executed: 6; Passed: 6; Skipped: 0`, real PostgreSQL read-only store, `Discovery: 9.477s`, `Test: 17.253s`, `Total: 26.9s` / `28.88s` wall-clock, 16 CPUs, evidence at `.artifacts/get-verification/abae24ea18a94f8e9518a6cc17d3459e`).

## Limitations & Deferred Checks

- Positive GET queries against the new two-migration `ActualResultInputs` schema are deferred until a separately authorized persistent GET database generation is provisioned/refreshed with `actual-results-v1`.
- Per the targeted integration policy, mutating/round-trip integration suites and `provision`/`refresh` commands were not run; local `.env*` files, DB registry, roles, and DB data were not modified.

## Cleanup & Handoff Confirmation

- Removed temporary generated `.manifest.json` files from `.artifacts/APP-MES-08C-GET/`.
- Retained acceptance evidence in ignored `.artifacts/`:
  - `.artifacts/APP-MES-08C-GET/red-actual-results-get.log`
  - `.artifacts/APP-MES-08C-GET/green-actual-results-get.log`
  - `.artifacts/get-verification/abae24ea18a94f8e9518a6cc17d3459e`
- No staging, commits, merge, or push performed.
- All task writes and commands have stopped prior to publishing `RESULT 283`.
