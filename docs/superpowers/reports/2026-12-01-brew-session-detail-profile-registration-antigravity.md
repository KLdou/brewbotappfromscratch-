# Brew session detail profile registration implementation report (`PREP-BREW-DETAIL-01D`)

## Assignment

- **Task ID**: `PREP-BREW-DETAIL-01D` — Register `BrewSession` detail candidate profile with protected reproducible manifest and active-reader compatibility
- **Executor**: Antigravity/Gemini (`file` transport, session `26ab51cc-6438-43b3-a162-0ad46522f411`)
- **Worktree / Branch**: `D:\Projects\brewbotappfromscratch` on `feat/application`
- **Baseline Commit**: `078959ad81f37751f9d05d14e63caf86a4ec0658`
- **Plan**: [2026-11-30-brew-session-detail-profile-registration.md](../plans/2026-11-30-brew-session-detail-profile-registration.md)
- **Codex RED Report**: [2026-11-30-brew-session-detail-profile-registration-red-codex.md](2026-11-30-brew-session-detail-profile-registration-red-codex.md)

## Implemented Changes

1. **Candidate Profile Implementation** in [BrewSessionDetailReadFixtureProfile.cs](../../../server/tests/BrewBotApp.TestSupport/Postgres/Reads/BrewSessionDetailReadFixtureProfile.cs):
   - Created `internal sealed class BrewSessionDetailReadFixtureProfile : IReadFixtureProfile` with `Id => ReadFixtureProfiles.BrewSessionDetailId` (`"brew-session-detail-v1"`).
   - Implemented `LoadExpectedManifest()` loading `brew-session-detail-fixtures.manifest.json` from output or repository fallback and failing closed (`InvalidOperationException`) if `expected.Matches(generated, out _)` fails.
   - Implemented `CreateCurrentManifest(...)` retaining supplied schema SHA-256 and migrations, hashing observed tables with `ReadDatabaseManifest.ComputeFixtureSha256`, and computing `MigrationSourceSha256` and `FixtureSourceSha256` via `ReadFixtureProfileSourceFingerprint.ComputeCurrent(this.Id, ...)`.
   - Implemented `ComputeLiveTableManifestsAsync(NpgsqlConnection, CancellationToken)` checking cancellation before null connection, awaiting `BrewPlanResourcesReadFixtureProfile.ComputeLiveTableManifestsAsync` on the caller-owned connection, executing the four untracked scalar queries from `BrewSessionDetailFixtureQueries` via `BrewBotDbContext` (`contextOwnsConnection: false`), and calling `BrewSessionDetailFixtureProfileData.Compose(...)` to recompute `domain_operation` and return all 25 actual table manifests.

2. **Profile Registry** in [ReadFixtureProfiles.cs](../../../server/tests/BrewBotApp.TestSupport/Postgres/Reads/ReadFixtureProfiles.cs):
   - Added `public const string BrewSessionDetailId = "brew-session-detail-v1";`.
   - Updated `Resolve`, `GenerateExpectedManifest`, and `GetManifestFileName` to map exact ordinal `"brew-session-detail-v1"` to `BrewSessionDetailReadFixtureProfile` and `"brew-session-detail-fixtures.manifest.json"`, preserving `"baseline-v1"` default and strict non-baseline matching.

3. **Source Fingerprint Closure** in [ReadFixtureProfileSourceFingerprint.cs](../../../server/tests/BrewBotApp.TestSupport/Postgres/Reads/ReadFixtureProfileSourceFingerprint.cs):
   - Extended the 13-path `brew-plan-resources-v1` source list with the five detail paths (`Fixtures/Reads/BrewSessionDetailFixtureData.cs`, `Fixtures/Reads/BrewSessionDetailFixtureEncoder.cs`, `Fixtures/Reads/BrewSessionDetailFixtureProfileData.cs`, `Postgres/Reads/BrewSessionDetailFixtureQueries.cs`, `Postgres/Reads/BrewSessionDetailReadFixtureProfile.cs`) into the 18-path `brewSessionDetailSourcePaths` closure.
   - Wired `BrewSessionDetailReadFixtureProfile` in `ComputeCurrent(string, string)`.

4. **Output Assets & CLI Protection**:
   - Updated [BrewBotApp.TestSupport.csproj](../../../server/tests/BrewBotApp.TestSupport/BrewBotApp.TestSupport.csproj) to copy `brew-plan-resources-fixtures.pre-session-detail.manifest.json` and `brew-session-detail-fixtures.manifest.json` to output (`PreserveNewest`).
   - Updated `protectedManifestFileNames` in [Program.cs](../../../server/tests/BrewBotApp.TestSupport/Program.cs) (`generate-manifest` branch) to protect `"brew-plan-resources-fixtures.pre-session-detail.manifest.json"` and `"brew-session-detail-fixtures.manifest.json"` (including case-insensitive overwrite protection from baseline/other profiles).

5. **Checked-In Manifests**:
   - Generated reproducible [brew-session-detail-fixtures.manifest.json](../../../server/tests/BrewBotApp.TestSupport/Fixtures/Reads/brew-session-detail-fixtures.manifest.json) from final formatted source (`25` tables, `fixtureSha256`: `60d0ce8119aa3a02241e1a0522ab97671d063191c421dd72cbe7aee451c42b6c`, `fixtureSourceSha256`: `b9a3e04e55bbb684dd677157ccaf3bbd7d55191211833aaf37e8293d84667f28`, file SHA-256: `5a003ce9022cc28a4b43a62f651898ae613fc1c264eb90e634597fa4c72b0312`; byte-for-byte reproducibility confirmed across two independent runs).
   - Refreshed only `fixtureSourceSha256` in [brew-plan-fixtures.manifest.json](../../../server/tests/BrewBotApp.TestSupport/Fixtures/Reads/brew-plan-fixtures.manifest.json) (`66061ffb68b900630e23645d1e8e6addc5a1ff58a8d670425362240ef0aa1b36` -> `5f890339080388cb32a9ed33ae826fd6aa86ca65d252e06d69faf53e5618343a`, `fixtureSha256` preserved: `885f2d73bd307dba92074c7b368c3e7788a4fd99a84d895aed350673b23a2189`) and [brew-plan-resources-fixtures.manifest.json](../../../server/tests/BrewBotApp.TestSupport/Fixtures/Reads/brew-plan-resources-fixtures.manifest.json) (`76bebf6b82dbc962dcbe2bc7d7b726230d2276333433fb16eab2290363382471` -> `62aa3f0562ba4fb33a00b47dc9cabc25ef10e6fa890a0dfc6bd78ed6dc1223b1`, `fixtureSha256` preserved: `a3911c7e96d325e781cc95c1e277951673c25c45ebd4b1cc238497bc0d7f5367`), preserving all other bytes.

## Files Written and Frozen Checksums

Only the nine assigned write paths were written/updated:

1. `server/tests/BrewBotApp.TestSupport/Postgres/Reads/BrewSessionDetailReadFixtureProfile.cs`
2. `server/tests/BrewBotApp.TestSupport/Postgres/Reads/ReadFixtureProfiles.cs`
3. `server/tests/BrewBotApp.TestSupport/Postgres/Reads/ReadFixtureProfileSourceFingerprint.cs`
4. `server/tests/BrewBotApp.TestSupport/BrewBotApp.TestSupport.csproj`
5. `server/tests/BrewBotApp.TestSupport/Program.cs`
6. `server/tests/BrewBotApp.TestSupport/Fixtures/Reads/brew-session-detail-fixtures.manifest.json`
7. `server/tests/BrewBotApp.TestSupport/Fixtures/Reads/brew-plan-fixtures.manifest.json`
8. `server/tests/BrewBotApp.TestSupport/Fixtures/Reads/brew-plan-resources-fixtures.manifest.json`
9. `docs/superpowers/reports/2026-12-01-brew-session-detail-profile-registration-antigravity.md`

All 12 frozen SHA-256 checksums matched before claiming `RUNNING` and after final verification (`12/12`):

| File | Verified SHA-256 |
| --- | --- |
| `docs/superpowers/plans/2026-11-30-brew-session-detail-profile-registration.md` | `3c738af40facdae2014450a68322df59157d8b125e1ef83a6c2bf31dc9e9d68c` |
| `docs/superpowers/reports/2026-11-30-brew-session-detail-profile-registration-red-codex.md` | `39710f617d8bd25e50a34bf90cfd2b751fa46d67e7b4a606b578a7fcddfad686` |
| `artifacts/reusable/get-test-scenarios.json` | `4b6596c0d9cec079f57aa387666169ba78d03bf8e8ff34effc55af4bdd0ad8f9` |
| `server/tests/BrewBotApp.Get.IntegrationTests/Queries/ReadFixtureProfileReadTests.cs` | `e1b849a5e481e8ce69b4651783444f7b54bb95bc21cc318b65aeb94ac997e679` |
| `server/tests/BrewBotApp.Infrastructure.Tests/Postgres/BrewSessionDetailReadFixtureProfileTests.cs` | `dffe9eabc7a76801d461f6aebae3e5e0489f0f43aef19b45b27165c3bf7a313a` |
| `server/tests/BrewBotApp.Infrastructure.Tests/Postgres/ReadFixtureSourceDriftTests.cs` | `05986a5f8582baa051bf59aebfd7c6b5819fd3814720008a8adb162830461f87` |
| `server/tests/BrewBotApp.TestSupport/Fixtures/Reads/brew-plan-resources-fixtures.pre-session-detail.manifest.json` | `677c9f6f8e9c33a545780deec578af1791b5d2e087996e969be636439f9ef33e` |
| `server/tests/BrewBotApp.TestSupport/Fixtures/Reads/brew-plan-fixtures.pre-resources.manifest.json` | `e8829b127456891fc5e8553c5ed6dce98515307d51f97d318fb29619a1da8f13` |
| `server/tests/BrewBotApp.TestSupport/Fixtures/Reads/read-fixtures.manifest.json` | `9761bfb36da88413654cae9825a562d8ca0fbff2f05a370f495b70b714b755c3` |
| `server/tests/BrewBotApp.TestSupport/Fixtures/Reads/BrewSessionDetailFixtureEncoder.cs` | `948a83e92fad11af7a50d7be1c5ce8180e005db8dcbd14f436df2c1f534aa83c` |
| `server/tests/BrewBotApp.TestSupport/Fixtures/Reads/BrewSessionDetailFixtureProfileData.cs` | `a47c4f2d4b1e37d03553d65e175aa533902fa015bdc58ef76f8cafc24031761a` |
| `server/tests/BrewBotApp.TestSupport/Postgres/Reads/BrewSessionDetailFixtureQueries.cs` | `3ff6e61f162e67729d57b009639345d003638b25fd58f704cf15cb69e87ede82` |

## Verification

- **Environment**: `16` logical processors, `Release` configuration (`net10.0`).
- **Concurrency settings**: `dotnet build -m` (bare `-m`), test projects executed concurrently with `--no-build --no-restore -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0` (`WorkerProcessorCount=16`).
- **Reader Configuration**: Verified no conflicting `Process`/`User`/`Machine` overrides for `BREWBOT_TEST_READ_CONNECTION`, `BREWBOT_TEST_ADMIN_CONNECTION`, `BREWBOT_TEST_RUNTIME_CONNECTION`, `BREWBOT_TEST_READ_GENERATION`, `BREWBOT_TEST_READ_FIXTURE_PROFILE`, `BREWBOT_TEST_READ_ENV_FILE`, or `BREWBOT_TEST_GET_ENV_FILE`. `.env.get-tests.local` SHA-256 remained unchanged before and after (`a97c70e621e1d34ad6bc2328d2a89d267ff82a3b26541ca239f3d2c1812f521e`).

| Step | Command | Exit Code | Result & Timing |
| --- | --- | --- | --- |
| Tool restore & style format | `dotnet tool restore`; `dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore` | `0`, `0` | Tools restored (`0.41 s`); style formatted (`16.36 s`) |
| CSharpier formatting | `dotnet csharpier format .` | `0` | Formatted 519 files in 494 ms (`0.89 s` wall time) |
| Style check | `powershell -NoProfile -NonInteractive -File scripts/check-code-style.ps1` | `0` | Checked 519 files in 1835 ms (`21.16 s` wall time) |
| Solution build | `dotnet build server/BrewBotApp.slnx -c Release -m` | `0` | 0 Warning(s), 0 Error(s); MSBuild `00:00:02.61` (`2.98 s` wall time) |
| Pure profile/drift tests (concurrent) | `dotnet test server/tests/BrewBotApp.Infrastructure.Tests -c Release --no-build --no-restore --filter 'FullyQualifiedName~BrewSessionDetailReadFixtureProfileTests\|FullyQualifiedName~BrewSessionDetailFixtureProfileDataTests\|FullyQualifiedName~BrewPlanResourcesFixtureProfileTests\|FullyQualifiedName~ReadFixtureSourceDriftTests\|FullyQualifiedName~ReadFixtureProfileTests' --results-directory D:\Projects\brewbotappfromscratch\.artifacts\brew-session-detail-profile-registration-antigravity --logger 'trx;LogFileName=profile-pure-green.trx' -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0` | `0` | Total: `97`, Passed: `97`, Failed: `0`, Skipped: `0`; Duration: `16 s` (`22.16 s` wall time) |
| Persistent GET compatibility (concurrent) | `powershell -NoProfile -NonInteractive -File artifacts/reusable/verify-get-queries.ps1 -Scenarios 'inventory.summary,inventory.detailed,inventory.packages,inventory.reservations,canonical.search,recipes.list,recipes.detail,equipment.list,equipment.detail,fixture.profile,plans.list,plans.resources,sessions.list,plans.detail' -EnvFile .env.get-tests.local -NoBuild` | `0` | All `14` catalogued scenarios (`97` methods): Executed `97`, Passed `97`, Missing coverage `0` (`4.635 s` discovery, `21.007 s` test duration, `25.816 s` script total, `27.724 s` wall time). Includes candidate preflight rejection on active `brew-plan-resources-v1` store (`Session_detail_and_resource_profiles_are_not_interchangeable_on_the_active_store`). |
| Diff whitespace check | `git diff --check -- <8 modified/created non-report task files>` | `0` | Clean |

## Scope & Targeted Integration Policy

- Used only the persistent read-only `brew-plan-resources-v1` reader via `.env.get-tests.local` (no credentials printed; `.env.get-tests.local` bytes preserved).
- No admin connection, database provisioning, migration, fixture rollout/load, settings/registry edits, or mutating/round-trip integration tests were performed.
- Positive live execution of `brew-session-detail-v1` projections against a rolled-out database remains deferred until the separately authorized data rollout step.
- User-owned dirty agent-rule files (`AGENTS.md`, `GEMINI.md`, `docs/agent-collaboration.md`) were left untouched.
- No files were staged, committed, merged, or pushed.

## Cleanup and Retained Evidence

- **Deleted**: `.artifacts/brew-session-detail-profile-registration-temp/` (temporary manifest generation copies used for source-hash extraction and reproducibility check).
- **Retained**:
  - `.artifacts/brew-session-detail-profile-registration-antigravity/profile-pure-green.trx` (`163,901` bytes)
  - `.artifacts/get-verification/7f94c65a99114df8b3ab3e064ea74f74/` (`summary.json`, `get-tests.trx`, `discovery.log`, `tests.log`)
  Retained for Codex independent acceptance; to be cleaned up by Codex after acceptance.
- **Cleanup failures**: None.

## Confirmation

All task writes and verification commands for `PREP-BREW-DETAIL-01D` have stopped before publishing `RESULT`.
