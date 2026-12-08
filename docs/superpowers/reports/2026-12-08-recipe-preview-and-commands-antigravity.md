# Slice 5 Implementation Report — Recipe Preview, Creation, Revisions, Metadata & Archival (`REC-06`–`REC-10`)

- **Date:** 2026-12-08
- **Branch:** `feat/application`
- **Executor:** Antigravity (solo mode without Codex + mandatory dual parallel Neon review)
- **Logical Processors:** 16 (`RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`)

## 1. Assignment & Scope

Implemented Slice 5 (`REC-06`–`REC-10`) across `BrewBotApp.Application`, `BrewBotApp.Infrastructure`, test suites, and `docs/agent-tools/`:
1. **Read-Contract & DbContext Prerequisites:**
   - Added `long ConcurrencyVersion` to `RecipeMetadata` and projected `row.ConcurrencyVersion` in `RecipeRepository.GetVersionAsync`.
   - Added `internal IDisposable SuppressConcurrencyVersionAdvance()` in `BrewBotDbContext` so 3-phase `CreateRecipeAsync` commits `ConcurrencyVersion = 1L`.
2. **`REC-06` (`IRecipePreviewQueries.PreviewAndCalculateAsync`):** Read-only validation and brewing calculations (`OG`, `FG`, `ABV`, `IBU`, `Color EBC`, calories) with canonical ingredient lookup, optional `CalculationPolicy` default efficiency, optional `BeerStyle` range comparison (`InRange`/`BelowRange`/`AboveRange`/`Unknown`), explicit `MissingInputs` and `SkippedFromCalculation`, and `ReadyToSave` diagnostics.
3. **`REC-07` (`IRecipeCommands.CreateRecipeAsync`):** Idempotent 3-phase transactional creation (`Proposed -> Saved`) handling PostgreSQL `NOT DEFERRABLE` circular FKs (`fk_recipe_user_id_id_current_version_id` and `fk_recipe_version_user_id_recipe_id`) and depth-ordered `recipe_step` self-FK insertion while writing `DomainOperation` and `DomainAudit`.
4. **`REC-08` (`IRecipeCommands.CreateRecipeRevisionAsync`):** Idempotent optimistic-concurrency revision creation (`RevisionNumber = max + 1`, `ParentVersionId = prior CurrentVersionId`), inheriting unspecified `BeerStyleId`/`CalculationPolicyId`/`Source` (with cloned `SourceRaw`), never mutating existing versions or `BrewPlan`s.
5. **`REC-09` (`IRecipeCommands.UpdateRecipeMetadataAsync`):** Partial update (`RecipeFieldPatch<T>`) of `Name`, `Visibility`, `InternalNotes`, `PublicNotes`, `BeerStyleId`, `Source`. Root-only updates mutate `Recipe` in place (`CreatedNewRevision = false`); `BeerStyleId` or `Source` patches clone the current version, ingredients, and step hierarchy into a new immutable revision (`CreatedNewRevision = true`).
6. **`REC-10` (`IRecipeCommands.ArchiveRecipeAsync`):** Optimistic-concurrency-checked archival (`archived_at`) preserving version history and returning `LinkedBrewPlanCount` without modifying linked plans.

## 2. Changed Files

### Documentation & Specifications
- `docs/superpowers/specs/2026-12-08-recipe-preview-and-commands-design.md`
- `docs/superpowers/plans/2026-12-08-recipe-preview-and-commands.md`
- `docs/superpowers/reports/2026-12-08-recipe-preview-and-commands-antigravity.md`
- `docs/agent-tools/recipes/list-details.md` (`Recipe.ConcurrencyVersion`)
- `docs/agent-tools/recipes/preview-and-commands.md` (`recipe_preview_calculate`, `recipe_create`, `recipe_create_revision`, `recipe_update_metadata`, `recipe_archive`)
- `docs/agent-tools/README.md`

### Application Layer (`server/src/BrewBotApp.Application/Recipes/`)
- `IRecipePreviewReadRepository.cs`
- `IRecipeWriteRepository.cs`
- `RecipeValidation.cs`
- `RecipeRequestHashWriter.cs`
- `Queries/IRecipePreviewQueries.cs`
- `Queries/RecipePreviewQueries.cs`
- `Commands/IRecipeCommands.cs`
- `Commands/RecipeCommands.cs`
- `Commands/RecipeCreateRequestHash.cs`
- `Commands/RecipeCreateRevisionRequestHash.cs`
- `Commands/RecipeUpdateMetadataRequestHash.cs`
- `Commands/RecipeArchiveRequestHash.cs`
- `Models/Queries/RecipePreviewQuery.cs`
- `Models/Results/RecipeMetadata.cs` (added `long ConcurrencyVersion`)
- `Models/Results/{ArchiveRecipeResult,CreateRecipeResult,CreateRecipeRevisionResult,UpdateRecipeMetadataResult}.cs`
- `Models/Results/{RecipeCalculationPolicySummary,RecipeCanonicalIngredientSummary,RecipePreviewIngredientResolution,RecipePreviewResult,RecipePreviewSkippedIngredient,RecipeStyleComparison,RecipeStyleMetricComparison,RecipeStyleMetricStatus}.cs`
- `Models/Commands/{ArchiveRecipeCommand,CreateRecipeCommand,CreateRecipeRevisionCommand,UpdateRecipeMetadataCommand}.cs`
- `Models/Commands/{PreparedArchiveRecipe,PreparedCreateRecipe,PreparedCreateRecipeRevision,PreparedUpdateRecipeMetadata}.cs`
- `Models/Commands/{PreparedRecipeIngredient,PreparedRecipeSource,PreparedRecipeStep,PreparedRecipeTargets}.cs`
- `Models/Commands/{RecipeFieldPatch,RecipeIngredientInput,RecipeSourceInput,RecipeStepInput,RecipeTargetsInput}.cs`

### Infrastructure Layer (`server/src/BrewBotApp.Infrastructure/`)
- `Persistence/BrewBotDbContext.cs` (`SuppressConcurrencyVersionAdvance`)
- `DependencyInjection.cs` (registered `IRecipePreviewQueries`, `IRecipeCommands`, `IRecipePreviewReadRepository`, `IRecipeWriteRepository`)
- `Repositories/RecipeRepository.cs` (`ConcurrencyVersion` projection in `GetVersionAsync`)
- `Repositories/RecipeWriteLocks.cs`
- `Repositories/RecipePreviewReadRepository.cs`
- `Repositories/RecipeAuditSnapshots.cs`
- `Repositories/RecipeWriteRepository.cs`

### Tests
- `server/tests/BrewBotApp.Application.Tests/Recipes/RecipeQueriesTests.cs`
- `server/tests/BrewBotApp.Application.Tests/Recipes/RecipePreviewQueriesTests.cs`
- `server/tests/BrewBotApp.Application.Tests/Recipes/RecipeCommandsTests.cs`
- `server/tests/BrewBotApp.Infrastructure.Tests/Recipes/RecipeRegistrationTests.cs`
- `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/RecipePreviewReadRepositoryTests.cs`
- `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/RecipeWriteReplayTests.cs`
- `server/tests/BrewBotApp.Get.IntegrationTests/PersistentGetFixture.cs`
- `server/tests/BrewBotApp.Get.IntegrationTests/Queries/RecipeDetailReadTests.cs`
- `server/tests/BrewBotApp.Get.IntegrationTests/Queries/RecipePreviewReadTests.cs`
- `server/tests/BrewBotApp.Postgres.IntegrationTests/Commands/*DatabaseTests.cs` (all 7 files updated with `IRecipePreviewReadRepository` + `IRecipeWriteRepository` DI registrations)

## 3. TDD & Verification Evidence

### TDD RED -> GREEN
- **RED (`task-693`):** Ran `dotnet test server/tests/BrewBotApp.Application.Tests/BrewBotApp.Application.Tests.csproj -c Release --filter "FullyQualifiedName~RecipePreviewQueriesTests|FullyQualifiedName~RecipeCommandsTests"`: `Failed: 11, Passed: 2, Total: 13 (84 ms)` — all 11 behavioral tests failed with `NotImplementedException` while constructor null guards passed.
- **GREEN (`task-725`):** Re-ran same filter after implementing `RecipePreviewQueries` and `RecipeCommands`: `Passed: 13, Failed: 0, Total: 13 (107 ms)`.

### Style, Build & Parallel Verification (`task-912`, `task-916`, post-review fixes)
- `dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --verify-no-changes --no-restore` -> Exit `0`
- `dotnet csharpier check server` -> `Checked 1116 files`, Exit `0` (`scripts/check-code-style.ps1` additionally checks untracked `Calculators/`, so `server` was verified directly per repository practice)
- `git diff --check` -> Exit `0`
- `dotnet build server/BrewBotApp.slnx -c Release -m --no-restore` -> `Build succeeded. 0 Warning(s), 0 Error(s)` (`24.61 s`), including compilation of `BrewBotApp.Postgres.IntegrationTests`
- Parallel test execution (`LOGICAL_PROCESSORS=16`, `--no-build --no-restore -c Release -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`, `PARALLEL_ELAPSED_SECONDS=117.2`):
  - `BrewBotApp.Application.Tests`: `Passed: 818, Failed: 0, Skipped: 0, Total: 818` (`400 ms`)
  - `BrewBotApp.Infrastructure.Tests`: `Passed: 2244, Failed: 0, Skipped: 0, Total: 2244` (`1 m 51 s`)
  - `BrewBotApp.Get.IntegrationTests --filter "GetScenario=recipes.preview|GetScenario=recipes.detail"`: `Passed: 15, Failed: 0, Skipped: 0, Total: 15` (`2 s`) against persistent `inventory-history-v1` (zero mutations, empty `ChangeTracker`).

## 4. Targeted Integration Policy Scope & Limitations

- Per `docs/decisions/2026-10-11-targeted-integration-tests.md`, `BrewBotApp.Postgres.IntegrationTests` was compiled (including DI registrations in all 7 `Commands/*DatabaseTests.cs` files) and **not executed**. Mutating PostgreSQL verification for `REC-07`–`REC-10` (actual database execution of 3-phase `Proposed -> Saved` circular FK commit and nested `recipe_step` inserts) remains deferred until explicitly requested or schema-triggered.
- Targeted GET verification on `inventory-history-v1` verified canonical batch lookup, inactive canonical `NotFound`, active beer style range comparison, and `RecipeMetadata.ConcurrencyVersion` projection. `CalculationPolicyId` SQL translation was verified via EF Core Npgsql `.ToQueryString()` and fake-UoW tests; direct `calculation_policy` execution in `RecipePreviewReadTests` was not added without verifying its fixture ID/grant in `inventory-history-v1`.

## 5. Dual Neon Review Summary

Two independent parallel Neon `research` subagents (`Model: "inherit"`) completed full reviews and all real findings were fixed and re-verified:
- **Code Reviewer (`4c927905`) & Spec Auditor (`34c9f243`):**
  1. **[CRITICAL] Double `ConcurrencyVersion` advance in `UpdateRecipeMetadataAsync` (`RecipeWriteRepository.cs`):** Fixed by deferring all `RecipeRow` root mutations (`Name`, `Visibility`, `InternalNotes`, `PublicNotes`) until after `SaveWithExceptionMappingAsync()` inserts the cloned `RecipeVersionRow`, ingredients, and depth-ordered steps; added tracked `BrewBotDbContext` test in `RecipeWriteReplayTests.cs` verifying strictly single `+1` advance (`1L -> 2L`).
  2. **[MODERATE] `JsonDocument` disposal leaks & unnecessary `SourceRaw` projection (`RecipeWriteRepository.cs`):** Added method-scoped `using` disposal for parsed and inherited `SourceRaw` `JsonDocument`s and skipped projecting `v.SourceRaw` when overwritten or in-place.
  3. **[MODERATE] Missing `AcceptedAt` validation in `CreateRecipeRevisionAsync` (`RecipeWriteRepository.cs`):** Projected and verified `currentVersion.AcceptedAt.HasValue`, returning `InvalidData("CurrentVersionId")` when null; added regression test in `RecipeWriteReplayTests.cs`.
  4. **[MODERATE] Non-existent `Garetz` value in `docs/agent-tools/recipes/preview-and-commands.md`:** Removed `Garetz`, leaving supported `Tinseth` and `Rager`.
  5. **[MINOR] `TryResolveMassG` decimal overflow & `allSteps` bounds guard (`RecipePreviewQueries.cs`):** Added `checked` + `RecipeValidation.MaxNumeric18Scale6` cap returning `InvalidRequest` (with unit test in `RecipePreviewQueriesTests.cs`) and added parent index bounds check in `ResolveHopTimingAndTemperature`.
  6. **[MINOR] Tool card error accuracy & report completion:** Clarified `CalculationPolicyId` missing-only `NotFound`, added `Conflict("UserId")` to `recipe_create_revision`/`recipe_update_metadata`/`recipe_archive` cards, and finalized this report.

## 6. Cleanup & Confirmation

- Zero temporary files created in repository or `.artifacts/`; workspace contains only intended Slice 5 changes plus pre-existing user-excluded local files.
- All build, test, and write operations for Slice 5 have stopped prior to creating the focused commit on `feat/application`.
