# PREP-PLAN-RESOURCES-01F-C1 — Antigravity correction report

- **Date:** 2026-11-30 (Europe/Minsk)
- **Task ID:** `PREP-PLAN-RESOURCES-01F-C1` (Correction round 1)
- **Executor:** Antigravity / Gemini
- **Repository / Branch:** `D:\Projects\brewbotappfromscratch`, `feat/application`
- **Baseline Commit:** `0fce0d288b55ae2cb010ffc15bab2f0940de959e`
- **Correction Plan:** [2026-11-30-plan-resources-maintenance-wiring-c1.md](file:///d:/Projects/brewbotappfromscratch/docs/superpowers/plans/2026-11-30-plan-resources-maintenance-wiring-c1.md)
- **Original Plan:** [2026-11-30-plan-resources-maintenance-wiring.md](file:///d:/Projects/brewbotappfromscratch/docs/superpowers/plans/2026-11-30-plan-resources-maintenance-wiring.md)
- **Correction RED Report:** [2026-11-30-plan-resources-maintenance-wiring-c1-red-codex.md](file:///d:/Projects/brewbotappfromscratch/docs/superpowers/reports/2026-11-30-plan-resources-maintenance-wiring-c1-red-codex.md)

## Implemented changes

1. **[BrewPlanReadFixtureUpdater.cs](file:///d:/Projects/brewbotappfromscratch/server/tests/BrewBotApp.TestSupport/Postgres/Reads/BrewPlanReadFixtureUpdater.cs)**
   - Implemented `UsesResourceGrantChecks` to return `true` only for `BrewPlanFixtureTransitionDefinition.Resources` and `false` for `Legacy`.
   - Scoped the normal pre-lock fresh-reader grant check, the normal locked before/after grant checks, and the recovery locked grant check strictly to `this.UsesResourceGrantChecks` so `Legacy` normal and recovery paths preserve their accepted behavior.
   - Restored `ValidateBaselineReaderHasNoPlanGrantsAsync` for `Legacy` baseline recovery (checking `brew.brew_plan_step` and `brew.brew_session` via the fresh reader), while `Resources` baseline recovery uses `ValidateResourceReaderBaselineGrantsAsync`.
   - Updated `ValidateResourceGrantInspection` to treat table-level `SELECT` and column-level `SELECT` as distinct inputs: baseline refuses any table or column `SELECT`; candidate requires table-level `SELECT` and column-level `SELECT`; both states refuse any non-read privilege (`INSERT`, `UPDATE`, `DELETE`, `TRUNCATE`, `REFERENCES`, `TRIGGER`, `MAINTAIN`) and `SELECT WITH GRANT OPTION` (table or column).
   - Unified the fresh reader and locked transaction `Resources` ACL probes into `ValidateResourceAddedGrantsAsync` using parameterized `@role::name` (`NpgsqlDbType.Name`) and `@table` (`NpgsqlDbType.Text`) with `has_table_privilege` and `has_any_column_privilege`.
2. **[BrewPlanResourcesMaintenance.md](file:///d:/Projects/brewbotappfromscratch/server/tests/BrewBotApp.TestSupport/Fixtures/Reads/BrewPlanResourcesMaintenance.md)**
   - Updated documentation to reflect `UsesResourceGrantChecks`, preserved `Legacy` paths, and full table/column/non-read/`SELECT WITH GRANT OPTION` checks for `Resources`.

## Frozen test and workspace integrity

All four frozen test files remained untouched; verified exact SHA-256 hashes after formatting and build:

- `server/tests/BrewBotApp.Infrastructure.Tests/Postgres/BrewPlanResourcesMaintenanceWiringTests.cs`: `24f0bb574ae5436f69f2a18e6edccbe41de82adddc49fc60745f3e6371f37f98`
- `server/tests/BrewBotApp.Get.IntegrationTests/Queries/BrewPlanDetailReadTests.cs`: `f56f376d08d2ff35a03e18292f2d75083113848c720eef7c15184bad82381503`
- `server/tests/BrewBotApp.Infrastructure.Tests/Postgres/BrewPlanResourcesMaintenanceAclTests.cs`: `36790a76239be80b778191564b303c585f62c7f4fc014b126056d67a6e624f7d`
- `server/tests/BrewBotApp.Infrastructure.Tests/Postgres/BrewPlanResourcesMaintenanceAdditionalTests.cs`: `5ea34f29e122eadc70c7fb46c318d965a4cac6e081437b81bdb33689ba5c3c37`

## Verification commands and results

- **Logical CPUs:** `16`
- **Build / Test concurrency:** `dotnet build` with bare `-m`; `Infrastructure.Tests` and `Get.IntegrationTests` executed **concurrently** after the build, each with `RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0` (Release / `net10.0`, `--no-build --no-restore`).
- **PostgreSQL documentation check:** Context7 MCP is not attached in this session; verified PostgreSQL 18 `has_table_privilege`, `has_any_column_privilege`, `MAINTAIN`, `WITH GRANT OPTION`, and `name` role argument rules via `search_web` against official `postgresql.org/docs/18` documentation.
- **GET process environment check:** Verified zero pre-existing process or user overrides for `BREWBOT_TEST_READ_*` / `BREWBOT_TEST_GET_*` (`EnvOverrideCheck=Clean`). Set `BREWBOT_TEST_READ_ENV_FILE` and `BREWBOT_TEST_GET_ENV_FILE` exclusively on the `Get.IntegrationTests` child process to `D:\Projects\brewbotappfromscratch\.env.get-tests.local` (file unmodified; credentials redacted/unprinted).

| Step / Command | Exit | Wall Time | Result |
| --- | ---: | ---: | --- |
| `dotnet tool restore` | 0 | 0.372 s | Restored `dotnet-ef` `10.0.12`, `csharpier` `1.3.0` |
| `dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore` | 0 | 18.461 s | Clean |
| `dotnet csharpier format .` | 0 | 1.305 s | Formatted 479 files |
| `powershell -NoProfile -NonInteractive -File scripts/check-code-style.ps1` | 0 | 22.494 s | Checked 479 files |
| `dotnet build server/BrewBotApp.slnx -c Release --no-restore -m` | 0 | 4.201 s | 0 warnings, 0 errors |
| Concurrent `BrewBotApp.Infrastructure.Tests` (filtered) | 0 | 23.283 s | 496 passed, 0 failed, 0 skipped |
| Concurrent `BrewBotApp.Get.IntegrationTests` (`GetScenario=plans.detail`) | 0 | 14.683 s | 10 passed, 0 failed, 0 skipped |
| Combined concurrent test wall time | — | 25.143 s | Both suites passed concurrently |
| `git diff --check` | 0 | <1 s | Clean |

- **PostgreSQL reader preflight (`get-plans-detail-c1.trx`):** `[preflight] Completed 14-step SELECT-only preflight in 7136ms` on the current persistent `brew-plan-v1` read-only store (`DOTNET_WORKER_PROCESSOR_COUNT=16`).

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
| `BrewBotApp.Infrastructure.Tests` / `BrewPlanResourcesMaintenanceAclTests` | 9 | 0 | 0 |
| `BrewBotApp.Infrastructure.Tests` / `BrewPlanResourcesMaintenanceAdditionalTests` | 6 | 0 | 0 |
| `BrewBotApp.Infrastructure.Tests` / `BrewPlanResourcesMaintenanceWiringTests` | 16 | 0 | 0 |
| `BrewBotApp.Infrastructure.Tests` / `BrewPlanResourcesRecoveryAdditionalTests` | 17 | 0 | 0 |
| `BrewBotApp.Infrastructure.Tests` / `BrewPlanResourcesRecoveryTests` | 15 | 0 | 0 |
| `BrewBotApp.Infrastructure.Tests` / `BrewPlanResourcesTransitionTests` | 42 | 0 | 0 |
| `BrewBotApp.Get.IntegrationTests` / `BrewPlanDetailReadTests` (`GetScenario=plans.detail`) | 10 | 0 | 0 |
| **Total** | **506** | **0** | **0** |

## Targeted integration policy and limitations

- **Selected integration tests:** Only `GetScenario=plans.detail` (10 cases, SELECT-only against the current `brew-plan-v1` persistent read store). No broad GET, mutating, PostgreSQL persistence, or round-trip suites were run.
- **Deferred / limitations:** Live `brew-plan-resources-v1` maintenance execution and the `brew-plan-resources-v1` branch of `BrewPlanDetailReadTests` remain unexecuted against PostgreSQL and require separate explicit maintenance authorization. Live PostgreSQL query execution of `ValidateResourceAddedGrantsAsync` is covered at runtime only after authorized maintenance runs; disconnected validation logic is covered by `BrewPlanResourcesMaintenanceAclTests`.

## Cleanup and completion confirmation

- **Removed:** Empty test-owned synthetic parent directories in Release test output (`D:\Projects\brewbotappfromscratch\server\tests\BrewBotApp.Infrastructure.Tests\bin\Release\net10.0\.artifacts\plan-resources-recovery-tests` and `...\plan-resources-recovery-additional-tests`).
- **Retained:** `.artifacts/plan-resources-maintenance-wiring-c1-antigravity/c9843ce7c07e431899f1d20a6953a1e8/` (`build.log`, `infra.log`, `infra-c1.trx`, `get-plans-detail.log`, `get-plans-detail-c1.trx`) for independent Codex acceptance; prior initial and RED `.artifacts/` directories remain untouched.
- **Cleanup failures:** None.
- **Stop confirmation:** All task builds, test commands, and source/report writes have stopped before publishing `RESULT`.
