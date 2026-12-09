# Design Spec: BrewPlan Adaptation Preview, Draft Commands, Equipment/Water Selection & Substitutions (`PLN-01`, `PLN-02`, `PLN-06`, `PLN-07`, `PLN-08`, `PLN-09`, `PLN-10`)

**Date:** 2026-12-09
**Branch:** `feat/application`
**Status:** Approved for Slice 6A Implementation
**Authoritative Inputs:**
- [Architecture Spec](../../requirements/ai_first_homebrewing_architecture_spec.md) (§§27, 34–36, 39, Example B)
- [Product Clarifications](../../decisions/2026-10-07-product-clarifications.md)
- [User Command Catalog](../../planning/2026-10-09-user-command-catalog.md) (`PLN-01`–`PLN-10`)
- [Repository Layer Decision](../../decisions/2026-10-09-repository-layer.md)
- [Basic Read Access Decision](../../decisions/2026-10-13-basic-read-access.md)

---

## 1. Scope & Boundary

Slice 6A implements the **read-only adaptation/substitution previews** and **Draft lifecycle commands** for `BrewPlan`:

| Intent | Method | Kind | Scope |
| --- | --- | --- | --- |
| `PLN-01` | `IBrewPlanAdaptationQueries.PreviewAdaptationAsync` | Read / Calc | Scales an accepted `RecipeVersion` to target batch volume/efficiency, computes targets/style comparison, checks selected equipment limits & live occupancy (non-blocking warnings), and evaluates read-only stock availability without creating plans or reservations. |
| `PLN-09` | `IBrewPlanAdaptationQueries.CalculateIngredientSubstitutionAsync` | Read / Calc | Calculates IBU-preserving hop replacement (`Example B`) or extract-preserving fermentable replacement against an inventory package or manual replacement properties; refuses to fabricate missing AA%; surfaces package expiry and property differences. |
| `PLN-02` | `IBrewPlanDraftCommands.CreateDraftPlanAsync` | Write | Persists a new `BrewPlan` (`Status = "Draft"`, `SchedulePrecision = "Unscheduled"`, `FrozenRevisionId = null`, `ConcurrencyVersion = 1L`) and initial `BrewPlanRevision` (`RevisionNumber = 1`) with ingredients, steps, equipment snapshots, and water groups/additions. Zero reservations created. |
| `PLN-06` | `IBrewPlanDraftCommands.UpdateDraftPlanAsync` | Write | Updates a `Draft` plan's metadata (`Name`, `Notes`) and/or creates a new `BrewPlanRevision` (`RevisionNumber + 1`) with updated targets, ingredients, steps, carrying forward prior equipment and water snapshots unless superseded. |
| `PLN-07` | `IBrewPlanDraftCommands.SetDraftEquipmentAsync` | Write | Replaces equipment snapshots on a new `BrewPlanRevision` (`RevisionNumber + 1`) of a `Draft` plan, capturing current equipment/power specs and returning non-blocking `EquipmentWarnings` (capacity, occupancy, Faulty/Maintenance). |
| `PLN-08` | `IBrewPlanDraftCommands.SetDraftWaterAsync` | Write | Replaces `Mash`/`Sparge` water groups and `BrewPlanWaterAddition` links on a new `BrewPlanRevision` (`RevisionNumber + 1`) of a `Draft` plan. Supports unknown source chemistry (`TreatmentState = "UnknownSource"`) and inline `WaterAddition` ingredients. |
| `PLN-10` | `IBrewPlanDraftCommands.ApplyDraftSubstitutionAsync` | Write | Applies a confirmed ingredient replacement to a `Draft` plan on a new `BrewPlanRevision` (`RevisionNumber + 1`), updating `BrewPlanStep.IngredientId` and `BrewPlanWaterAddition.IngredientId` references atomically. |

### Explicit Exclusions (Slice 6B)
- `PLN-05` (assign/reschedule brew date), `PLN-12` (`Draft -> Planned` with `inventory_reservation` + `reservation_event` creation), `PLN-15` (cancel unstarted plan & release reservations), and `PLN-17` (retry cancelled brew as a new plan) belong to **Slice 6B**.
- Draft operations **never** create `inventory_reservation` or `reservation_event` rows, **never** set `FrozenRevisionId` / `FrozenAt`, and **never** mutate `Recipe` or `RecipeVersion`.

---

## 2. Behavioral Rules & Invariants

1. **Actor & Ownership Isolation:**
   - Every query and command checks `IApplicationActorContext` (`AuthenticationRequired` if unauthenticated).
   - Every owner-scoped entity (`RecipeVersion`, `BrewPlan`, `InventoryItem`, `Equipment`, `WaterProfile`) is filtered by `UserId == ownerId`. Missing or cross-owner IDs return `NotFound` (`QueryFailureKind.NotFound` / `CommandFailureKind.NotFound`), never exposing cross-tenant existence.
2. **Default Volume Basis (`PLN-01`, `PLN-02`):**
   - Per product clarifications, when `TargetVolumeMl` is specified without `TargetVolumeBasis`, it defaults to `"IntoFermenter"`.
   - When `TargetVolumeMl` is null, `TargetVolumeBasis` must also be null (`ck_brew_plan_revision_volume_basis`).
   - Similarly, `(EfficiencyPercent == null) == (EfficiencyBasis == null)` (`ck_brew_plan_revision_efficiency_basis`).
3. **Recipe Immutability & Missing Original Data (`PLN-01`):**
   - Source `RecipeVersion` must have `AcceptedAt != null` (or return `InvalidData`/`NotFound` on unaccepted candidate versions? Only accepted `RecipeVersion`s can be adapted; `SourceRecipeVersionId` belonging to an archived recipe is excluded unless `IncludeArchivedRecipe = true` on `PLN-01`, and rejected on `CreateDraftPlanAsync` with `Conflict("SourceRecipeVersionId")`).
   - If the source recipe lacks `TargetVolumeMl`, scaling is unavailable (`VolumeScaleFactor = null`, diagnostic `MissingOriginalVolume`), so original ingredient quantities are preserved verbatim without crashing.
   - If `CalculationPolicyId` is supplied (or inherited from the source recipe), its `InitialEfficiencyPercent` / `EfficiencyBasis` may supply the target efficiency assumption when explicit `TargetEfficiencyPercent` is omitted, marked explicitly as an assumption.
4. **Non-Blocking Equipment Warnings (`PLN-01`, `PLN-02`, `PLN-07`):**
   - Equipment volume constraint violations (`IBrewVolumeAndEquipmentCalculator.CheckEquipmentConstraints`), open `BrewEquipmentUseRow` (`EndedAt == null`) occupancies, `Faulty`/`Maintenance`/`Unknown` operational statuses, and missing volume limits emit structured `BrewPlanEquipmentWarning` records.
   - Per product clarifications, equipment occupancy and missing limits **never block** planning (`PLN-01`, `PLN-02`, `PLN-07` still succeed).
5. **Example B Hop & Fermentable Substitution (`PLN-09`):**
   - Hop substitution uses `IBrewRecipeAndBatchCalculator.SubstituteHop`:
     - When `OriginalAlphaAcidPercent` is `null` -> returns `CalculationStatus.Unavailable` with `MissingInputs` (`OriginalAlphaAcidMissing`) and explains why AA-based equivalence cannot be calculated. **Never** fabricates a default AA%.
     - When `ReplacementAlphaAcidPercent` is `null` -> returns `CalculationStatus.Unavailable` with `MissingInputs` (`ReplacementAlphaAcidMissing`).
     - Supports optional boil-time and hop-form adjustments when both sides are known; linked boil step duration on `BrewPlanStep` is used when available and not overridden.
   - Fermentable substitution uses `IBrewRecipeAndBatchCalculator.SubstituteFermentable`:
     - Uses extract %, extract basis (`AsIs`/`DryBasis`), and moisture %.
     - When replacement extract is omitted and `UseReferenceExtractFallback = true` for a canonical replacement, resolves the latest `IngredientReferenceRow` (highest `RevisionNumber`) if it provides extract data, surfacing `PropertyBasis = "Reference"` and an explicit `CalculationAssumption`. Otherwise returns `Unavailable` with missing extract inputs.
   - When `ReplacementPackageId` is provided, verifies ownership and non-archived status, reads package properties and active reservations (`ReservedAmount` on `InventoryReservationRow` where `Status == "Active"`), flags expired packages (`BestBeforeDate` < today UTC) as a warning, and lists property differences (`AlphaAcidPercent`, `ExtractPercent`, `ColorEbc`, `Form`, `CropYear`, `ManufacturerName`).
6. **Water Treatment & Unknown Chemistry (`PLN-08`):**
   - Each `BrewPlanRevision` can have at most one `Mash` and one `Sparge` `BrewPlanWaterRow` (`uq_brew_plan_water_group`).
   - Unknown source water chemistry (`TreatmentState = "UnknownSource"`, null ions/pH) is explicitly valid and must not block planning or volume recording.
   - `BrewPlanWaterAdditionRow` maintains a 1-to-1 link (`uq_brew_plan_water_addition_ingredient`) with a `BrewPlanIngredientRow` on the same `(UserId, BrewPlanId, PlanRevisionId)`. Inline additions create `BrewPlanIngredientRow` (`Stage = "WaterTreatment"`, `IngredientKind = "WaterAddition"`) plus the corresponding `BrewPlanWaterAdditionRow`.
7. **Draft-Only Mutation Guard (`PLN-06`, `PLN-07`, `PLN-08`, `PLN-10`):**
   - All Draft write commands verify: `plan.ArchivedAt == null` (`Conflict("ArchivedAt")`), `plan.Status == "Draft" && plan.FrozenRevisionId == null` (`Conflict("Status")`), and `plan.ConcurrencyVersion == command.ExpectedConcurrencyVersion` (`Conflict("ExpectedConcurrencyVersion")`).
   - Revision-creating updates (`UpdateDraftPlanAsync` with revision changes, `SetDraftEquipmentAsync`, `SetDraftWaterAsync`, `ApplyDraftSubstitutionAsync`) clone/carry forward unchanged sibling revision rows (`Ingredients`, `Steps`, `Equipment`, `WaterGroups`, `WaterAdditions`) onto the new `BrewPlanRevision` so `BrewPlanRepository.GetPlanAsync` and `BrewPlanResourcesRepository.GetResourcesAsync` always read a complete snapshot for `CurrentRevisionId`.

---

## 3. Persistence, Schema Constraints & Concurrency

### 3.1 Circular & Self-Referential Foreign Keys
In `20261007192548_InitialFullSchema.cs`:
- `fk_brew_plan_user_id_id_current_revision_id` (`brew_plan` -> `brew_plan_revision`) is **`DEFERRABLE INITIALLY DEFERRED`**.
- `fk_brew_plan_revision_user_id_brew_plan_id_source__5ba23f42e2f8` (`brew_plan_revision` -> `brew_plan`) is **`NOT DEFERRABLE INITIALLY IMMEDIATE`**.
- `fk_brew_plan_revision_user_id_operation_id` (`brew_plan_revision` -> `domain_operation`) is **`NOT DEFERRABLE INITIALLY IMMEDIATE`**.
- `fk_domain_operation_user_id_target_plan_id` (`domain_operation` -> `brew_plan`) is **`NOT DEFERRABLE INITIALLY IMMEDIATE`**.
- `fk_brew_plan_step_user_id_brew_plan_id_plan_revisi_3846fe191a3f` (`brew_plan_step.parent_step_id` -> `brew_plan_step.id`) is **`NOT DEFERRABLE INITIALLY IMMEDIATE`**.

Therefore, **`CreateDraftPlanAsync`** executes in 5 deterministic phases inside one transaction:
1. Insert `DomainOperationRow` (`Status = "Prepared"`, `CommittedAt = null`, `TargetPlanId = null`, `ConcurrencyVersion = 1L`) -> `SaveChanges`.
2. Insert `BrewPlanRow` (`Status = "Draft"`, `CurrentRevisionId = revisionId`, `ConcurrencyVersion = 1L`) -> `SaveChanges` (deferred FK check waits until commit).
3. Insert `BrewPlanRevisionRow` (`RevisionNumber = 1`, `OperationId = operationId`), `BrewPlanIngredientRow`s, `BrewPlanEquipmentRow`s, `BrewPlanWaterRow`s, `BrewPlanWaterAdditionRow`s -> `SaveChanges`.
4. Insert `BrewPlanStepRow`s in topological depth waves (depth 0 roots, depth 1 children, ...) -> `SaveChanges` per wave.
5. Under `dbContext.SuppressConcurrencyVersionAdvance()`, update `DomainOperationRow` (`TargetPlanId = planId`, `Status = "Committed"`, `CommittedAt = now`) and insert `DomainAuditRow` (`EntityKind = "BrewPlan"`, `Action = "BrewPlanDraftCreated"`), `SaveChanges`, and `CommitAsync()`. `BrewPlanRow` is untouched in Phase 5, guaranteeing `ConcurrencyVersion == 1L`.

For **`UpdateDraftPlanAsync` / `SetDraftEquipmentAsync` / `SetDraftWaterAsync` / `ApplyDraftSubstitutionAsync`**:
1. Insert `DomainOperationRow` (`Status = "Committed"`, `TargetPlanId = planId`) + new `BrewPlanRevisionRow` + new/cloned child rows (`Ingredients`, `Equipment`, `Water`, `WaterAdditions`) -> `SaveChanges` (WITHOUT touching `BrewPlanRow`).
2. Insert new/cloned `BrewPlanStepRow`s in topological depth waves -> `SaveChanges` per wave (WITHOUT touching `BrewPlanRow`).
3. Mutate `BrewPlanRow` **once** (`CurrentRevisionId = newRevisionId`, `UpdatedAt = now`, plus patched `Name`/`Notes` if changed) and add `DomainAuditRow` -> single `SaveChanges` (`ConcurrencyVersion` advances strictly by `+1`: `1L -> 2L`) -> `CommitAsync()`.

### 3.2 Locks & Idempotency
- Advisory locks per transaction:
  1. `InventoryWriteLocks.AcquireIdempotencyLockAsync(dbContext, ownerId, idempotencyKey)`
  2. `BrewPlanWriteLocks.AcquireOwnerPlanLockAsync(dbContext, ownerId)` (`SHA256("brewbot:brew-plan:v1:{ownerId:N}")`)
- Canonical SHA-256 request hashes per command enable deterministic replay (`WasReplayed = true`) from `DomainAuditRow` (`EntityKind = "BrewPlan"`), or `Conflict("IdempotencyKey")` on mismatch.

---

## 4. Test & Verification Strategy
- **TDD RED -> GREEN** in `BrewBotApp.Application.Tests/BrewPlans/` (`BrewPlanAdaptationQueriesTests`, `BrewPlanDraftCommandsTests`).
- **Infrastructure & Replay Tests** in `BrewBotApp.Infrastructure.Tests/` (`BrewPlanDraftRegistrationTests`, `BrewPlanAdaptationReadRepositoryTests` including EF Npgsql `.ToQueryString()` SQL translation checks, `BrewPlanWriteReplayTests` including tracked `BrewBotDbContext` single `+1` `ConcurrencyVersion` checks).
- **Targeted Persistent GET Tests** in `BrewBotApp.Get.IntegrationTests/Queries/BrewPlanAdaptationReadTests.cs` (`plans.adaptation`, `plans.substitution`) on `inventory-history-v1` (zero mutations, empty `ChangeTracker`).
- **Targeted Integration Policy:** Compile `BrewBotApp.Postgres.IntegrationTests` via `dotnet build server/BrewBotApp.slnx -c Release -m` without executing mutating PostgreSQL tests.
