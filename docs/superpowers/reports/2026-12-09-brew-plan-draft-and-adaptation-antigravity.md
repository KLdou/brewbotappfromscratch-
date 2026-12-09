# Slice 6A Report: BrewPlan Adaptation Preview, Draft Commands, Equipment/Water Selection, and Substitutions (PLN-01, PLN-02, PLN-06..PLN-10)

**Date:** 2026-12-09
**Branch:** `feat/application`
**Executor:** Antigravity (solo mode)
**Logical CPUs:** `16`

## 1. Assignment & Scope

Implemented Application and Infrastructure vertical slice **6A** covering:
- `PLN-01`: Read-only adaptation preview (`IBrewPlanAdaptationQueries.PreviewAdaptationAsync`)
- `PLN-09`: Read-only ingredient substitution calculation (`IBrewPlanAdaptationQueries.CalculateIngredientSubstitutionAsync`)
- `PLN-02`: Draft plan creation (`IBrewPlanDraftCommands.CreateDraftPlanAsync`)
- `PLN-06`: Draft plan update (root-only `CreatedNewRevision=false` and revision-creating `CreatedNewRevision=true`) (`IBrewPlanDraftCommands.UpdateDraftPlanAsync`)
- `PLN-07`: Draft equipment selection with snapshots and non-blocking warnings (`IBrewPlanDraftCommands.SetDraftEquipmentAsync`)
- `PLN-08`: Draft water profile & addition configuration (`IBrewPlanDraftCommands.SetDraftWaterAsync`)
- `PLN-10`: Draft substitution application (`IBrewPlanDraftCommands.ApplyDraftSubstitutionAsync`)

Out of scope (Slice 6B / `PLN-05`, `PLN-12`, `PLN-15`, `PLN-17`): Draft mutations never create `inventory_reservation`/`reservation_event` rows, never set `FrozenRevisionId`/`FrozenAt`, and never mutate source `Recipe`/`RecipeVersion`.

## 2. TDD Cycle (RED -> GREEN)

1. **Application RED:** After authoring contracts, validators, canonical hash builders, and behavioral unit tests (`BrewPlanAdaptationQueriesTests.cs`, `BrewPlanDraftCommandsTests.cs`), ran:
   - `dotnet test server/tests/BrewBotApp.Application.Tests/BrewBotApp.Application.Tests.csproj -c Release --filter "FullyQualifiedName~BrewPlanAdaptationQueriesTests|FullyQualifiedName~BrewPlanDraftCommandsTests"`
   - Result: `Failed: 11, Passed: 2, Skipped: 0, Total: 13, Duration: 203 ms` (all 11 behavioral tests threw `System.NotImplementedException`; 2 constructor null-guard tests passed).
2. **Application GREEN:** Implemented `BrewPlanAdaptationQueries`, `BrewPlanDraftCommands`, and `BrewPlanEquipmentWarningsEvaluator`, then re-ran the same filtered test suite:
   - Result: `Passed: 13, Failed: 0, Skipped: 0, Total: 13, Duration: 145 ms`.
3. **Infrastructure & GET Integration:** Implemented `BrewPlanAdaptationReadRepository`, `BrewPlanWriteRepository`, `BrewPlanAuditSnapshots`, `BrewPlanWriteLocks`, DI registrations, `BrewPlanDraftRegistrationTests`, `BrewPlanAdaptationReadRepositoryTests` (boundary guards, aggregation, EF Npgsql `.ToQueryString()` translation for all 16 `Build*Queryable` methods), `BrewPlanWriteReplayTests` (5-phase save sequence, all-5-command idempotency/hash/corrupt-audit replay, status/archived/frozen/version conflict guards, water replacement, substitution step/water re-linking, tracked `BrewBotDbContext` `+1` concurrency version progression), and `BrewPlanAdaptationReadTests` (`plans.adaptation`, `plans.substitution`).

## 3. Changed & Added Files

### Documentation & Specifications
- `docs/superpowers/specs/2026-12-09-brew-plan-draft-and-adaptation-design.md`
- `docs/superpowers/plans/2026-12-09-brew-plan-draft-and-adaptation.md`
- `docs/agent-tools/plans/adaptation-and-draft.md`
- `docs/agent-tools/README.md` (added 7 tool rows under `Планы варки`)
- `docs/superpowers/reports/2026-12-09-brew-plan-draft-and-adaptation-antigravity.md` (this report)

### Application (`server/src/BrewBotApp.Application/BrewPlans/`)
- `BrewPlanEquipmentWarningsEvaluator.cs`, `BrewPlanRequestHashWriter.cs`, `BrewPlanValidation.cs`
- `IBrewPlanAdaptationReadRepository.cs`, `IBrewPlanWriteRepository.cs`
- `Commands/`: `IBrewPlanDraftCommands.cs`, `BrewPlanDraftCommands.cs`, `BrewPlanCreateDraftRequestHash.cs`, `BrewPlanUpdateDraftRequestHash.cs`, `BrewPlanSetEquipmentRequestHash.cs`, `BrewPlanSetWaterRequestHash.cs`, `BrewPlanApplySubstitutionRequestHash.cs`
- `Queries/`: `IBrewPlanAdaptationQueries.cs`, `BrewPlanAdaptationQueries.cs`
- `Models/Commands/`: `BrewPlanEquipmentSelectionInput.cs`, `BrewPlanFieldPatch.cs`, `BrewPlanIngredientInput.cs`, `BrewPlanStepInput.cs`, `BrewPlanTargetsInput.cs`, `BrewPlanWaterAdditionInput.cs`, `BrewPlanWaterGroupInput.cs`, `CreateBrewPlanDraftCommand.cs`, `UpdateBrewPlanDraftCommand.cs`, `SetBrewPlanEquipmentCommand.cs`, `SetBrewPlanWaterCommand.cs`, `ApplyBrewPlanSubstitutionCommand.cs`, `Prepared*.cs`
- `Models/Queries/`: `BrewPlanAdaptationPreviewQuery.cs`, `BrewPlanSubstitutionQuery.cs`, `BrewPlanWaterSelectionPreviewInput.cs`
- `Models/Results/`: `BrewPlanAdaptationPreview.cs`, `BrewPlanAdaptationReadModels.cs`, `BrewPlanAdaptedIngredientPreview.cs`, `BrewPlanAdaptedStepPreview.cs`, `BrewPlanEquipmentWarning.cs`, `BrewPlanIngredientAvailabilityPreview.cs`, `BrewPlanStyleComparison.cs`, `BrewPlanSubstitutionCalculation.cs`, `BrewPlanSubstitutionDifference.cs`, `CreateBrewPlanDraftResult.cs`, `UpdateBrewPlanDraftResult.cs`, `SetBrewPlanEquipmentResult.cs`, `SetBrewPlanWaterResult.cs`, `ApplyBrewPlanSubstitutionResult.cs`

### Infrastructure (`server/src/BrewBotApp.Infrastructure/`)
- `DependencyInjection.cs` (registered `IBrewPlanAdaptationQueries`, `IBrewPlanDraftCommands`, `IBrewPlanAdaptationReadRepository`, `IBrewPlanWriteRepository`)
- `Repositories/`: `BrewPlanAdaptationReadRepository.cs`, `BrewPlanAuditSnapshots.cs`, `BrewPlanWriteLocks.cs`, `BrewPlanWriteRepository.cs`

### Tests (`server/tests/`)
- `BrewBotApp.Application.Tests/BrewPlans/`: `BrewPlanAdaptationQueriesTests.cs`, `BrewPlanDraftCommandsTests.cs`
- `BrewBotApp.Infrastructure.Tests/BrewPlans/`: `BrewPlanDraftRegistrationTests.cs`
- `BrewBotApp.Infrastructure.Tests/Repositories/`: `BrewPlanAdaptationReadRepositoryTests.cs`, `BrewPlanWriteReplayTests.cs`
- `BrewBotApp.Get.IntegrationTests/PersistentGetFixture.cs`, `Queries/BrewPlanAdaptationReadTests.cs`
- `BrewBotApp.Postgres.IntegrationTests/Commands/`: updated scoped DI fixture registrations across all 7 existing database test suites (`AccountDatabaseTests.cs`, `EquipmentAndDeviceDatabaseTests.cs`, `InventoryBalanceDatabaseTests.cs`, `InventoryPackageMappingDatabaseTests.cs`, `InventoryPackageUpdateDatabaseTests.cs`, `InventoryReceiptDatabaseTests.cs`, `InventoryWasteDatabaseTests.cs`)

## 4. Verification Results

### Code Style & Formatting
- `dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --verify-no-changes --no-restore` -> exited 0
- `dotnet csharpier check server` -> Checked 1180 files in 3912 ms, exited 0
- `git diff --check` -> exited 0

### Single Release Build
- `dotnet build server/BrewBotApp.slnx -c Release -m` -> Build succeeded (`0 Warning(s)`, `0 Error(s)`, `Time Elapsed 00:00:09.86`, all 10 projects built including `BrewBotApp.Postgres.IntegrationTests`).

### Concurrent Test Runs (`LogicalCPUs=16`, `-- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`)
Total concurrent wall-clock time: **115,737 ms** (`115.74 s`)
- `BrewBotApp.Application.Tests` (`--no-build --no-restore -c Release`): **Passed: 834, Failed: 0, Skipped: 0, Total: 834** (`Duration: 457 ms`)
- `BrewBotApp.Infrastructure.Tests` (`--no-build --no-restore -c Release`): **Passed: 2258, Failed: 0, Skipped: 0, Total: 2258** (`Duration: 1 m 49 s`)
- `BrewBotApp.Get.IntegrationTests` (filtered `--filter "GetScenario=plans.adaptation|GetScenario=plans.substitution|GetScenario=plans.list|GetScenario=plans.detail|GetScenario=plans.resources"`, `--no-build --no-restore -c Release`): **Passed: 27, Failed: 0, Skipped: 0, Total: 27** (`Duration: 6 s`), verified zero DB mutations and empty EF `ChangeTracker`.

## 5. Targeted Integration Policy & Limitations

- Followed `docs/decisions/2026-10-11-targeted-integration-tests.md`:
  - Ran only affected persistent GET scenarios (`plans.adaptation`, `plans.substitution`, `plans.list`, `plans.detail`, `plans.resources`) against existing read-only fixture DB `inventory-history-v1` (no migrations/seeding).
  - Mutating/round-trip PostgreSQL tests (`BrewPlanWriteRepository` commands) were **compiled** in `BrewBotApp.Postgres.IntegrationTests` and verified via mocked/interceptor `BrewPlanWriteReplayTests` (`Tracked_BrewBotDbContext...`), with live PostgreSQL mutating execution **deferred** per the targeted integration policy (no schema change, no explicit user request for mutating suites).
  - Live PostgreSQL GET paths that query `brew.brew_equipment_use` (owned active equipment occupancy during positive `PreviewAdaptationAsync` equipment selection) and `brew.ingredient_reference` (malt extract reference fallback in `CalculateIngredientSubstitutionAsync` with `UseReferenceExtractFallback=true`) failed with `42501: permission denied` against `inventory-history-v1` because the current read-only fixture reader role lacks `SELECT` grants on those two tables (consistent with Slice 5's `equipment_list_occupancy` deferral). Those queries are covered by fake-UoW tests and EF Core Npgsql `.ToQueryString()` SQL translation verification in `BrewPlanAdaptationReadRepositoryTests`.

## 6. Dual Parallel Neon Review & Fixes Applied

Two independent `research` subagents (`Model: "inherit"`) reviewed all Slice 6A code, tests, schema alignment, and documentation prior to commit:
- **Code Reviewer (`36eab6a9`):** `0 CRITICAL`, `4 MAJOR`, `5 MINOR`
- **Plan & Spec Auditor (`85c9e428`):** `0 CRITICAL`, `3 MAJOR`, `6 MINOR`

### Fixes Implemented from Reviews
1. **`PreviewAdaptationAsync` liquid (`ml`) density double-counting (`MAJOR`):** Added `ToOriginalUnitAmount` in `BrewPlanAdaptationQueries.cs` so `ScaledMassG` returned in grams by `ScaleRecipe` is divided back by `DensityGPerMl` before storing `"ml"` `AdaptedAmount` and before `ComputeSummaryTargets` converts `ml -> g` for OG/IBU/color.
2. **`CalculateIngredientSubstitutionAsync` unmapped/explicit canonical inheritance (`MAJOR`):** Prevented falling back to `orig.Identity.CanonicalIngredientId` when `ReplacementPackageId` is unmapped or `ReplacementName` is explicitly provided, avoiding misattributed `ReplacementCanonicalIngredientId` and false original-malt `IngredientReference` fallbacks.
3. **`UpdateDraftPlanAsync` deactivated carried-forward `BeerStyle` (`MAJOR`):** Added `bool includeInactive = false` to `BrewPlanWriteRepository.ValidateAndLoadStyleAsync` so unchanged carried-forward inactive styles (`!command.BeerStyleId.IsSpecified`) remain valid across draft updates while explicit inactive `BeerStyleId` assignments still return `NotFound`.
4. **Calculator `MissingInputs` & `Errors` propagation (`MAJOR`):** Propagated `hopSub.MissingInputs`/`Errors` and `maltSub.MissingInputs`/`Errors` into `BrewPlanSubstitutionCalculation.MissingInputs` and `Diagnostics`, and restricted `LinkedBoilTimeSeconds` usage to `"Boil"`/`"Whirlpool"` stages (`MINOR`).
5. **Input normalization & boundary fixes (`MINOR`):** Preserved normalized/trimmed `SelectedEquipment` roles in `ValidatePreviewQuery`; guarded `source.TargetVolumeMl <= 0m` against `DivideByZeroException`; fixed `CreateDraftPlanAsync` `nextInlinePosition` to `Max(Position) + 1`.
6. **Agent-tools catalog sync & expanded test coverage (`MAJOR`):** Rewrote `docs/agent-tools/plans/adaptation-and-draft.md` with exact DTO fields (`Ingredients`, `Availability`, `CalculatedTargets`, `PlanDetails`, `RecommendedAmount`, `BrewPlanSubstitutionPackageAvailability`), argument validation bounds, and error lists across all 7 tools; added partial GET deferral notes in `docs/agent-tools/README.md`; expanded `BrewPlanAdaptationQueriesTests`, `BrewPlanDraftCommandsTests`, `BrewPlanAdaptationReadRepositoryTests`, and `BrewPlanWriteReplayTests` (`UpdateDraftPlanAsync` `CreatedNewRevision = true` flow, `ml` liquid scaling, unmapped canonical substitution, `RequestHash` determinism/sensitivity, and source-version/water/package read repository guards).

## 7. Cleanup & Stop Confirmation

- All temporary files avoided; working tree contains only Slice 6A changes (plus pre-existing unrelated files left untouched and excluded from staging).
- All build and test commands stopped cleanly before review handoff.
