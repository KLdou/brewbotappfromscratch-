# PREP-INV-HISTORY-01C Report (Antigravity / Gemini)

- **Task ID:** `PREP-INV-HISTORY-01C`
- **Plan:** [2026-12-03-inventory-history-profile-registration.md](file:///d:/Projects/brewbotappfromscratch/docs/superpowers/plans/2026-12-03-inventory-history-profile-registration.md)
- **Session ID:** `7ad3cd5f-2154-473d-a2f1-aa2a7316790b`
- **Worktree / Branch:** `D:\Projects\brewbotappfromscratch` (`feat/application`, baseline `d9c675da3c5350712bbd30818d50d992dab1a25b`)
- **Outcome:** `blocked` (implementation, manifests, formatting, final solution build, all `231` targeted `Infrastructure.Tests` unit/manifest/source-drift tests, and all `5` `fixture.profile` GET integration tests pass; the remaining `111` GET integration tests in the `116`-test `17`-scenario run fail at container validation due to an out-of-allowlist DI mismatch in [PersistentGetFixture.cs](file:///d:/Projects/brewbotappfromscratch/server/tests/BrewBotApp.Get.IntegrationTests/PersistentGetFixture.cs#L92-L114))

## Summary of Changes

### Profile Registration & Source Fingerprint
- Created [InventoryHistoryReadFixtureProfile.cs](file:///d:/Projects/brewbotappfromscratch/server/tests/BrewBotApp.TestSupport/Postgres/Reads/InventoryHistoryReadFixtureProfile.cs) implementing `IReadFixtureProfile` for `inventory-history-v1`:
  - Resolves and validates `inventory-history-fixtures.manifest.json` against `GenerateCurrentExpectedManifest()` (throws on missing/stale snapshot).
  - Checks cancellation before the null guard in `ComputeLiveTableManifestsAsync`, reuses the caller's open `NpgsqlConnection` to compute predecessor table manifests through `BrewMeasurementReadFixtureProfile`, sequentially queries `BrewSessionDetailFixtureQueries.Operations` and `InventoryHistoryFixtureQueries.Transactions` via a non-owning `BrewBotDbContext`, and composes the live manifest via `InventoryHistoryFixtureProfileData.Compose`.
  - Preserves supplied facts in `CreateCurrentManifest` and computes `FixtureSourceSha256` from the 28-path `inventory-history-v1` closure.
- Registered `ReadFixtureProfiles.InventoryHistoryId = "inventory-history-v1"` in [ReadFixtureProfiles.cs](file:///d:/Projects/brewbotappfromscratch/server/tests/BrewBotApp.TestSupport/Postgres/Reads/ReadFixtureProfiles.cs) (`Resolve`, `GenerateExpectedManifest`, `GetManifestFileName`), preserving ordinal resolution and all prior profiles.
- Extended [ReadFixtureProfileSourceFingerprint.cs](file:///d:/Projects/brewbotappfromscratch/server/tests/BrewBotApp.TestSupport/Postgres/Reads/ReadFixtureProfileSourceFingerprint.cs) with `inventoryHistorySourcePaths` (appending the 5 exact `InventoryHistory*` paths to the 23-path measurement closure for a 28-path closure) and mapped `InventoryHistoryReadFixtureProfile` in `ComputeCurrent`.
- Protected `"brew-measurement-fixtures.pre-inventory-history.manifest.json"` and `"inventory-history-fixtures.manifest.json"` in `protectedManifestFileNames` inside [Program.cs](file:///d:/Projects/brewbotappfromscratch/server/tests/BrewBotApp.TestSupport/Program.cs#L140-L153).

### Fixture Manifest Assets & Attributes
- Archived exact predecessor manifest bytes from `brew-measurement-fixtures.manifest.json` into [brew-measurement-fixtures.pre-inventory-history.manifest.json](file:///d:/Projects/brewbotappfromscratch/server/tests/BrewBotApp.TestSupport/Fixtures/Reads/brew-measurement-fixtures.pre-inventory-history.manifest.json) (verified file SHA-256: `d090321137eb4fde4d9299388e07040c0cb89c2fdd48dfebd2d63d475f175ad4`).
- Generated [inventory-history-fixtures.manifest.json](file:///d:/Projects/brewbotappfromscratch/server/tests/BrewBotApp.TestSupport/Fixtures/Reads/inventory-history-fixtures.manifest.json) offline via `BrewBotApp.TestSupport.dll generate-manifest --fixture-profile inventory-history-v1` and verified byte-for-byte reproducibility against an isolated `.artifacts/` output directory (file SHA-256: `a957c98f660b707ab3ec76ff6de7a344471826a138a00fa0e9e453b79bcacf8a`):
  - Table count: `30` (28 unchanged predecessor tables)
  - `domain_operation`: `rowCount = 28`, `contentSha256 = 803ebf825ed6ef4dc51056184291d54ace712050a35462dea832d1956faa5279`
  - `inventory_transaction`: `rowCount = 6`, `contentSha256 = 6b4f06cffcfc6069fc35a66ddb5b33c26764aa0f049afcd2f91203031ca62af1`
  - Aggregate `fixtureSha256`: `164d7721ea8c6dd623640c89492f5d7eac2ede49a95a8b9121c967f52a7d63df`
  - `fixtureSourceSha256`: `370b9a09d34eb88883b840444ccc1e10c1109d2057ec86fc5aa6469561472579`
- Updated only `fixtureSourceSha256` in the four active predecessor manifests (all counts, hashes, schema hashes, and baseline/archive files preserved intact):
  - [brew-plan-fixtures.manifest.json](file:///d:/Projects/brewbotappfromscratch/server/tests/BrewBotApp.TestSupport/Fixtures/Reads/brew-plan-fixtures.manifest.json): `7a1bfb7fdfe1c363f1b7d913a6cf22a56f634e684ecf7b934403ad40e5eb2966` -> `06ea8ad16890d41297eeef8cef18484ab2754575f345de85af771eb5fddfccf2` (file SHA-256 `730c84762329f7360b62ff7862ec66bbef20e77352bedbada3d3d70ad3b43a27`)
  - [brew-plan-resources-fixtures.manifest.json](file:///d:/Projects/brewbotappfromscratch/server/tests/BrewBotApp.TestSupport/Fixtures/Reads/brew-plan-resources-fixtures.manifest.json): `12656b7662b71f5e8c9561a7a596154ca516fb5ce1fa68a9775f3462dca5b8a4` -> `1c1721f40f22126e0a09ee8eb68bade2044d9de261beaba2b0b06ae7c94ddfdf` (file SHA-256 `0017064b251c56d07f72c3f81398e3f6f92efa1fe3f4e9ee9573818a977ea3c3`)
  - [brew-session-detail-fixtures.manifest.json](file:///d:/Projects/brewbotappfromscratch/server/tests/BrewBotApp.TestSupport/Fixtures/Reads/brew-session-detail-fixtures.manifest.json): `b4808a182775b0325d26d1f87b11c9baf5ef0f0a54c5ab3985ae031acdac1bbb` -> `968b2b3244aa80f2a475b4e1974d85dd1a96da9a9ae9c5f39d03cba27f4c478e` (file SHA-256 `96cfc602a05a908e967ea5308642641564bf6e2453beb79d23646d85945c402b`)
  - [brew-measurement-fixtures.manifest.json](file:///d:/Projects/brewbotappfromscratch/server/tests/BrewBotApp.TestSupport/Fixtures/Reads/brew-measurement-fixtures.manifest.json): `15ae89a67bbd7dc908b0068f5349f664395d6b9901261e2d885e8ff3274bcfcb` -> `a05205654f29ef0ecc6d031ebd483a92e280c6828557ef4bd395e1f20d795f21` (file SHA-256 `fdacca192e6a8a60b33c9e139fb4f478272a70735cf477dbf85a1a393f212bd2`)
- Registered both new manifests in [.gitattributes](file:///d:/Projects/brewbotappfromscratch/.gitattributes#L12-L14) (`-text whitespace=cr-at-eol`) and [BrewBotApp.TestSupport.csproj](file:///d:/Projects/brewbotappfromscratch/server/tests/BrewBotApp.TestSupport/BrewBotApp.TestSupport.csproj#L35-L40) (`PreserveNewest`).

### Tests & GET Catalog
- Added [InventoryHistoryReadFixtureProfileTests.cs](file:///d:/Projects/brewbotappfromscratch/server/tests/BrewBotApp.Infrastructure.Tests/Postgres/InventoryHistoryReadFixtureProfileTests.cs) covering ordinal/whitespace/casing registration, candidate snapshot validation, offline guards/cancellation, exact 30-table manifest & digest verification, predecessor archive bytes, CLI generation/refusal of archives and casing/whitespace variants, baseline custom output preservation, and synthetic settings round-trip against the candidate profile.
- Extended [ReadFixtureSourceDriftTests.cs](file:///d:/Projects/brewbotappfromscratch/server/tests/BrewBotApp.Infrastructure.Tests/Postgres/ReadFixtureSourceDriftTests.cs) with `inventory-history-v1` 28-path source drift detection across all 5 new source files, protected/non-baseline filename checks, Windows-normalized targets, and stale-loader tests.
- Added `Inventory_history_and_measurement_profiles_are_not_interchangeable_on_the_active_store` to [ReadFixtureProfileReadTests.cs](file:///d:/Projects/brewbotappfromscratch/server/tests/BrewBotApp.Get.IntegrationTests/Queries/ReadFixtureProfileReadTests.cs#L62-L74) and to the `fixture.profile` scenario in [get-test-scenarios.json](file:///d:/Projects/brewbotappfromscratch/artifacts/reusable/get-test-scenarios.json#L122-L132) (`17` scenarios, `116` total catalogued methods).

## Verification Evidence

- **CPU / Concurrency Environment:** `LOGICAL_PROCESSORS=16`; build used `-m`; test runs used `RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`; unit (`Infrastructure.Tests --no-build`) and GET (`verify-get-queries.ps1 -NoBuild`) verification ran concurrently against the same Release binaries.
- **TDD RED Run (before implementing `InventoryHistoryReadFixtureProfile` and registry/source wiring):**
  - Command: `dotnet test server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj -c Release -f net10.0 --filter 'FullyQualifiedName~InventoryHistoryFixture|FullyQualifiedName~InventoryHistoryReadFixtureProfileTests|FullyQualifiedName~BrewMeasurementFixture|FullyQualifiedName~ReadFixtureProfile|FullyQualifiedName~ReadFixtureSourceDriftTests' -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`
  - Exit / Result: Exit `1` (`Failed: 48, Passed: 183, Skipped: 0, Total: 231, Duration: 1 m 10 s`). Failures were behavioral RED exceptions (`InvalidOperationException: The requested read fixture profile is unsupported.` for `inventory-history-v1`, plus expected source-drift mismatch on `ReadFixtureProfiles.cs` prior to updating `brew-measurement` source tokens). Saved at `.artifacts/inventory-history-profile-registration/red-infrastructure.txt`.
- **Style & Format Verification:**
  - `dotnet tool restore` -> Exit `0`
  - `dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore` -> Exit `0`
  - `dotnet csharpier format server` -> Exit `0` (`Formatted 787 files in 451ms.`)
  - `powershell -NoProfile -NonInteractive -File scripts/check-code-style.ps1` -> Exit `1`; all `159` error header lines (`3` wrapped lines without path prefix, all corresponding to `.\\Calculators\\...`) are pre-existing findings in untouched root `Calculators/`. Log saved at `.artifacts/inventory-history-profile-registration/check-code-style.txt`.
  - `dotnet csharpier check server` -> Exit `0` (`Checked 787 files in 2451ms.`)
  - `dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --verify-no-changes --no-restore` -> Exit `0`
- **Final Solution Build:**
  - Command: `dotnet build server/BrewBotApp.slnx -c Release -m`
  - Exit / Timing: Exit `0`, `0 Warning(s)`, `0 Error(s)`, MSBuild `00:00:04.43` (`ELAPSED_MS=4815`).
- **GREEN Unit & Source-Drift Run (`--no-build`):**
  - Command: `dotnet test server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj -c Release -f net10.0 --no-build --no-restore --filter 'FullyQualifiedName~InventoryHistoryFixture|FullyQualifiedName~InventoryHistoryReadFixtureProfileTests|FullyQualifiedName~BrewMeasurementFixture|FullyQualifiedName~ReadFixtureProfile|FullyQualifiedName~ReadFixtureSourceDriftTests' -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`
  - Exit / Timing: Exit `0` (`Failed: 0, Passed: 231, Skipped: 0, Total: 231, Duration: 1 m 20 s`, `ELAPSED_MS=83600`). Saved at `.artifacts/inventory-history-profile-registration/green-infrastructure.txt`.
- **Persistent GET Verification (`.env.get-tests.local` against `brew-measurement-v1` store, `-NoBuild`):**
  - Command: `powershell -NoProfile -NonInteractive -File artifacts/reusable/verify-get-queries.ps1 -Scenarios 'inventory.summary,inventory.detailed,inventory.packages,inventory.reservations,canonical.search,recipes.list,recipes.detail,equipment.list,equipment.detail,fixture.profile,plans.list,plans.resources,sessions.list,sessions.detail,plans.detail,measurements.list,measurements.detail' -EnvFile .env.get-tests.local -NoBuild`
  - Exit / Timing: Exit `1` (`ELAPSED_MS=23525`); discovered/executed `116` methods across all `17` scenarios (`0` skipped).
  - Passed (`5/5` in `fixture.profile`, including the new test):
    - `Unselected_profile_refuses_the_active_generation_using_only_reader_preflight`
    - `Resource_profile_and_predecessor_are_not_interchangeable_on_the_active_store`
    - `Session_detail_and_resource_profiles_are_not_interchangeable_on_the_active_store`
    - `Measurement_and_session_detail_profiles_are_not_interchangeable_on_the_active_store`
    - `Inventory_history_and_measurement_profiles_are_not_interchangeable_on_the_active_store`
  - Failed (`111/116` — all `PersistentGetFixture`-backed tests, 1 distinct error):
    - `System.AggregateException : Some services are not able to be constructed` in [PersistentGetFixture.cs](file:///d:/Projects/brewbotappfromscratch/server/tests/BrewBotApp.Get.IntegrationTests/PersistentGetFixture.cs#L112) (`ValidateOnBuild = true`): `AddBrewBotApplication()` in [DependencyInjection.cs](file:///d:/Projects/brewbotappfromscratch/server/src/BrewBotApp.Infrastructure/DependencyInjection.cs#L49-L51) registers `IInventoryReceiptCommands`, `IInventoryBalanceCommands`, and `IInventoryWasteCommands`, but `PersistentGetFixture.CreateSession` manually registers repositories without `IInventoryReceiptRepository`, `IInventoryBalanceRepository`, and `IInventoryWasteRepository`.
    - Because `PersistentGetFixture.cs` is outside `PREP-INV-HISTORY-01C`'s exact executor write scope, no out-of-scope edits were made; reported to Codex for resolution.
  - Saved logs: `.artifacts/inventory-history-profile-registration/get-verification.txt` and `.artifacts/get-verification/29547f481d4f4186966dae8d0916410b/results/get-tests.trx`.
- **Diff Whitespace Check:**
  - `git diff --check` -> Exit `0`.

## Limitations, Cleanup & Confirmation

- **Tooling note:** Context7 MCP is not available in this IDE session; implementation relied on existing repository contracts and precedent profile implementations (`BrewMeasurementReadFixtureProfile`, `BrewSessionDetailReadFixtureProfile`).
- **Database scope:** Dedicated SELECT-only `.env.get-tests.local` was preserved unmodified (`brew-measurement-v1`); no provisioning, migrations, writes, or fixture maintenance were executed.
- **Cleanup:** Removed temporary isolated manifest generation directory `.artifacts/inventory-history-profile-registration/tmp/` and empty temporary test folders `profile-settings/` and `regeneration-tests/`. Retained evidence logs in `.artifacts/inventory-history-profile-registration/` and `.artifacts/get-verification/29547f481d4f4186966dae8d0916410b/` (no credentials or connection strings written).
- **Stop confirmation:** All task commands and writes have stopped cleanly before publishing `RESULT`.
