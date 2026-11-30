# PREP-PLAN-RESOURCES-01F — Antigravity implementation report

- **Date:** 2026-11-30 (Europe/Minsk)
- **Task ID:** `PREP-PLAN-RESOURCES-01F` (Resource fixture updater and CLI wiring)
- **Executor:** Antigravity / Gemini
- **Repository / Branch:** `D:\Projects\brewbotappfromscratch`, `feat/application`
- **Baseline Commit:** `0fce0d288b55ae2cb010ffc15bab2f0940de959e`
- **Plan:** [2026-11-30-plan-resources-maintenance-wiring.md](file:///d:/Projects/brewbotappfromscratch/docs/superpowers/plans/2026-11-30-plan-resources-maintenance-wiring.md)
- **RED Report:** [2026-11-30-plan-resources-maintenance-wiring-red-codex.md](file:///d:/Projects/brewbotappfromscratch/docs/superpowers/reports/2026-11-30-plan-resources-maintenance-wiring-red-codex.md)

## Implemented changes

1. **[BrewPlanResourcesFixtureBatchFactory.cs](file:///d:/Projects/brewbotappfromscratch/server/tests/BrewBotApp.TestSupport/Postgres/Reads/BrewPlanResourcesFixtureBatchFactory.cs)**
   - Implemented `IBrewPlanFixtureBatchFactory` alongside `IBrewPlanResourcesFixtureBatchFactory` without modifying `CreateBatch()` or either interface.
2. **[BrewPlanReadFixtureUpdater.cs](file:///d:/Projects/brewbotappfromscratch/server/tests/BrewBotApp.TestSupport/Postgres/Reads/BrewPlanReadFixtureUpdater.cs)**
   - Preserved the public constructor as `Legacy` and implemented `CreateForTransition(BrewPlanFixtureTransitionDefinition)` pairing `Legacy` with `BrewPlanFixtureBatchFactory` and `Resources` with `BrewPlanResourcesFixtureBatchFactory` plus `BrewPlanFixtureRecoveryStore(definition)`.
   - Implemented transition-aware `GetTransitionTableNames()` (full target manifest tables: 18 for `Legacy`, 22 for `Resources`) and `CreateGrantSql()` (`GRANT SELECT ON TABLE "brew"."<table>", ... TO "<pinned reader>"` over `definition.AdditionalTableNames`).
   - Wired both normal and `--recover` paths of `UpdateAsync` to use `this.definition` for `ValidateManifests`, `ValidateBaseline`, `ValidateReaderAsync` (source/target profiles), `ValidateBaselineReaderHasNoAddedGrantsAsync` (pre-lock and baseline-recovery checks on `definition.AdditionalTableNames`), `LockAllTablesAsync`, `ClassifyAsync`, `ValidateTargetAddedGrantsAsync` (locked absence before batch/grants, locked `SELECT`-only presence after grants, and baseline/candidate agreement on recovery), `ValidateAffectedRows`, `CreateGrantSql`, and returned fixture hashes.
   - Updated `NpgsqlFixtureSession.SetCanLoginAsync` to quote `settings.ReaderRoleName`.
3. **[Program.cs](file:///d:/Projects/brewbotappfromscratch/server/tests/BrewBotApp.TestSupport/Program.cs)**
   - Routed both `update-brew-plan-get-fixtures` and `update-brew-plan-resources-get-fixtures` through `Program.RunBrewPlanMaintenanceAsync(args, BrewPlanReadFixtureUpdater.CreateForTransition)` and updated CLI usage help.
   - Enforced exact case-sensitive command resolution, duplicate/unknown flag rejection, missing/blank value rejection (`return 2` before invoking the factory), repository-default registry guard (`return 1`), redacted error reporting (`return 1`), and safe completion metadata (`return 0`).
4. **[BrewPlanResourcesMaintenance.md](file:///d:/Projects/brewbotappfromscratch/server/tests/BrewBotApp.TestSupport/Fixtures/Reads/BrewPlanResourcesMaintenance.md)**
   - Documented the CLI invocation shape, exit codes, prerequisites, locked transaction/grant/recovery invariants, and live-rollout boundaries.
5. **[BrewPlanResourcesMaintenanceAdditionalTests.cs](file:///d:/Projects/brewbotappfromscratch/server/tests/BrewBotApp.Infrastructure.Tests/Postgres/BrewPlanResourcesMaintenanceAdditionalTests.cs)**
   - Added 6 disconnected tests covering `Program.Main` exit code `2` on invalid arguments, `RunBrewPlanMaintenanceAsync` exit code `1` on updater failure, public `Legacy` updater defaults, dual-interface compatibility of `BrewPlanResourcesFixtureBatchFactory`, and `UpdateAsync` null-options/non-default-registry rejection before DB access.

## Frozen test and workspace integrity

- Frozen Codex suites were **not** modified; verified exact SHA-256 hashes after formatting and build:
  - `server/tests/BrewBotApp.Infrastructure.Tests/Postgres/BrewPlanResourcesMaintenanceWiringTests.cs`: `24f0bb574ae5436f69f2a18e6edccbe41de82adddc49fc60745f3e6371f37f98`
  - `server/tests/BrewBotApp.Get.IntegrationTests/Queries/BrewPlanDetailReadTests.cs`: `f56f376d08d2ff35a03e18292f2d75083113848c720eef7c15184bad82381503`
- `AGENTS.md`, `docs/architecture/2026-10-09-infrastructure-review.md`, `external knowledge/`, manifests, schemas, migrations, Application/API code, and `.env.get-tests.local` were left untouched.

## Verification commands and results

- **Logical CPUs:** `16`
- **Build / Test concurrency:** `dotnet build` with bare `-m`; `Infrastructure.Tests` and `Get.IntegrationTests` executed **concurrently** after the build, each with `RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0` (Release / `net10.0`, `--no-build --no-restore`).
- **Context7 MCP:** Not invoked (implementation uses only existing repository contracts and standard .NET 10 / Npgsql APIs).
- **GET process environment check:** Verified zero pre-existing process or user overrides for `BREWBOT_TEST_READ_*` / `BREWBOT_TEST_GET_*` (`EnvOverrideCheck=Clean`). Set `BREWBOT_TEST_READ_ENV_FILE` and `BREWBOT_TEST_GET_ENV_FILE` exclusively on the `Get.IntegrationTests` child process to `D:\Projects\brewbotappfromscratch\.env.get-tests.local` (file unmodified; all credentials redacted/unprinted).

| Step / Command | Exit | Wall Time | Result |
| --- | ---: | ---: | --- |
| `dotnet tool restore` | 0 | 0.438 s | Restored `dotnet-ef` `10.0.12`, `csharpier` `1.3.0` |
| `dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore` | 0 | 21.574 s | Clean |
| `dotnet csharpier format .` | 0 | 1.381 s | Formatted 478 files |
| `powershell -NoProfile -NonInteractive -File scripts/check-code-style.ps1` | 0 | 20.837 s | Checked 478 files |
| `dotnet build server/BrewBotApp.slnx -c Release --no-restore -m` | 0 | 13.137 s | 0 warnings, 0 errors |
| Concurrent `BrewBotApp.Infrastructure.Tests` (filtered) | 0 | 26.397 s | 487 passed, 0 failed, 0 skipped |
| Concurrent `BrewBotApp.Get.IntegrationTests` (`GetScenario=plans.detail`) | 0 | 18.270 s | 10 passed, 0 failed, 0 skipped |
| Combined concurrent test wall time | — | 28.355 s | Both suites passed concurrently |
| `git diff --check` | 0 | <1 s | Clean |

- **PostgreSQL reader preflight (`get-plans-detail.trx`):** `[preflight] Completed 14-step SELECT-only preflight in 7850ms` on the current persistent `brew-plan-v1` read-only store (`DOTNET_WORKER_PROCESSOR_COUNT=16`).

Per-class test breakdown:

| Project / Test Class | Passed | Failed | Skipped |
| --- | ---: | ---: | ---: |
| `BrewBotApp.Infrastructure.Tests` / `BrewPlanFixtureBatchFactoryTests` | 10 | 0 | 0 |
| `BrewBotApp.Infrastructure.Tests` / `BrewPlanFixtureMaintenanceCorrectionTests` | 10 | 0 | 0 |
| `BrewBotApp.Infrastructure.Tests` / `BrewPlanFixtureMaintenanceExtraTests` | 3 | 0 | 0 |
| `BrewBotApp.Infrastructure.Tests` / `BrewPlanFixtureMaintenanceGuardTests` | 48 | 0 | 0 |
| `BrewBotApp.Infrastructure.Tests` / `BrewPlanFixtureReaderGateTests` | 9 | 0 | 0 |
| `BrewBotApp.Infrastructure.Tests` / `BrewPlanFixtureRecoveryStoreTests` | 25 | 0 | 0 |
| `BrewBotApp.Infrastructure.Tests` / `BrewPlanResourcesFixtureBatchTests` | 31 | 0 | 0 |
| `BrewBotApp.Infrastructure.Tests` / `BrewPlanResourcesFixtureCompositionTests` | 7 | 0 | 0 |
| `BrewBotApp.Infrastructure.Tests` / `BrewPlanResourcesFixtureCoreTests` | 226 | 0 | 0 |
| `BrewBotApp.Infrastructure.Tests` / `BrewPlanResourcesFixtureProfileTests` | 14 | 0 | 0 |
| `BrewBotApp.Infrastructure.Tests` / `BrewPlanResourcesFixtureProjectionTests` | 8 | 0 | 0 |
| `BrewBotApp.Infrastructure.Tests` / `BrewPlanResourcesMaintenanceAdditionalTests` | 6 | 0 | 0 |
| `BrewBotApp.Infrastructure.Tests` / `BrewPlanResourcesMaintenanceWiringTests` | 16 | 0 | 0 |
| `BrewBotApp.Infrastructure.Tests` / `BrewPlanResourcesRecoveryAdditionalTests` | 17 | 0 | 0 |
| `BrewBotApp.Infrastructure.Tests` / `BrewPlanResourcesRecoveryTests` | 15 | 0 | 0 |
| `BrewBotApp.Infrastructure.Tests` / `BrewPlanResourcesTransitionTests` | 42 | 0 | 0 |
| `BrewBotApp.Get.IntegrationTests` / `BrewPlanDetailReadTests` (`GetScenario=plans.detail`) | 10 | 0 | 0 |
| **Total** | **497** | **0** | **0** |

## Targeted integration policy and limitations

- **Selected integration tests:** Only `GetScenario=plans.detail` (10 cases, SELECT-only against the current `brew-plan-v1` persistent read store) because `BrewPlanDetailReadTests.cs` expectations were updated for dual-profile selection. No broad GET, mutating, PostgreSQL persistence, or round-trip suites were run.
- **Deferred / limitations:** The `brew-plan-resources-v1` branch of `BrewPlanDetailReadTests` and actual execution of `update-brew-plan-resources-get-fixtures` against PostgreSQL remain unexecuted and pending separate explicit database maintenance authorization. No admin DB connections, schema edits, grants, or fixture writes were performed.

## Cleanup and completion confirmation

- **Removed:** Empty test-owned synthetic parent directories in Release test output (`D:\Projects\brewbotappfromscratch\server\tests\BrewBotApp.Infrastructure.Tests\bin\Release\net10.0\.artifacts\plan-resources-recovery-tests` and `...\plan-resources-recovery-additional-tests`).
- **Retained:** `.artifacts/plan-resources-maintenance-wiring-antigravity/59c1a2bd94d14637b780155d326c7b3d/` (`build.log`, `infra.log`, `infra.trx`, `get-plans-detail.log`, `get-plans-detail.trx`) for independent Codex acceptance; Codex RED evidence directories remain untouched.
- **Cleanup failures:** None.
- **Stop confirmation:** All task builds, test commands, and source/report writes have stopped before publishing `RESULT`.
