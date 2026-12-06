# Inventory Freshness Alerts & Package Matching Design (`INV-14`–`INV-15`)

- **Date:** 2026-12-06
- **Scope:** Read-only Application queries (`IInventoryFreshnessQueries`, `IInventoryMatchingQueries`), Infrastructure repositories (`InventoryFreshnessRepository`, `InventoryMatchingRepository`), DI registrations, unit/repository tests, persistent PostgreSQL `GET` integration tests (`inventory.freshness`, `inventory.matching`), and agent tool catalog cards for `INV-14` and `INV-15`.
- **Out of Scope:** Database schema changes, migrations, fixture mutations, write commands (`INV-06`–`INV-13` already committed), `INV-16`–`INV-23` (`?` intents), and runtime AI/HTTP adapters.

## Authoritative Decisions & Sources

- [Architecture specification](../../requirements/ai_first_homebrewing_architecture_spec.md) (§10 Freshness, §7 Ingredient tags & substitution, §88 Example A & Example B)
- [Product clarifications](../../decisions/2026-10-07-product-clarifications.md) (Stock & actual consumption rules §3–§5; unknown AA% rules §4)
- [User command catalog](../../planning/2026-10-09-user-command-catalog.md) (`INV-14`, `INV-15`)
- [Targeted integration policy](../../decisions/2026-10-11-targeted-integration-tests.md)
- User decisions recorded 2026-12-06:
  1. `INV-14` includes `Expired`, `ExpiringSoon` (default `30` days), `Open`, and `Milled` (`GrainState == "Milled"`) packages, returning pure factual age metrics (`DaysUntilBestBefore`, `DaysSinceOpened`, `DaysSinceMilled`) without invented shelf-life limits or storage-location heuristics.
  2. `INV-15` uses a three-tier matching strategy: always evaluates same-`CanonicalIngredient` packages first (auto-selecting when identical properties cover the need in one non-expired package, flagging split confirmation when multiple identical packages are needed, requiring user choice when properties differ or adjustment is needed/incomplete, separating expired packages with warnings, and calculating AA%/Extract% substitutions via `IBrewRecipeAndBatchCalculator`); evaluates active alternative `CanonicalIngredient` candidates of the same `Kind` via hierarchy (`ParentId`) and shared `CanonicalIngredientTag` tags automatically when free non-expired same-canonical stock is insufficient or when `IncludeSubstitutes == true`, and omits alternatives when `IncludeSubstitutes == false`.

## Architecture & Contracts

### 1. `IInventoryFreshnessQueries` (`INV-14`)

- **Method:** `ListFreshnessAlertsAsync(InventoryFreshnessQuery query, CancellationToken cancellationToken = default)` -> `Task<QueryResult<InventoryFreshnessPage>>`
- **Access & Date Resolution:**
  - Owner comes strictly from `IQueryAccessService.CheckAccess(cancellationToken)`.
  - If `query.AsOfDate` is omitted, reads `UserSettingsRow.TimeZone` (1 SELECT) and converts `TimeProvider.GetUtcNow()` to local `DateOnly` (falling back to UTC if missing/invalid). If `query.AsOfDate` is supplied, skips the timezone lookup.
- **Validation:**
  - `query == null` -> `InvalidRequest("query")`.
  - `Ingredients` validated via `IQueryRequestValidator.SnapshotIngredients`.
  - `ExpiringWithinDays` must be in `[0, 3650]`.
  - At least one of `IncludeExpired`, `IncludeExpiringSoon`, `IncludeOpen`, `IncludeMilled` must be `true`; otherwise `InvalidRequest("query")`.
  - `Offset` and `Limit` validated via `IQueryRequestValidator.ValidatePagination` (`Offset >= 0`, `Limit in [1, 200]`).
- **Classification & Ordering:**
  - `IsExpired`: `BestBefore != null && BestBefore < asOfDate`.
  - `IsExpiringSoon`: `BestBefore != null && BestBefore >= asOfDate && BestBefore <= cutoff` (where `cutoff` is clamped to `DateOnly.MaxValue`).
  - `IsOpen`: `PackageState == "Open"`.
  - `IsMilled`: `GrainState == "Milled"`.
  - Default scope excludes archived (`IncludeArchived = false`) and empty (`IncludeEmpty = false`, i.e. `CurrentAmount > 0`).
  - Deterministic SQL urgency ordering: `Expired` (0) -> `ExpiringSoon` (1) -> `Open` (2) -> `Milled` (3), then `BestBefore ASC` (nulls last), `OpenedOn ASC` (nulls last), `MilledOn ASC` (nulls last), `CreatedAt ASC`, `Id ASC`.
  - When `Offset >= totalRows`, skips the page query (`1` SELECT with explicit `AsOfDate`).

### 2. `IInventoryMatchingQueries` (`INV-15`)

- **Method:** `MatchPackagesAsync(InventoryPackageMatchQuery query, CancellationToken cancellationToken = default)` -> `Task<QueryResult<InventoryPackageMatchResult>>`
- **Access & Validation:**
  - `IQueryAccessService.CheckAccess(cancellationToken)`.
  - `CanonicalIngredientId != Guid.Empty`, `RequiredAmount in (0, 999999999999.999999m]` rounded to 6 decimals (`MidpointRounding.AwayFromZero`), `Unit` trimmed case-insensitively to `"g" | "ml" | "each"` (rejecting fractional `RequiredAmount` for `"each"`), `MaxSubstitutes in [0, 50]`.
  - `ReferenceProperties` validates ranges (`AlphaAcidPercent in (0, 100]`, `ExtractPercent in (0, 100]`, `MoisturePercent in [0, 100]`, `ColorEbc in [0, 999999999999.999999m]`, `ConcentrationPercent in (0, 100]`, `DensityGPerMl in (0, 999999999999.999999m]`, `BoilTime >= 0`, `BatchVolumeMl > 0`, `BoilGravitySg in [0.980, 1.250]`) and enforces basis presence whenever `ExtractPercent` or `ConcentrationPercent` is specified.
  - Missing `CanonicalIngredient` -> `QueryFailureKind.NotFound("CanonicalIngredientId")`.
- **Same-Canonical Matching & Ranking:**
  - Non-expired usable packages ranked per Clarification §3 & §5: `Open` first -> `BestBefore != null` -> `BestBefore ASC` -> `OpenedOn != null` -> `OpenedOn ASC` -> `CreatedAt ASC` -> `Id ASC`.
  - Expired packages (`BestBefore < asOfDate`) are never auto-selected; returned separately in `ExpiredSameCanonicalPackages` (`BestBefore DESC, Id ASC`) with a warning.
  - Active reservation accounting (`Status == "Active"`, `RequiredUnit == unit`, `ReservedAmount > 0`): computes per-package `PackagePinnedReservedAmount`, pool `AvailableWithoutReservationImpact`, and `WouldAffectOtherReservations`.
  - Delegates hop (`Kind == "Hop"`, `Unit == "g"`) and fermentable (`Kind is "Malt" or "Adjunct"`, `Unit == "g"`) quantity recalculations to `IBrewRecipeAndBatchCalculator` (`SubstituteHop`, `SubstituteFermentable`) without fabricating missing AA% or extract%.
  - Determines `InventoryMatchSelectionOutcome`: `NoUsableStock`, `InsufficientPhysicalStock`, `ChoiceRequired`, `SplitConfirmationRequired`, or `AutoSelected`.
- **Alternative Canonical Substitutes:**
  - Evaluated when `IncludeSubstitutes == true`, or when `IncludeSubstitutes is null` and (`SameCanonicalFreeUsableAmount < RequiredAmount` or outcome is `NoUsableStock` or `InsufficientPhysicalStock`), provided `MaxSubstitutes > 0`.
  - Considers active (`IsActive == true`) canonicals of the same `Kind` with non-expired, non-archived, `CurrentAmount > 0`, unit-matched packages, connected via hierarchy (`HierarchyDescendant`, `HierarchySibling`, `HierarchyParent`) or shared tags (`SharedTags`).
  - Ranked by `(matchTier ASC, sharedTagCount DESC, coversFreely DESC, freeUsableAmount DESC, canonicalName ASC, canonicalId ASC)` and truncated to `MaxSubstitutes`.
