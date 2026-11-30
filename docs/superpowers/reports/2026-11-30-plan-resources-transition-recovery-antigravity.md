# PREP-PLAN-RESOURCES-01E — Antigravity implementation report

- **Date:** 2026-11-30 (Europe/Minsk)
- **Task ID:** `PREP-PLAN-RESOURCES-01E` (Task 2: closed transition guards and synthetic-file recovery)
- **Executor:** Antigravity / Gemini
- **Repository / Branch:** `D:\Projects\brewbotappfromscratch`, `feat/application`
- **Baseline Commit:** `7deea3cc4353167070cff0cd0da9dc2eb73e2589`
- **Plan:** [2026-10-15-plan-resources-transition-recovery.md](file:///d:/Projects/brewbotappfromscratch/docs/superpowers/plans/2026-10-15-plan-resources-transition-recovery.md)
- **Design Spec:** [2026-10-15-brew-plan-resources-design.md](file:///d:/Projects/brewbotappfromscratch/docs/superpowers/specs/2026-10-15-brew-plan-resources-design.md)
- **RED Report:** [2026-11-30-plan-resources-transition-recovery-red-codex.md](file:///d:/Projects/brewbotappfromscratch/docs/superpowers/reports/2026-11-30-plan-resources-transition-recovery-red-codex.md)

## Implemented changes

1. **[BrewPlanFixtureTransitionDefinition.cs](file:///d:/Projects/brewbotappfromscratch/server/tests/BrewBotApp.TestSupport/Postgres/Reads/BrewPlanFixtureTransitionDefinition.cs)**
   - Replaced the placeholder scaffold with an immutable closed data-only definition (`private` constructor) exposing `Legacy` (`baseline-v1` -> `brew-plan-v1`, 48 commands, `["brew_plan_step", "brew_session"]`) and `Resources` (`brew-plan-v1` -> `brew-plan-resources-v1`, `885f2d73bd307dba92074c7b368c3e7788a4fd99a84d895aed350673b23a2189` -> `a3911c7e96d325e781cc95c1e277951673c25c45ebd4b1cc238497bc0d7f5367`, 28 commands, `["brew_plan_equipment", "brew_plan_water", "brew_plan_water_addition", "water_profile"]`).
2. **[BrewPlanFixtureUpdateGuard.cs](file:///d:/Projects/brewbotappfromscratch/server/tests/BrewBotApp.TestSupport/Postgres/Reads/BrewPlanFixtureUpdateGuard.cs)**
   - Preserved all public constants and public method signatures as `Legacy` delegations.
   - Implemented internal `BrewPlanFixtureTransitionDefinition` overloads:
     - `ValidateBaseline(..., definition)` enforces exact generation, database/role names, non-zero OIDs, server identity, 48-hex nonce, `Ready` stage without `CleanedUpAtUtc`, schema SHA-256, `definition.BaselineProfileId`, `definition.BaselineHash`, `liveSchemaSha256`, and reader `LOGIN` ownership markers.
     - `ValidateManifests(baseline, candidate, definition)` verifies both sides against accepted snapshots and freshly generated profile manifests (schema, migrations, migration/fixture source hashes, exact table counts, and fixture hashes).
     - `ClassifyData(tables, definition)` classifies exact 22-table `Resources` states (`brew-plan-v1` 18 tables + 4 empty resource tables vs accepted `brew-plan-resources-v1` 22 tables including 21 `brew_plan_ingredient` rows) and exact 18-table `Legacy` states, failing closed on missing/extra/duplicate/mixed/partial states.
     - `ValidateAffectedRows(rows, definition)` enforces `definition.CommandCount` results all equal to `1` (`28` for `Resources`, `48` for `Legacy`).
3. **[BrewPlanFixtureRecoveryStore.cs](file:///d:/Projects/brewbotappfromscratch/server/tests/BrewBotApp.TestSupport/Postgres/Reads/BrewPlanFixtureRecoveryStore.cs)**
   - Kept the parameterless `Legacy` constructor and wired `internal BrewPlanFixtureRecoveryStore(BrewPlanFixtureTransitionDefinition)` to store `this.definition`.
   - Bound `PrepareAsync`, `ValidateRecord`, and `ValidateTransition` to `this.definition.BaselineProfileId`, `this.definition.CandidateProfileId`, `this.definition.BaselineHash`, and `this.definition.CandidateHash` while retaining the `<generation>.brew-plan-recovery.marker` family and six immutable hashed pre/postimages.
   - Preserved byte-compatible append behavior for `Legacy` settings; implemented surgical profile value replacement (`ReplaceSettingsProfileValue`) for `Resources`, validating an explicit unique `BREWBOT_TEST_READ_FIXTURE_PROFILE` key matching `brew-plan-v1` (case-insensitive key, whitespace, double/single/unquoted values) and replacing only the profile value span while preserving UTF-8 BOM, line endings, quotes, spacing, comments, credentials, and all other bytes.
   - Added exact `this.BuildSettingsAfter(images[imageNames[2]])` byte equality check in `ValidateTransition`.
4. **[BrewPlanResourcesRecovery.md](file:///d:/Projects/brewbotappfromscratch/server/tests/BrewBotApp.TestSupport/Fixtures/Reads/BrewPlanResourcesRecovery.md)**
   - Documented the closed transition definitions, guard rules, recovery marker/settings replacement semantics, and current boundaries.
5. **[BrewPlanResourcesRecoveryAdditionalTests.cs](file:///d:/Projects/brewbotappfromscratch/server/tests/BrewBotApp.Infrastructure.Tests/Postgres/BrewPlanResourcesRecoveryAdditionalTests.cs)**
   - Added 13 pure synthetic-file and guard edge-case tests covering ownership/live-schema mismatches on `Resources`, baseline/target schema/migration drift, mixed 22-table ingredient counts, wrong baseline hash and quoted inner whitespace rejection, files without trailing newlines, and rehashed `settings.after.env` comment tampering.

## Frozen test and workspace integrity

- Frozen Codex suites were **not** modified; verified exact SHA-256 hashes after all edits and formatting:
  - `server/tests/BrewBotApp.Infrastructure.Tests/Postgres/BrewPlanResourcesTransitionTests.cs`: `4a555205dfc6d8be9c79605a2d74df722ecb6c221a129a5f3441fd2d409509da`
  - `server/tests/BrewBotApp.Infrastructure.Tests/Postgres/BrewPlanResourcesRecoveryTests.cs`: `857574d20dfaa764de1bd06c82ec7558d27e8ca4bf5d2be591830f04dd2ce218`
- `AGENTS.md`, `docs/architecture/2026-10-09-infrastructure-review.md`, `external knowledge/`, updater, CLI, database schema, profiles/manifests, Application, API, and live test settings/registry were untouched.

## Verification commands and results

- **Logical CPUs:** `16`
- **Build / Test concurrency:** `dotnet build` with bare `-m`; `dotnet test` with `RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0` (Release / `net10.0`, `--no-build --no-restore`).
- **Context7 MCP:** Not invoked (implementation uses only existing repository contracts and standard .NET 10 BCL APIs).

| Step / Command | Exit | Wall Time | Result |
| --- | ---: | ---: | --- |
| `dotnet tool restore` | 0 | 0.383 s | Restored `dotnet-ef` `10.0.12`, `csharpier` `1.3.0` |
| `dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore` | 0 | 17.446 s | Clean |
| `dotnet csharpier format .` | 0 | 1.199 s | Formatted 476 files |
| `powershell -NoProfile -NonInteractive -File scripts/check-code-style.ps1` | 0 | 21.943 s | Checked 476 files |
| `dotnet build server/BrewBotApp.slnx -c Release --no-restore -m` | 0 | 7.170 s | 0 warnings, 0 errors |
| Focused `dotnet test` (command below) | 0 | 22.832 s | 155 passed, 0 failed, 0 skipped |
| `git diff --check` | 0 | <1 s | Clean |

Focused test command:

```powershell
dotnet test server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj `
  -c Release -f net10.0 --no-build --no-restore `
  --filter 'FullyQualifiedName~BrewPlanResourcesTransitionTests|FullyQualifiedName~BrewPlanResourcesRecoveryTests|FullyQualifiedName~BrewPlanResourcesRecoveryAdditionalTests|FullyQualifiedName~BrewPlanFixtureMaintenanceGuardTests|FullyQualifiedName~BrewPlanFixtureRecoveryStoreTests|FullyQualifiedName~BrewPlanFixtureMaintenanceExtraTests|FullyQualifiedName~BrewPlanFixtureReaderGateTests' `
  --logger 'trx;LogFileName=transition-recovery.trx' `
  --results-directory .artifacts/plan-resources-transition-recovery-antigravity/e430ebe147fe423eb243e6b7378f0b95 `
  -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0
```

Per-class test counts (`transition-recovery.trx`):

| Test Class | Passed | Failed | Skipped |
| --- | ---: | ---: | ---: |
| `BrewPlanFixtureMaintenanceExtraTests` | 3 | 0 | 0 |
| `BrewPlanFixtureMaintenanceGuardTests` | 48 | 0 | 0 |
| `BrewPlanFixtureReaderGateTests` | 9 | 0 | 0 |
| `BrewPlanFixtureRecoveryStoreTests` | 25 | 0 | 0 |
| `BrewPlanResourcesRecoveryAdditionalTests` | 13 | 0 | 0 |
| `BrewPlanResourcesRecoveryTests` | 15 | 0 | 0 |
| `BrewPlanResourcesTransitionTests` | 42 | 0 | 0 |
| **Total** | **155** | **0** | **0** |

## Targeted integration policy and limitations

- **Selected integration tests:** None (0 selected per targeted integration policy; this task changes pure guards and synthetic-file recovery only with no database read path wired).
- **Deferred / limitations:** Updater and CLI wiring (`BrewPlanReadFixtureUpdater` / CLI) and live PostgreSQL `brew-plan-resources-v1` verification remain out of scope and deferred to separate approved tasks. No PostgreSQL connections, SQL statements, provisioning, or grant changes were executed.

## Cleanup and completion confirmation

- **Removed:** Empty test-owned synthetic parent directories in the Release test output (`D:\Projects\brewbotappfromscratch\server\tests\BrewBotApp.Infrastructure.Tests\bin\Release\net10.0\.artifacts\plan-resources-recovery-tests` and `...\plan-resources-recovery-additional-tests`).
- **Retained:** `.artifacts/plan-resources-transition-recovery-antigravity/e430ebe147fe423eb243e6b7378f0b95/` (`build.log`, `test.log`, `transition-recovery.trx`) for independent Codex acceptance; Codex's `.artifacts/plan-resources-transition-recovery-red/` and legacy `brew-plan-maintenance-tests` directory were left untouched.
- **Cleanup failures:** None.
- **Stop confirmation:** All task builds, test commands, and source/report writes have stopped before publishing `RESULT`.
