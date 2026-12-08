# Water Profiles & Water Treatment Calculations Design (`WAT-01`–`WAT-09`)

**Date:** 2026-12-08
**Branch:** `feat/application`
**Workstream:** Application & Infrastructure Slice 4 (`WAT-01`–`WAT-09`)

## 1. Scope & Intent Coverage

- **In Scope:**
  - `WAT-01` (`IWaterProfileQueries.ListProfilesAsync`): list owner-scoped source water profiles with optional text filter (`Name` / `Notes` via escaped `EF.Functions.ILike`), optional `IncludeArchived`, deterministic `UpdatedAt DESC, Id ASC` ordering, and pagination (`Offset`, `Limit` `1..200`).
  - `WAT-02` (`IWaterProfileQueries.GetProfileDetailsAsync`): retrieve a single owner-scoped water profile with explicit `KnownIons`, `UnknownIons`, `ChemistryStatus` (`Known`, `PartialSource`, `UnknownSource`), `IsPhKnown`, and `SourceDocumentVersionId`.
  - `WAT-03` (`IWaterProfileCommands.CreateProfileAsync`): idempotent creation of an owned `water_profile` row with optional ions (`ppm`), optional `Ph`, optional `SourceDocumentVersionId`, optional `Notes`, and `DomainOperation` + `DomainAudit` recording. Allows completely unknown chemistry (all 6 ions `null`, even if `Ph` is provided) and confirmed RO/distilled water (`0` ppm).
  - `WAT-04` (`IWaterProfileCommands.UpdateProfileAsync`): idempotent, optimistic-concurrency-checked (`ExpectedConcurrencyVersion`) partial update (`WaterProfileFieldPatch<T>`) of `Name`, `CaPpm`, `MgPpm`, `NaPpm`, `ClPpm`, `So4Ppm`, `Hco3Ppm`, `Ph`, `SourceDocumentVersionId`, and `Notes`.
  - `WAT-05` (`IWaterProfileCommands.ArchiveProfileAsync`): idempotent, optimistic-concurrency-checked archiving (`archived_at`) of a water profile without mutating existing `brew_plan_water` snapshots or `brew_session` records.
  - `WAT-06` (`IWaterCalculationQueries.CalculateWaterVolumesAsync`): reverse mash and sparge water volume calculation under a target checkpoint (`PreBoil`, `PostBoil`, `IntoFermenter`, `Packaged`), optionally reading defaults from an owned `BrewPlan` and/or owned active `Equipment`. Never requires known water chemistry.
  - `WAT-07` (`IWaterCalculationQueries.CompareWaterWithStyleAsync`): compare a source water profile (or treated water after optional salt/acid additions at a given volume) against `BeerStyle` target water ranges or explicit `TargetWaterProfileRanges`.
  - `WAT-08` (`IWaterCalculationQueries.CalculateSaltAdditionsAsync`): solve salt additions (`Gypsum`, `CalciumChlorideDihydrate`, `CalciumChlorideAnhydrous`, `EpsomSalt`, `BakingSoda`, `TableSalt`, `Chalk`, `SlakedLime`) for a target `BeerStyle` or explicit `TargetWaterProfileRanges`, optionally constrained by owner inventory stock (`UseInventoryStock`, `IncludeExpiredStock`, `ExcludeBrewPlanId`, explicit `InventorySaltBindings`).
  - `WAT-09` (`IWaterCalculationQueries.PredictMashPhAsync`): predict room-temperature (~20 °C) mash pH from source water profile, mash volume, grain bill (`DistilledWaterPh`, `BufferingCapacityMeqPerKgPerPh`, optional default policy), and optional mash salts/acids, optionally loading defaults from an owned `BrewPlan`.
  - Targeted persistent GET verification against `inventory-history-v1` (`water_profile.list`, `water_profile.detail`, `water_calculation.volumes`, `water_calculation.style_compare`, `water_calculation.salts`, `water_calculation.mash_ph`).
- **Out of Scope:**
  - `WAT-10` (`IMashPhCorrectionService.Calculate`) already exists and remains untouched.
  - Mixing multiple water sources inside a single Mash or Sparge group (`v1` uses one source per group).
  - Modifying `BrewPlan` or `BrewPlanWater` rows (handled by Slice 6 `PLN-*`), recording actual brew additions (`BRE-04`), or altering `BrewBotApp.BrewingCalculations`.
  - Database schema migrations or persistent GET fixture changes.

## 2. Authoritative References

- [System Architecture Specification](../../requirements/ai_first_homebrewing_architecture_spec.md) (§§51–56)
- [User Command Catalog](../../planning/2026-10-09-user-command-catalog.md) (`WAT-01`–`WAT-09`)
- [Equipment & Water Schema Module](../../architecture/schema/modules/03-equipment-water.md) (`water_profile`)
- [Dictionary Schema Module](../../architecture/schema/modules/02-dictionary.md) (`beer_style`)
- [Recipes & Plans Schema Module](../../architecture/schema/modules/04-recipes-plans.md) (`brew_plan`, `brew_plan_revision`, `brew_plan_water`, `brew_plan_equipment`, `brew_plan_ingredient`, `brew_plan_step`)
- [Targeted Integration Policy](../../decisions/2026-10-11-targeted-integration-tests.md)

## 3. Data & Validation Contracts

### 3.1 `WaterProfile` Validation & Chemistry Completeness
- `IdempotencyKey`: required, trimmed non-empty, no `'\0'`, UTF-8 byte length `<= 256`.
- `Name`: required on create and non-null on update patch (`Clear` / `null` rejected with `InvalidRequest("Name")`), trimmed `1..200` chars, no `'\0'` (`ck_water_profile_value_name`).
- Ion concentrations (`CaPpm`, `MgPpm`, `NaPpm`, `ClPpm`, `So4Ppm`, `Hco3Ppm`): nullable `decimal` in `[0, 50000]`, rounded to 6 decimal places (`MidpointRounding.AwayFromZero`). Negative or `> 50000` fails with `InvalidRequest("<FieldName>")` (`ck_water_profile_value_*_ppm` and calculator `maxIonPpmAllowed = 50000`).
- `Ph`: nullable `decimal` in `[0, 14]`, rounded to 6 decimal places (`ck_water_profile_value_ph`).
- `SourceDocumentVersionId`: nullable `Guid`; when non-null must not be `Guid.Empty` (`InvalidRequest("SourceDocumentVersionId")`). Write repository verifies row existence in `knowledge_document_version` (and maps `fk_water_profile_source_document_version_id` violations) to `NotFound("SourceDocumentVersionId")`.
- `Notes`: nullable `string`; on create whitespace-only normalizes to `null`; on update `Clear` (`Value == null`) clears to `null`, whereas `Set("   ")` rejects whitespace-only with `InvalidRequest("Notes")`; max `4000` chars, no `'\0'` (`ck_water_profile_value_notes`).
- `Reason` (archive): optional, whitespace-only normalizes to `null`, max `500` chars, no `'\0'`.
- **Known vs Unknown semantics:**
  - `null` ion = unknown; `0` ion = confirmed zero (e.g., RO/distilled water).
  - `ChemistryStatus`:
    - `Known` when all 6 ions (`Ca`, `Mg`, `Na`, `Cl`, `SO4`, `HCO3`) are non-null.
    - `PartialSource` when 1..5 ions are non-null.
    - `UnknownSource` when all 6 ions are `null` — **`Ph` alone does NOT make water chemistry known**.

### 3.2 Ownership, Concurrency & Idempotency
- Every query requires authenticated actor (`IQueryAccessService.CheckAccess`) and filters by `UserId == ownerId`. Missing/foreign/hidden-archived records return `QueryFailureKind.NotFound` (`"WaterProfile"`, `"BrewPlan"`, `"Equipment"`, `"BeerStyle"`).
- Every command requires `actorContext.UserId != Guid.Empty` (`AuthenticationRequired`).
- Inside write transaction (`IUnitOfWork.BeginTransactionAsync`):
  1. `InventoryWriteLocks.AcquireIdempotencyLockAsync` -> `InventoryOperationPersistence.LookupExistingOperationAsync`.
  2. Replay match validates `OperationStatusCommitted`, `Kind`, `RequestHash`, and `ExpectedConcurrencyVersion` + single audit snapshot (`"WaterProfile"` / `"WaterProfileCreated"` | `"WaterProfileUpdated"` | `"WaterProfileArchived"`).
  3. On miss: `WaterWriteLocks.AcquireOwnerWaterProfileLockAsync` (`pg_advisory_xact_lock` on `brewbot:water-profile:v1:{ownerId:N}`), `VerifyActiveUserAsync(ownerId)`, domain checks (`NotFound` / `Conflict`), `DomainOperationRow`, `DomainAuditRow`, commit.
- `ArchiveProfileAsync` sets `ArchivedAt` and bumps `ConcurrencyVersion` without touching `brew_plan_water` or `brew_session` rows.

### 3.3 Water Calculation Semantics (`WAT-06`–`WAT-09`)
- **Persistent read-only DB constraint (`inventory-history-v1`):** `WaterCalculationReadRepository` and `WaterProfileReadRepository` MUST NOT query `user_settings`, `ingredient_tag`, `canonical_ingredient_tag`, or `ingredient_reference`.
- **`WAT-06` (`CalculateWaterVolumesAsync`):**
  - Resolves defaults from optional owned `BrewPlan` (`FrozenRevisionId ?? CurrentRevisionId` -> `TargetVolumeMl`, `TargetVolumeBasis`, `BrewPlanEquipmentRow` limits & `BoilOffMlPerHour`, sum of top-level boil `BrewPlanStepRow` durations identified via step name/description or top-level `Timed` steps linked to `Boil` stage ingredients, sum of `Malt` + `Mash`/`Adjunct` `BrewPlanIngredientRow` gram masses while listing non-gram malt names in `SkippedNonMassGrainNames`) and optional owned active `Equipment` (active non-archived `EquipmentRow`).
  - Explicit query parameters override plan/equipment defaults.
  - Equipment volume bounds sanitized like `EquipmentMatchEvaluator`: pass only `> 0m` limits to `EquipmentProfile`, and drop `RecommendedWorkingMl` when `< MinimumWorkingMl` or `> MaximumWorkingMl` so valid saved equipment never produces `InconsistentEquipmentLimits`.
  - Missing `TargetVolumeMl` (after plan lookup) or missing `GrainMassG` (when no `BrewPlanId` provided; plan with zero grain rows defaults to `0m`) returns `CalculationStatus.Unavailable` with `MissingInput` diagnostics instead of throwing.
- **`WAT-07` (`CompareWaterWithStyleAsync`):**
  - Rejects simultaneous `WaterProfileId` + `SourceProfile` (`InvalidRequest("SourceProfile")`), simultaneous `BeerStyleId` + `TargetRanges` (`InvalidRequest("TargetRanges")`), or missing both `BeerStyleId` and `TargetRanges` (`InvalidRequest("BeerStyleId")`).
  - When `SaltAdditions` or `AcidAdditions` are supplied (non-empty), calls `IWaterChemistryCalculator.CalculateWaterAdjustment` first and evaluates the resulting `Mash` stage against `ResolvedTargetRanges`; if adjustment returns `InvalidInput` or `Unavailable` without `Mash`, propagates diagnostics cleanly.
- **`WAT-08` (`CalculateSaltAdditionsAsync`):**
  - When `UseInventoryStock == true` (or `InventorySaltBindings` is provided), loads active owned packages (`CurrentAmount > 0m`) matching `IngredientKind == "WaterAddition"` or explicit binding IDs, and subtracts active `"g"` `InventoryReservationRow` amounts (excluding `ExcludeBrewPlanId` if specified):
    - Package-bound reservations (`InventoryItemId != null`) subtract from that specific package (`max(0, CurrentAmount - pkgReserved)`).
    - Canonical-bound reservations (`InventoryItemId == null`) subtract from the canonical group sum (`max(0, sum(pkgFree) - canonicalReserved)`).
  - Deterministic classification (`WaterSaltInventoryClassifier`):
    - Explicit `InventorySaltBindings` take precedence (matching `InventoryItemId` first, then `CanonicalIngredientId`).
    - Built-in rules classify `Gypsum`, `EpsomSalt`, `BakingSoda`, `TableSalt`, `Chalk`, `SlakedLime`, and disambiguate `CalciumChlorideDihydrate` vs `CalciumChlorideAnhydrous` by form/concentration (`dihydrate`/`77%`/`74-77%` vs `anhydrous`/`100%`/`94-99%`). Unconfirmed Calcium Chloride produces `WaterSaltInventoryIssue(..., "AmbiguousSaltForm", ...)` and is NEVER guessed.
    - Non-gram packages emit `"NonGramUnit"`; expired packages (`BestBefore < todayUtc`) emit `"ExpiredPackage"` and are excluded unless `IncludeExpiredStock == true`.
  - When `UseInventoryStock == true`, resolved `FreeAvailableG` caps are intersected (`Math.Min`) with any `ExplicitMaxSaltMassesG` (preserving negative explicit caps so solver emits `InvalidInput`). If no usable classified salts remain under `UseInventoryStock == true`, returns `CalculationStatus.Unavailable` with explicit `MissingInput` diagnostics (plus `UnknownWaterSource` if source water is also unknown).
- **`WAT-09` (`PredictMashPhAsync`):**
  - Optionally loads `MashVolumeMl`, `Mash` `BrewPlanWaterRow` source ions, and gram-measured `Malt` rows from an owned `BrewPlan`.
  - Explicit `WaterProfileId` / `SourceProfile` overrides plan water snapshot; explicit `MashVolumeMl` / `Grains` override plan values.
  - Because `BrewPlanIngredientRow` does not store distilled-water malt pH or buffering capacity, plan-derived gram malts have `DistilledWaterPh = null` and `BufferingCapacityMeqPerKgPerPh = null`, causing `WaterChemistryCalculator.PredictMashPh` to return explicit `MissingGrainDistilledWaterPh` / `MissingGrainBufferingCapacity` diagnostics unless the caller supplies grain DI pH / buffering values in `Grains`. Missing `MashVolumeMl` or empty/missing `Grains` (including plans with zero gram-measured malts) returns `CalculationStatus.Unavailable` with explicit `MissingInput` diagnostics without fabricating inputs, while also surfacing any missing DI pH / buffering diagnostics when malts are known.
