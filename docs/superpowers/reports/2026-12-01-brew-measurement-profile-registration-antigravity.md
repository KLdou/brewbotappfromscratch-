# Brew measurement fixture profile registration report (`PREP-MEASURE-GET-01C`)

## Assignment

- **Task ID**: `PREP-MEASURE-GET-01C` — Register `brew-measurement-v1` with a reproducible 29-table manifest, protected asset targets, and active-reader compatibility
- **Executor**: Antigravity/Gemini
- **Worktree / Branch**: `D:\Projects\brewbotappfromscratch` on `feat/application`
- **Baseline Commit**: `4ceb1ebc240353cef07c86d4e957bf376366b692`
- **Plan**: [2026-12-01-brew-measurement-profile-registration.md](../plans/2026-12-01-brew-measurement-profile-registration.md)

## Implemented Changes

1. **Profile Registry (`ReadFixtureProfiles`)** in [ReadFixtureProfiles.cs](../../../server/tests/BrewBotApp.TestSupport/Postgres/Reads/ReadFixtureProfiles.cs):
   - Added `public const string BrewMeasurementId = "brew-measurement-v1";`.
   - Registered exact ordinal matching (`StringComparison.Ordinal`) in `Resolve`, `GenerateExpectedManifest`, and `GetManifestFileName`, associating `brew-measurement-v1` with `BrewMeasurementReadFixtureProfile` and `"brew-measurement-fixtures.manifest.json"`.
   - Preserved the `"baseline-v1"` default, all predecessor profiles (`brew-plan-v1`, `brew-plan-resources-v1`, `brew-session-detail-v1`), and closed rejection of blank, whitespace-padded, unknown, and case-variant IDs.

2. **Measurement Profile (`BrewMeasurementReadFixtureProfile`)** in [BrewMeasurementReadFixtureProfile.cs](../../../server/tests/BrewBotApp.TestSupport/Postgres/Reads/BrewMeasurementReadFixtureProfile.cs):
   - Added `internal sealed class BrewMeasurementReadFixtureProfile : IReadFixtureProfile` with `Id => ReadFixtureProfiles.BrewMeasurementId`.
   - `LoadExpectedManifest()` loads `brew-measurement-fixtures.manifest.json` from output or repository paths and fails closed (`FileNotFoundException` or `InvalidOperationException`) if missing or stale relative to `GenerateCurrentExpectedManifest()`.
   - `GenerateCurrentExpectedManifest()` builds from `BrewMeasurementFixtureProfileData.ComputeTableManifests()` and baseline schema/migrations.
   - `CreateCurrentManifest(...)` validates non-null `schemaSha256`, `migrations`, and `tables` (`ArgumentNullException`), preserves supplied schema SHA-256 and migrations, hashes supplied observed tables via `ReadDatabaseManifest.ComputeFixtureSha256`, and populates `MigrationSourceSha256` and `FixtureSourceSha256`.
   - `ComputeLiveTableManifestsAsync(NpgsqlConnection, CancellationToken)` observes cancellation before checking `ArgumentNullException.ThrowIfNull(connection)`, delegates to `new BrewSessionDetailReadFixtureProfile().ComputeLiveTableManifestsAsync(connection, cancellationToken)` on the caller-owned connection, opens `BrewBotDbContext` with `contextOwnsConnection: false`, awaits `BrewSessionDetailFixtureQueries.Operations(context)` and the four `BrewMeasurementFixtureQueries` projections (`Measurements`, `Revisions`, `Corrections`, `Selections`) sequentially with `cancellationToken`, and composes all 29 actual table manifests via `BrewMeasurementFixtureProfileData.Compose(...)` without mutating or opening a second connection.

3. **Source Closure (`ReadFixtureProfileSourceFingerprint`)** in [ReadFixtureProfileSourceFingerprint.cs](../../../server/tests/BrewBotApp.TestSupport/Postgres/Reads/ReadFixtureProfileSourceFingerprint.cs):
   - Appended the five exact paths to the 18-path session-detail closure into the 23-path `brewMeasurementSourcePaths` closure:
     - `Fixtures/Reads/BrewMeasurementFixtureData.cs`
     - `Fixtures/Reads/BrewMeasurementFixtureEncoder.cs`
     - `Fixtures/Reads/BrewMeasurementFixtureProfileData.cs`
     - `Postgres/Reads/BrewMeasurementFixtureQueries.cs`
     - `Postgres/Reads/BrewMeasurementReadFixtureProfile.cs`
   - Preserved the baseline source fingerprint and ordinal framing algorithm, and wired `BrewMeasurementReadFixtureProfile` into `ComputeCurrent`.

4. **Protected Filenames, Build Output, and Git Attributes**:
   - Extended `protectedManifestFileNames` in [Program.cs](../../../server/tests/BrewBotApp.TestSupport/Program.cs) (`generate-manifest` branch) with `"brew-session-detail-fixtures.pre-measurement.manifest.json"` and `"brew-measurement-fixtures.manifest.json"`, preserving custom baseline filenames while rejecting protected overwrites and case variants.
   - Extended [.gitattributes](../../../.gitattributes) with `-text whitespace=cr-at-eol` for both new manifest files.
   - Updated [BrewBotApp.TestSupport.csproj](../../../server/tests/BrewBotApp.TestSupport/BrewBotApp.TestSupport.csproj) to copy both new manifest assets with `PreserveNewest`.

5. **Behavioral Tests & GET Scenario Catalog**:
   - Created [BrewMeasurementReadFixtureProfileTests.cs](../../../server/tests/BrewBotApp.Infrastructure.Tests/Postgres/BrewMeasurementReadFixtureProfileTests.cs) (`18` test cases: `7` Facts, `8` Theory cases for noncanonical profile IDs, `3` Theory cases for predecessor manifest normalization and archive preservation). Covers exact ID/filename/predecessor preservation, all 29 ordinal table names, 24 unchanged session-detail entries, 5 exact reviewed count/digest tuples, aggregate data hash, schema/migration provenance, byte-for-byte CLI regeneration, `CreateCurrentManifest` drift and null guards, independent 23-path source framing and omitted-file sensitivity, cancellation before null-connection guard, and synthetic settings publish/load.
   - Extended [ReadFixtureSourceDriftTests.cs](../../../server/tests/BrewBotApp.Infrastructure.Tests/Postgres/ReadFixtureSourceDriftTests.cs) with isolated `SourceMirror` cases for `BrewMeasurementFixtureEncoder.cs`, `BrewMeasurementFixtureQueries.cs`, exact-filename enforcement across profiles, and protected-name/case-variant refusal by the baseline generator.
   - Added `Measurement_and_session_detail_profiles_are_not_interchangeable_on_the_active_store` (`[Trait("GetScenario", "fixture.profile")]`) in [ReadFixtureProfileReadTests.cs](../../../server/tests/BrewBotApp.Get.IntegrationTests/Queries/ReadFixtureProfileReadTests.cs) and registered it in [get-test-scenarios.json](../../../artifacts/reusable/get-test-scenarios.json) (`104` total catalogued GET methods across `15` scenarios).

## Manifest Hashes & Byte Verification

| Asset | Purpose | `fixtureSha256` | `fixtureSourceSha256` (Before -> After) | File SHA-256 |
| --- | --- | --- | --- | --- |
| [brew-measurement-fixtures.manifest.json](../../../server/tests/BrewBotApp.TestSupport/Fixtures/Reads/brew-measurement-fixtures.manifest.json) | New 29-table candidate manifest | `ea1ea896af7f25f9d47515c43242a37ed977830c007d7d662713ed9ab89ee53a` | `15ae89a67bbd7dc908b0068f5349f664395d6b9901261e2d885e8ff3274bcfcb` | `d090321137eb4fde4d9299388e07040c0cb89c2fdd48dfebd2d63d475f175ad4` |
| [brew-session-detail-fixtures.pre-measurement.manifest.json](../../../server/tests/BrewBotApp.TestSupport/Fixtures/Reads/brew-session-detail-fixtures.pre-measurement.manifest.json) | Exact baseline archive of session-detail manifest | `60d0ce8119aa3a02241e1a0522ab97671d063191c421dd72cbe7aee451c42b6c` | `b9a3e04e55bbb684dd677157ccaf3bbd7d55191211833aaf37e8293d84667f28` | `5a003ce9022cc28a4b43a62f651898ae613fc1c264eb90e634597fa4c72b0312` |
| [brew-session-detail-fixtures.manifest.json](../../../server/tests/BrewBotApp.TestSupport/Fixtures/Reads/brew-session-detail-fixtures.manifest.json) | Source token refresh only | `60d0ce8119aa3a02241e1a0522ab97671d063191c421dd72cbe7aee451c42b6c` | `b9a3e04e...667f28` -> `b4808a182775b0325d26d1f87b11c9baf5ef0f0a54c5ab3985ae031acdac1bbb` | `75352eef122b87754c6b77b7015b6a68d28e91645261d997f1cee4c4901c0407` |
| [brew-plan-resources-fixtures.manifest.json](../../../server/tests/BrewBotApp.TestSupport/Fixtures/Reads/brew-plan-resources-fixtures.manifest.json) | Source token refresh only | `a3911c7e96d325e781cc95c1e277951673c25c45ebd4b1cc238497bc0d7f5367` | `62aa3f05...dc1223b1` -> `12656b7662b71f5e8c9561a7a596154ca516fb5ce1fa68a9775f3462dca5b8a4` | `2a53e0b38c5786796f128526c4a2b87be8718d015f3e811fa57c6a220911da47` |
| [brew-plan-fixtures.manifest.json](../../../server/tests/BrewBotApp.TestSupport/Fixtures/Reads/brew-plan-fixtures.manifest.json) | Source token refresh only | `885f2d73bd307dba92074c7b368c3e7788a4fd99a84d895aed350673b23a2189` | `5f890339...618343a` -> `7a1bfb7fdfe1c363f1b7d913a6cf22a56f634e684ecf7b934403ad40e5eb2966` | `bed60bb029a491fd10b502560bf0a77dc799139143e162d6fe74acff541e8cfa` |

- **Schema SHA-256**: `599756cee09a973ee69905254b5ec6e2b746f87d5814d904e6abc23dd57be78b`; **Migration**: `20261007192548_InitialFullSchema`; `migrationSourceSha256`: `b7f28b204ae12a3955d6296b5783777312a6ac81de9f4129f3cefb060aec3892`.
- **Reproducibility**: `generate-manifest --fixture-profile brew-measurement-v1` into an isolated path produced exact byte equality (`identical=True`, `d090321137eb4fde4d9299388e07040c0cb89c2fdd48dfebd2d63d475f175ad4`) with the checked-in candidate manifest.
- **Unchanged baseline & earlier archives**:
  - `read-fixtures.manifest.json`: `9761bfb36da88413654cae9825a562d8ca0fbff2f05a370f495b70b714b755c3`
  - `equipment-fixtures.predecessor.manifest.json`: `84d00211d08670f3b67e01f11c7033a1e2a5a1d8e76c8a89cddf8fbe3ac51b7a`
  - `brew-plan-fixtures.pre-resources.manifest.json`: `e8829b127456891fc5e8553c5ed6dce98515307d51f97d318fb29619a1da8f13`
  - `brew-plan-resources-fixtures.pre-session-detail.manifest.json`: `677c9f6f8e9c33a545780deec578af1791b5d2e087996e969be636439f9ef33e`
- **Byte-scoped predecessor refresh**: `git diff` on the three refreshed predecessor manifests confirms only the single `fixtureSourceSha256` line changed in each file.

## Changed Files Within Scope

All 16 paths match the plan's complete executor write scope:

1. `.gitattributes`
2. `server/tests/BrewBotApp.TestSupport/BrewBotApp.TestSupport.csproj`
3. `server/tests/BrewBotApp.TestSupport/Program.cs`
4. `server/tests/BrewBotApp.TestSupport/Postgres/Reads/BrewMeasurementReadFixtureProfile.cs`
5. `server/tests/BrewBotApp.TestSupport/Postgres/Reads/ReadFixtureProfiles.cs`
6. `server/tests/BrewBotApp.TestSupport/Postgres/Reads/ReadFixtureProfileSourceFingerprint.cs`
7. `server/tests/BrewBotApp.TestSupport/Fixtures/Reads/brew-measurement-fixtures.manifest.json`
8. `server/tests/BrewBotApp.TestSupport/Fixtures/Reads/brew-session-detail-fixtures.pre-measurement.manifest.json`
9. `server/tests/BrewBotApp.TestSupport/Fixtures/Reads/brew-plan-fixtures.manifest.json`
10. `server/tests/BrewBotApp.TestSupport/Fixtures/Reads/brew-plan-resources-fixtures.manifest.json`
11. `server/tests/BrewBotApp.TestSupport/Fixtures/Reads/brew-session-detail-fixtures.manifest.json`
12. `server/tests/BrewBotApp.Infrastructure.Tests/Postgres/BrewMeasurementReadFixtureProfileTests.cs`
13. `server/tests/BrewBotApp.Infrastructure.Tests/Postgres/ReadFixtureSourceDriftTests.cs`
14. `server/tests/BrewBotApp.Get.IntegrationTests/Queries/ReadFixtureProfileReadTests.cs`
15. `artifacts/reusable/get-test-scenarios.json`
16. `docs/superpowers/reports/2026-12-01-brew-measurement-profile-registration-antigravity.md`

Pre-existing local user modifications (`AGENTS.md`, `GEMINI.md`, `docs/agent-collaboration.md`, `docs/architecture/2026-10-09-infrastructure-review.md`, `docs/superpowers/plans/2026-12-01-brew-measurement-profile-registration.md`, `external knowledge/`) were left untouched. No files were staged, committed, merged, or pushed.

## Verification

- **Environment**: .NET SDK `10.0.401`, `16` logical processors (`[Environment]::ProcessorCount`), `Release` configuration (`net10.0`).
- **Concurrency settings**: `dotnet build -m` (bare `-m`); test runs used `--no-build --no-restore -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0` (`WorkerProcessorCount=16` recorded in GET verification summary).
- **Reader configuration**: Verified `BREWBOT_TEST_READ_CONNECTION`, `BREWBOT_TEST_READ_GENERATION`, `BREWBOT_TEST_READ_FIXTURE_PROFILE`, `BREWBOT_TEST_READ_ENV_FILE`, and `BREWBOT_TEST_GET_ENV_FILE` had no conflicting `Process` or `User` overrides. `.env.get-tests.local` had `BREWBOT_TEST_READ_FIXTURE_PROFILE="brew-session-detail-v1"` and retained identical SHA-256 `4eabd3fcd12a7a8ace669d2adc6ac730839b54004fedea86e17d4482af7a6e89` before and after all runs. Zero secrets appeared in logs (`Password=` scan count: `0`).

### Stage 1: Behavioral RED Evidence

1. **Stage A RED (tests + compile constant `BrewMeasurementId` only, unregistered profile/protected names/archive)**:
   - `dotnet build server/BrewBotApp.slnx -c Release -m` -> Exit `0` (`18.268 s`).
   - Concurrent Infrastructure RED (`dotnet test server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj -c Release -f net10.0 --no-build --no-restore --filter 'FullyQualifiedName~BrewMeasurement|FullyQualifiedName~BrewSessionDetail|FullyQualifiedName~BrewPlanResourcesFixtureProfileTests|FullyQualifiedName~ReadFixtureProfile|FullyQualifiedName~ReadFixtureSourceDriftTests' --logger 'trx;LogFileName=infra-red-a.trx' --results-directory .artifacts\prep-measure-get-01c\red-a -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`) -> Exit `1` (`33.907 s` wrapper, `32.154 s` TRX): Total `365`, Executed `365`, Passed `314`, Failed `51`, Skipped `0`. Failures: `10` new profile cases failed on absent registration (`Resolve("brew-measurement-v1")` threw `InvalidOperationException`), missing archive (`brew-session-detail-fixtures.pre-measurement.manifest.json`), or generator CLI exit `1`; `6` new `ReadFixtureSourceDriftTests` cases failed (`2` drift mirror cases exited `1`, `4` protected filename/casing cases exited `0` and overwrote marker instead of refusing); `35` predecessor snapshot cases failed because `ReadFixtureProfiles.cs` changed before predecessor source-hash refresh.
   - Concurrent GET RED (`powershell -NoProfile -NonInteractive -File artifacts/reusable/verify-get-queries.ps1 -Scenarios 'fixture.profile' -EnvFile .env.get-tests.local -NoBuild`) -> Exit `1` (`8.241 s` wrapper): Discovered `104` catalogued methods across all `15` scenarios; executed `4` methods in `fixture.profile`: Passed `1` (`Unselected_profile_refuses_the_active_generation_using_only_reader_preflight`), Failed `3` (`Measurement_and_session_detail_profiles_are_not_interchangeable_on_the_active_store` threw `InvalidOperationException` at `ReadFixtureProfiles.Resolve("brew-measurement-v1")`; `2` existing session-detail/resource cases flagged stale snapshot due to `ReadFixtureProfiles.cs` edit).
2. **Stage B RED (minimal `BrewMeasurementReadFixtureProfile` scaffold returning empty manifest / `FileNotFoundException` / `NotImplementedException`, no 23-path closure, no protected filenames)**:
   - `dotnet build server/BrewBotApp.slnx -c Release -m` -> Exit `0` (`14.126 s`).
   - Concurrent Infrastructure RED (`FullyQualifiedName~BrewMeasurementReadFixtureProfileTests|FullyQualifiedName~ReadFixtureSourceDriftTests`) -> Exit `1` (`29.286 s` wrapper, `27.643 s` TRX): Total `59`, Executed `59`, Passed `45`, Failed `14`, Skipped `0`. Confirmed downstream assertion RED: empty schema/data SHA (`""`), `23`-file fingerprint mismatch (`""`), missing candidate manifest (`FileNotFoundException`), missing archive (`3` cases), `NotImplementedException` instead of `OperationCanceledException` on cancellation guard, source-drift mirror assertions (`Assert.NotEqual("", "")` for `measurement-encoder` and `measurement-query`), and `4` unprotected filename overwrites (`Assert.NotEqual(0, 0)`).
   - Concurrent GET RED (`verify-get-queries.ps1 -Scenarios 'fixture.profile' -EnvFile .env.get-tests.local -NoBuild`) -> Exit `1` (`7.983 s` wrapper): Total `4`, Passed `1`, Failed `3`; `Measurement_and_session_detail_profiles_are_not_interchangeable_on_the_active_store` failed closed on missing candidate manifest (`FileNotFoundException`) instead of reaching `ReadTestDatabase.ValidateAsync()`.

### Stage 2: Implementation, Asset Generation & Final GREEN Verification

1. **Pre-generation style & manifest generation**:
   - Copied `brew-session-detail-fixtures.manifest.json` to `brew-session-detail-fixtures.pre-measurement.manifest.json` (SHA-256 `5a003ce9022cc28a4b43a62f651898ae613fc1c264eb90e634597fa4c72b0312`).
   - Ran `dotnet tool restore`, `dotnet format style`, `dotnet csharpier format .`, `scripts/check-code-style.ps1` (542 files clean), built `BrewBotApp.TestSupport.csproj` (`-c Release -m`, `5.71 s`, 0 warnings/errors), generated `brew-measurement-fixtures.manifest.json`, verified isolated byte-for-byte reproduction, and refreshed only `fixtureSourceSha256` in the 3 predecessor manifests.
2. **Final formatted style & build sequence (after all asset changes)**:

| Step | Command | Exit Code | Result & Timing |
| --- | --- | --- | --- |
| Tool restore | `dotnet tool restore` | `0` | Restored `dotnet-ef` `10.0.12` and `csharpier` `1.3.0` (`0.425 s`) |
| Analyzer style | `dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore` | `0` | Clean (`17.863 s`) |
| Formatter | `dotnet csharpier format .` | `0` | Clean (`0.993 s`) |
| Style check | `powershell -NoProfile -NonInteractive -File scripts/check-code-style.ps1` | `0` | Checked `542` files (`22.132 s`) |
| Final Release build | `dotnet build server/BrewBotApp.slnx -c Release -m` | `0` | `0` Warning(s), `0` Error(s); MSBuild `00:00:10.90` (`11.265 s` wrapper) |

3. **Concurrent final verification against the final Release build**:

| Gate | Command | Exit Code | Result & Timing |
| --- | --- | --- | --- |
| Infrastructure tests (concurrent) | `dotnet test server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj -c Release -f net10.0 --no-build --no-restore --filter 'FullyQualifiedName~BrewMeasurement\|FullyQualifiedName~BrewSessionDetail\|FullyQualifiedName~BrewPlanResourcesFixtureProfileTests\|FullyQualifiedName~ReadFixtureProfile\|FullyQualifiedName~ReadFixtureSourceDriftTests' --logger 'trx;LogFileName=infra-green.trx' --results-directory .artifacts\prep-measure-get-01c\green -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0` | `0` | Discovered `--list-tests`: `365`; Executed: `365`, Passed: `365`, Failed: `0`, Skipped: `0` (`37.732 s` wrapper, `36.031 s` TRX). Includes `BrewMeasurementReadFixtureProfileTests` `18/18` and `ReadFixtureSourceDriftTests` `41/41`. |
| All 15 GET scenarios (concurrent) | `powershell -NoProfile -NonInteractive -File artifacts/reusable/verify-get-queries.ps1 -Scenarios 'inventory.summary,inventory.detailed,inventory.packages,inventory.reservations,canonical.search,recipes.list,recipes.detail,equipment.list,equipment.detail,fixture.profile,plans.list,plans.resources,sessions.list,sessions.detail,plans.detail' -EnvFile .env.get-tests.local -NoBuild` | `0` | All `15` scenarios (`104` catalogued methods): Executed `104`, Passed `104`, Failed `0`, Skipped `0`, MissingCoverage `0`; Discovery `2.287 s`, Tests `16.84 s`, Script total `19.279 s` (`21.425 s` wrapper); Worker processors `16` / Logical `16`. Includes `fixture.profile` `4/4` (`Measurement_and_session_detail_profiles_are_not_interchangeable_on_the_active_store` rejected `brew-measurement-v1` on the active `brew-session-detail-v1` store via SELECT-only preflight). |
| Whitespace / diff check | `git diff --check` | `0` | Clean (`0` trailing whitespace on modified tracked files and new `.cs` files) |

## Limitations & Targeted Integration Scope

- Under the [targeted integration policy](../../decisions/2026-10-11-targeted-integration-tests.md), no mutating or round-trip integration suite was run.
- Only the existing persistent read-only `brew-session-detail-v1` database configured in `.env.get-tests.local` was queried via SELECT-only verification.
- Positive live verification of `BrewMeasurementReadFixtureProfile.ComputeLiveTableManifestsAsync` against a 29-table measurement dataset remains deferred until the separately authorized measurement fixture rollout.
- No fixture rollout, maintenance CLI implementation, schema migration, Application query change, or tool card update was performed.

## Cleanup and Retained Evidence

- **Deleted**:
  - `.artifacts/prep-measure-get-01c/repro/` (4 intermediate manifest generation copies)
  - `.artifacts/prep-measure-get-01c/red-a/build.log`, `.artifacts/prep-measure-get-01c/red-b/build.log`
  - `.artifacts/prep-measure-get-01c/green/tool-restore.log`, `format-style.log`, `csharpier.log`
- **Retained** (for Codex independent acceptance; all ignored under `.artifacts/`):
  - `.artifacts/prep-measure-get-01c/red-a/` (`infra-red-a.trx`, `infra-red-a.log`, `get-red-a.log`) and `.artifacts/get-verification/cb4bdab428f5498a8a6282eb99af93df/` — Stage A RED evidence
  - `.artifacts/prep-measure-get-01c/red-b/` (`infra-red-b.trx`, `infra-red-b.log`, `get-red-b.log`) and `.artifacts/get-verification/2ef531aae78143629ad278aad32f46b9/` — Stage B RED evidence
  - `.artifacts/prep-measure-get-01c/green/` (`build.log`, `check-code-style.log`, `infra-green.trx`, `infra-green.log`, `get-green.log`) and `.artifacts/get-verification/222b0d4c4d854e449acd4cd2be542b6b/` (`summary.json`, `discovery.log`, `tests.log`, `results/get-tests.trx`) — final GREEN evidence
- **Cleanup failures**: None.

## Confirmation

All task commands and file writes for `PREP-MEASURE-GET-01C` have stopped.
