# Slice 4 Report: Water Profiles & Water Treatment Calculations (`WAT-01`–`WAT-09`)

**Date:** 2026-12-08
**Branch:** `feat/application`
**Executor:** Antigravity (Gemini 4 Neon High)
**Scope:** Application + Infrastructure + Agent-Tools Docs + Tests for `WAT-01`–`WAT-09`

## 1. Assignment & Scope Delivered

- **Water Profiles (`WAT-01`–`WAT-05`):**
  - `IWaterProfileQueries` / `WaterProfileQueries`: `ListProfilesAsync` (`WAT-01`), `GetProfileDetailsAsync` (`WAT-02`).
  - `IWaterProfileCommands` / `WaterProfileCommands`: `CreateProfileAsync` (`WAT-03`), `UpdateProfileAsync` (`WAT-04`), `ArchiveProfileAsync` (`WAT-05`).
  - Pure validation, chemistry completeness (`WaterProfileChemistryEvaluator`), request hashing (`WaterProfileRequestHashWriter`, `WaterProfileCreateRequestHash`, `WaterProfileUpdateRequestHash`, `WaterProfileArchiveRequestHash`).
- **Water Calculations (`WAT-06`–`WAT-09`):**
  - `IWaterCalculationQueries` / `WaterCalculationQueries`:
    - `CalculateWaterVolumesAsync` (`WAT-06`) — reverse mash/sparge water calculation from manual inputs or owned `BrewPlan` + `Equipment` (does not require known water chemistry).
    - `CompareWaterWithStyleAsync` (`WAT-07`) — compares source or salt/acid-treated water against `BeerStyle` or explicit `TargetWaterProfileRanges`.
    - `CalculateSaltAdditionsAsync` (`WAT-08`) — solves salt doses with optional inventory stock caps, active reservation subtraction (`InventoryItemId` and `CanonicalIngredientId`), ambiguity protection (`AmbiguousSaltForm` on unconfirmed CaCl2), and expiry/unit checks (`WaterSaltInventoryClassifier`).
    - `PredictMashPhAsync` (`WAT-09`) — predicts room-temperature (~20 °C) mash pH from direct inputs or owned `BrewPlan` `Mash` water group + malts.
- **Infrastructure & DI:**
  - `WaterProfileReadRepository`, `WaterProfileWriteRepository`, `WaterCalculationReadRepository`, `WaterWriteLocks`, `WaterProfileAuditSnapshots`.
  - Registered in `DependencyInjection.cs` (`AddBrewBotApplication`, `AddBrewBotPersistence`), `PersistentGetFixture.cs`, and all 7 `BrewBotApp.Postgres.IntegrationTests/Commands/*DatabaseTests.cs` files.
- **Documentation & Tool Catalog:**
  - `docs/superpowers/specs/2026-12-08-water-profiles-and-calculations-design.md`
  - `docs/superpowers/plans/2026-12-08-water-profiles-and-calculations.md`
  - `docs/agent-tools/water/profiles.md`
  - `docs/agent-tools/water/calculations.md`
  - Updated `docs/agent-tools/README.md` (9 new scenario entries).

## 2. TDD RED -> GREEN Evidence

- **RED phase:**
  - Command: `dotnet test server/tests/BrewBotApp.Application.Tests --filter "FullyQualifiedName~WaterProfileQueriesTests|FullyQualifiedName~WaterProfileCommandsTests|FullyQualifiedName~WaterCalculationQueriesTests"`
  - Result: `Failed: 18, Passed: 4, Skipped: 0, Total: 22` (all 18 service behavior tests failed with `System.NotImplementedException`; 4 pure constructor/evaluator checks passed).
- **GREEN phase (Application):**
  - After implementing `WaterProfileQueries`, `WaterProfileCommands`, `WaterCalculationQueries`, re-ran the same filtered suite -> `Passed: 22, Failed: 0, Skipped: 0, Total: 22` (Duration: `173 ms`).

## 3. Dual Independent Neon Review & Fixes Applied

Both independent Neon `research` subagents (`Slice 4 Code Reviewer` and `Slice 4 Spec Auditor`) audited the Slice 4 implementation, tests, tool cards, schema compliance, and report. All real findings were resolved before final verification:

1. **[CRITICAL] Boil step resolution against `ck_brew_plan_step_value_kind` (`WaterCalculationReadRepository`):**
   - `brew_plan_step.kind` is constrained to `('Action', 'Timed', 'Wait', 'Measurement', 'Heating', 'Fermentation')` (never `"Boil"`). Replaced `s.Kind == "Boil"` with `BuildPlanBoilStepsQueryable` + `ResolveBoilDuration` (excluding `Fermentation` and child steps `ParentStepId != null`, matching boil step names/descriptions or top-level `Timed` steps linked to `Boil` ingredients, summing in `long` seconds). Updated `design.md` and `docs/agent-tools/water/calculations.md`, plus added SQL translation, unit, and persistent GET tests without manual `BoilDuration`.
2. **[MODERATE] Tool card `water_calculate_salt_additions` missing arguments (`docs/agent-tools/water/calculations.md`):**
   - Added `includeArchivedProfile` and `includeInactiveStyle` to the arguments table matching `WaterSaltCalculationQuery`.
3. **[MODERATE] `WAT-09` empty `Grains` / zero gram-measured plan malts (`WaterCalculationQueries.PredictMashPhAsync`):**
   - Changed check to `resolvedGrains is null || resolvedGrains.Count == 0` so empty `Grains` (`[]`) or plans with zero gram malts return `CalculationStatus.Unavailable` with `MissingInputs` (mentioning excluded non-gram malts) rather than `InvalidInput` (`EmptyCollection`). Also surfaced per-grain `MissingGrainDistilledWaterPh` / `MissingGrainBufferingCapacity` when `MashVolumeMl` is missing, and validated `WaterVolumeMl` / `SourceProfile` / `DefaultBufferingCapacityMeqPerKgPerPh` / `ExplicitMaxSaltMassesG` bounds before returning early `Unavailable` in `WAT-08` and `WAT-09`.
4. **[MINOR] `WAT-06` `EquipmentId` consistency, fermenter fallback, and dead constant:**
   - Unified `WaterVolumeCalculationResult.EquipmentId` on early `Unavailable` returns (`equipmentContext?.EquipmentId ?? kettleSnapshot?.EquipmentId`), kept `fermenterSnapshot` fallback when explicit `EquipmentId` is a Kettle without `FermentationMaxMl`, and removed unused `MaxNumeric18Scale6` in `WaterProfileValidation.cs`.
5. **[TEST COVERAGE] Expanded tests across `Application.Tests`, `Infrastructure.Tests`, and `Get.IntegrationTests`:**
   - Added edge-case unit tests (`WaterProfileCommandsTests`, `WaterCalculationQueriesTests`), SQL translation + boil step resolution tests (`WaterCalculationReadRepositoryTests`), write error-branch tests (`WaterProfileWriteReplayTests`), and non-overridden plan boil-duration / plan-malt reads in `WaterCalculationReadTests`.

## 4. Final Verification Commands & Results

- **Environment:** `LOGICAL_PROCESSORS=16`, concurrency: `-m`, `RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`.
- **Style & Formatting:**
  - `dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore` -> exit 0.
  - `dotnet csharpier format server` -> exit 0.
  - `dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --verify-no-changes --no-restore` -> exit 0.
  - `dotnet csharpier check server` -> `Checked 1064 files in 3520ms` -> exit 0.
  - `git diff --check` -> exit 0.
- **Single Release Build:**
  - `dotnet build server/BrewBotApp.slnx -c Release -m` -> `Build succeeded. 0 Warning(s), 0 Error(s)` in `8.33 s` (includes compilation of `BrewBotApp.Postgres.IntegrationTests`).
- **Parallel Test Execution (`Start-Job`, `--no-build --no-restore -c Release -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`):**
  - Total parallel wall time: `111551 ms` (~111.6 s).
  - `BrewBotApp.Application.Tests`: `Passed: 805, Failed: 0, Skipped: 0, Total: 805` (VSTest duration `372 ms`, job elapsed `2941 ms`).
  - `BrewBotApp.Infrastructure.Tests`: `Passed: 2233, Failed: 0, Skipped: 0, Total: 2233` (VSTest duration `1 m 45 s`, job elapsed `109347 ms`).
  - `BrewBotApp.Get.IntegrationTests` (filtered `GetScenario=water_profile.list|GetScenario=water_profile.detail|GetScenario=water_calculation.volumes|GetScenario=water_calculation.style_compare|GetScenario=water_calculation.salts|GetScenario=water_calculation.mash_ph`): `Passed: 6, Failed: 0, Skipped: 0, Total: 6` (VSTest duration `1 s`, job elapsed `11538 ms`), executed against persistent read-only `inventory-history-v1` with zero mutations and empty `ChangeTracker`.

## 5. Limitations, Deferred Checks & Cleanup

- **Deferred mutating PostgreSQL tests:** Per [the targeted integration policy](../../decisions/2026-10-11-targeted-integration-tests.md), `BrewBotApp.Postgres.IntegrationTests` was compiled in Release (`0 Error(s)`) with DI registrations updated across all 7 `*DatabaseTests.cs` files, and was NOT executed. Live PostgreSQL write round-trips (`CreateProfileAsync`, `UpdateProfileAsync`, `ArchiveProfileAsync`, advisory lock serialization, `uq_domain_operation_idempotency`, `fk_water_profile_source_document_version_id`) remain deferred.
- **Unrelated local files:** Untouched and excluded from staging (`AGENTS.md`, `GEMINI.md`, `docs/agent-collaboration.md`, `docs/planning/2026-10-07-roadmap.md`, `Calculators/`, `Label.jpg`, `transcriber/`, `external knowledge/`, `docs/architecture/2026-10-09-infrastructure-review.md`, `docs/planning/plan for updating roadmap.md`).
- **Cleanup:** No temporary files created outside standard `bin/`/`obj/` outputs.
- **Confirmation:** All task writes and commands stopped prior to commit.
