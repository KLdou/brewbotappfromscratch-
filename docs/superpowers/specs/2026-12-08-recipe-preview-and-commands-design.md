# Recipe Preview, Creation, Revisions, Metadata & Archival Design (`REC-06`–`REC-10`)

**Date:** 2026-12-08
**Branch:** `feat/application`
**Workstream:** Application & Infrastructure Slice 5 (`REC-06`–`REC-10`)

## 1. Scope & Intent Coverage

- **In Scope:**
  - **Existing read contract prerequisite:** Add `long ConcurrencyVersion` to `RecipeMetadata` (projected in `RecipeRepository.GetVersionAsync`) so callers can pass `ExpectedConcurrencyVersion` into `REC-08`, `REC-09`, and `REC-10`.
  - **`REC-06` (`IRecipePreviewQueries.PreviewAndCalculateAsync`):** Read-only validation and brewing metric calculation (`OG`, `FG`, `ABV`, `IBU`, `Color EBC`, calories) for an unsaved proposed or edited recipe draft, with optional canonical ingredient resolution, optional `CalculationPolicy` efficiency default, optional `BeerStyle` range comparison (`InRange` / `BelowRange` / `AboveRange` / `Unknown`), explicit save-readiness issues, and zero DB mutations.
  - **`REC-07` (`IRecipeCommands.CreateRecipeAsync`):** Idempotent atomic creation of a new active `Saved` recipe with initial immutable `RecipeVersion` (revision `1`, `AcceptedAt = committedAt`, `ProposalOperationId = operationId`), ingredients, hierarchical steps, `DomainOperation`, and `DomainAudit`. Commits inside one transaction using 3-phase `Proposed -> Saved` transition to satisfy PostgreSQL's `NOT DEFERRABLE` circular FKs (`fk_recipe_user_id_id_current_version_id` and `fk_recipe_version_user_id_recipe_id`) while keeping initial `ConcurrencyVersion == 1L`.
  - **`REC-08` (`IRecipeCommands.CreateRecipeRevisionAsync`):** Idempotent, optimistic-concurrency-checked update of recipe composition, quantities, steps, or targets by appending a new immutable `RecipeVersion` (`RevisionNumber = max(RevisionNumber) + 1`, `ParentVersionId = previous CurrentVersionId`, `AcceptedAt = committedAt`) and repointing `Recipe.CurrentVersionId`. Never mutates older `RecipeVersion` rows or existing `BrewPlan` snapshots.
  - **`REC-09` (`IRecipeCommands.UpdateRecipeMetadataAsync`):** Idempotent, optimistic-concurrency-checked partial update (`RecipeFieldPatch<T>`) of `Name`, `Visibility`, `InternalNotes`, `PublicNotes`, `BeerStyleId`, and `Source`. Updating root-only fields updates `Recipe` in place (`CreatedNewRevision = false`); updating `BeerStyleId` or `Source` (which reside on immutable `recipe_version`) clones the current version's targets, ingredients, and step hierarchy (remapping `ParentStepId` and `IngredientId`) into a new immutable `RecipeVersion` (`CreatedNewRevision = true`).
  - **`REC-10` (`IRecipeCommands.ArchiveRecipeAsync`):** Idempotent, optimistic-concurrency-checked archival (`archived_at`) of a `Saved` recipe without deleting historical `RecipeVersion` rows or breaking existing `BrewPlan` references. Returns `LinkedBrewPlanCount`.
  - Targeted persistent GET verification against `inventory-history-v1` (`recipes.preview`, `recipes.detail`).
- **Out of Scope:**
  - `REC-01`–`REC-03` (`IRecipeQueries`) are already implemented and remain untouched apart from exposing `RecipeMetadata.ConcurrencyVersion`.
  - `REC-04`/`REC-05` conversational recipe synthesis, `REC-11` revision diff, `REC-12`–`REC-14` external URL/file import & unmapped import workflow, `REC-15` copy (`CopiedFromRecipeId`), `REC-16` preference-based recommendations.
  - Creating or updating `BrewPlan` rows (covered by Slice 6 `PLN-*`).
  - Database migrations or modifying `BrewBotApp.BrewingCalculations`.

## 2. Authoritative References

- [System Architecture Specification](../../requirements/ai_first_homebrewing_architecture_spec.md) (§§21–29, 56, 58, 77)
- [User Command Catalog](../../planning/2026-10-09-user-command-catalog.md) (`REC-06`–`REC-10`)
- [Recipes & Plans Schema Module](../../architecture/schema/modules/04-recipes-plans.md) (`recipe`, `recipe_version`, `recipe_ingredient`, `recipe_step`)
- [Dictionary Schema Module](../../architecture/schema/modules/02-dictionary.md) (`canonical_ingredient`, `beer_style`, `calculation_policy`)
- [Targeted Integration Policy](../../decisions/2026-10-11-targeted-integration-tests.md)

## 3. Data & Validation Contracts

### 3.1 Schema & Input Invariants (`04-recipes-plans.md`)
- **`IdempotencyKey`:** required, trimmed non-empty, no `'\0'`, UTF-8 byte length `<= 256`.
- **`Recipe.Name` / `RecipeVersion.NameSnapshot`:** trimmed `1..200` chars, no `'\0'` (`ck_recipe_value_name`, `ck_recipe_version_value_name_snapshot`).
- **`Visibility`:** case-insensitive canonicalized to `Private`, `Unlisted`, or `Public` (`ck_recipe_value_visibility`, default `"Private"` on create).
- **`InternalNotes` / `PublicNotes`:** optional, trimmed; on create empty -> `null`; on update `Clear` sets `null`, `Set("   ")` rejects whitespace-only with `InvalidRequest`; max `4000` chars, no `'\0'`.
- **`RecipeTargetsInput`:**
  - `TargetVolumeMl`: `null` or `>= 0`; paired strictly with `TargetVolumeBasis` in `{PreBoil, PostBoil, IntoFermenter, Packaged}` (`(ml is null) == (basis is null)` per `ck_recipe_version_volume_basis`).
  - `TargetOgBrix` in `[0, 100]`; `TargetFgBrix <= 100` (within `numeric(18,6)`); `TargetAbvPercent` in `[0, 100]`; `TargetIbu >= 0`; `TargetColorEbc >= 0`.
  - `EfficiencyPercent` in `[0, 100]`; paired strictly with `EfficiencyBasis` in `{MashExtraction, IntoFermenter}` (`(pct is null) == (basis is null)` per `ck_recipe_version_efficiency_basis`).
- **`RecipeSourceInput`:**
  - `SourceKind`: required trimmed `1..100` chars (`"Manual"` default on create).
  - `SourceUrl` (`<= 2000`), `SourceName` (`<= 200`), `SourceAuthor` (`<= 200`), `SourceFormat` (`<= 100`): optional trimmed, empty -> `null`.
  - `SourceRawJson`: optional trimmed JSON string validated via `JsonDocument.Parse` before persistence into `jsonb`.
- **`RecipeIngredientInput`:**
  - `1..500` items on `CreateRecipe` / `CreateRecipeRevision` (`0..500` allowed on `PreviewAndCalculate` so incomplete drafts can still be analyzed).
  - `OriginalName` required trimmed `1..200`; `Amount > 0`; `Unit` in `{g, ml, each}` (`each` requires whole integer `Amount == decimal.Truncate(Amount)`); `Stage` in `{Mash, Boil, Whirlpool, Fermentation, Packaging, WaterTreatment, Other}`; `Position >= 0`.
  - Optional `IngredientKind` in `{Malt, Hop, Yeast, WaterAddition, Adjunct, FiningOrProcessingAid, Other}`; `CanonicalIngredientId` nullable (`!= Guid.Empty`).
  - Optional properties matching schema CHECKs: `CropYear >= 1900`, `AlphaAcidPercent` in `[0, 100]`, `ColorEbc >= 0`, `ExtractPercent` in `[0, 100]` (requires non-null `ExtractBasis` in `{AsIs, DryBasis, Unknown}`), `MoisturePercent` in `[0, 100]`, `ConcentrationPercent` in `[0, 100]` (requires non-null `ConcentrationBasis` in `{MassFraction, VolumeFraction, Unknown}`), `DensityGPerMl > 0`, `GrainState` in `{Whole, Milled}`.
  - Optional unique `ClientKey` (trimmed `1..100`) to link `RecipeStepInput.IngredientClientKey`.
- **`RecipeStepInput`:**
  - `0..500` items.
  - `Kind` in `{Action, Timed, Wait, Measurement, Heating, Fermentation}`; `Position >= 0`; `Name` required trimmed `1..200`; optional `Description <= 4000`; `DurationSeconds >= 0`; `RelativeOffsetSeconds >= 0`.
  - `TemperatureMinC`/`TemperatureMaxC >= -273.15` (`min <= max`); `PhMin`/`PhMax` in `[0, 14]` (`min <= max`); `ExpectedMeasurement` nullable or in `{Density, PH, Temperature, Volume, Other}`.
  - Optional unique `ClientKey` (trimmed `1..100`). `ParentStepClientKey` must reference an existing step `ClientKey` (no self-reference, acyclic — verified by DFS). `IngredientClientKey` must reference an existing ingredient `ClientKey`.
- Every `decimal` value stored in `numeric(18,6)` columns is checked against `decimal(18,6)` magnitude bounds (`<= 999_999_999_999.999999m`, rounded cleanly to 6 scale digits where specified, rejecting overflow with `InvalidRequest`).

### 3.2 `REC-06` Preview & Calculation Behavior
- Pure read-only analysis; zero database writes; `inventory-history-v1` only touches manifest-allowed tables (`canonical_ingredient`, `beer_style`, `calculation_policy`).
- Canonical batch lookup verifies existence & `IsActive == true` -> `NotFound("CanonicalIngredientId")`; if `DeclaredIngredientKind` mismatches `canonical.Kind` -> `InvalidRequest("Ingredients[i].IngredientKind")`.
- Optional `BeerStyleId` resolves via `IBeerStyleReadRepository.GetStyleDetailsAsync`; optional `CalculationPolicyId` resolves via `IRecipePreviewReadRepository.GetCalculationPolicyAsync`. Missing -> `NotFound`.
- Fermentables (`Malt`, `Adjunct` in gram mass or `ml` with `DensityGPerMl`) feed `OriginalGravity` + `Color`; thermal `Hop` additions (`Boil`, `Whirlpool` in grams with linked step timing/temperature) feed `Bitterness`; non-thermal hop stages (`Fermentation`, `Packaging`, `Mash`, `Other`) are cleanly excluded and noted.
- Guards `IBrewRecipeAndBatchCalculator.CalculateRecipeSummary` against empty fermentables or `TargetVolumeMl <= 0` or `EfficiencyPercent == 0`: emits `CalculationStatus.Unavailable` / `Partial` with explicit `MissingInputs` diagnostics rather than `InvalidInput`.
- Computes `RecipeStyleComparison` (`InRange`, `BelowRange`, `AboveRange`, `Unknown`) preserving `null` as `Unknown`.
- Computes `ReadyToSave` and `SaveReadinessIssues` (e.g., empty recipe name, zero ingredients, `TargetVolumeMl` unspecified) so callers know whether `REC-07` can immediately persist the preview.

### 3.3 Ownership, Circular FK Insertion, Immutability & Concurrency (`REC-07`–`REC-10`)
- All commands authenticate via `IApplicationActorContext.UserId`, verify active non-archived `AppUserRow`, and acquire PostgreSQL locks in strict order:
  1. `InventoryWriteLocks.AcquireIdempotencyLockAsync` -> lookup existing `DomainOperationRow` + validate hash/kind/version/audit replay.
  2. `RecipeWriteLocks.AcquireOwnerRecipeLockAsync` (`pg_advisory_xact_lock` on `brewbot:recipe:v1:{ownerId:N}`).
- **`CreateRecipeAsync` 3-phase insert:**
  - Phase A: `DomainOperationRow` + `RecipeRow(State = "Proposed", CurrentVersionId = null, ConcurrencyVersion = 1L)` -> `SaveChangesAsync`.
  - Phase B: `RecipeVersionRow` + `RecipeIngredientRow`s + `RecipeStepRow`s persisted level-by-level by hierarchy depth (`0, 1, ...`) to satisfy `fk_recipe_step_user_id_recipe_version_id_parent_step_id` (`NOT DEFERRABLE`).
  - Phase C: Update `RecipeRow(State = "Saved", CurrentVersionId = versionId, UpdatedAt = committedAt)` + add `DomainAuditRow` inside `using (dbContext.SuppressConcurrencyVersionAdvance())` -> `SaveChangesAsync` -> `CommitAsync`, preserving `ConcurrencyVersion == 1L`.
- **`CreateRecipeRevisionAsync` / `UpdateRecipeMetadataAsync` / `ArchiveRecipeAsync`:**
  - Operate only on owned `State == "Saved"` recipes with `ArchivedAt == null` and matching `ExpectedConcurrencyVersion` (`Conflict("Recipe")` if archived; `Conflict("ExpectedConcurrencyVersion")` on version mismatch or `DbUpdateConcurrencyException`).
  - New revisions compute `max(RevisionNumber) + 1`, link `ParentVersionId` to the prior `CurrentVersionId`, keep previous `RecipeVersion`, `RecipeIngredient`, and `RecipeStep` rows completely untouched, and never modify existing `BrewPlan` rows.
