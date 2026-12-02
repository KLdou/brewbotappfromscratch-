# Standalone Inventory Receipt Discovery & Design Proposal (`APP-INV-RECEIPT-01-DESIGN`)

**Task:** `APP-INV-RECEIPT-01-DESIGN` on `feat/application` at `ddecf9a9f4c9a63ef383df1454035b5f8a3c88d3`
**Plan:** [2026-12-02-inventory-receipt-discovery.md](file:///d:/Projects/brewbotappfromscratch/docs/superpowers/plans/2026-12-02-inventory-receipt-discovery.md)
**Executor:** Antigravity (Gemini) — read-only discovery & design report (no source, fixture, schema, build, test, or database operations performed).

---

## 1. Confirmed Existing Contracts vs. Draft Proposals

### Confirmed Existing Facts (Observed in Repository)

- **Requirements & Intent (`INV-06`):**
  - [ai_first_homebrewing_architecture_spec.md](file:///d:/Projects/brewbotappfromscratch/docs/requirements/ai_first_homebrewing_architecture_spec.md) (§4 units, §6–§8 canonical vs concrete properties, §10–§11 `InventoryItem` & `InventoryTransaction`, §80–§81 idempotency & atomic transactions, §89 invariants 5–7, 10–11, 14–15) mandates that standalone inventory receipts do not require a recipe, plan, brew session, or store purchase, retain `OriginalName` and nullable `CanonicalIngredientId`, store canonical units (`g`, `ml`, `each`), record auditable positive deltas, and deduplicate retries.
  - [2026-10-07-fresh-start.md](file:///d:/Projects/brewbotappfromscratch/docs/decisions/2026-10-07-fresh-start.md) and [2026-10-07-product-clarifications.md](file:///d:/Projects/brewbotappfromscratch/docs/decisions/2026-10-07-product-clarifications.md) confirm standalone stock changes, unmapped packages (`CanonicalIngredientId = null`), explicit confirmation only when domain rules require it (unambiguous additive receipts do not need extra confirmation), and 5 operation tables (`domain_operation`, `operation_expectation`, `operation_stock_line`, `operation_plan_impact`, `domain_audit`).
  - [2026-10-09-user-command-catalog.md](file:///d:/Projects/brewbotappfromscratch/docs/planning/2026-10-09-user-command-catalog.md) (`INV-06`, draft catalog) defines the first-release scenario: `"Купил 1 кг Pilsner"`, with optional unknown Canonical.
- **Committed Schema & EF Configurations (Implemented, Migration `20261007192548_InitialFullSchema`):**
  - [05-inventory.md](file:///d:/Projects/brewbotappfromscratch/docs/architecture/schema/modules/05-inventory.md) / [InventoryItemRow.cs](file:///d:/Projects/brewbotappfromscratch/server/src/BrewBotApp.Infrastructure/Persistence/Models/Inventory/InventoryItemRow.cs) / [InventoryItemConfiguration.cs](file:///d:/Projects/brewbotappfromscratch/server/src/BrewBotApp.Infrastructure/Persistence/Configurations/Inventory/InventoryItemConfiguration.cs):
    - `brew.inventory_item`: `id`, `user_id` (FK -> `app_user`), `canonical_ingredient_id` (nullable FK -> `canonical_ingredient`), `original_name` (`btrim <> ''`), `initial_amount` (`numeric(18,6) > 0`), `initial_unit` (`'g' | 'ml' | 'each'`), `current_amount` (`numeric(18,6) >= 0`), `ingredient_kind` (nullable `'Malt' | 'Hop' | 'Yeast' | 'WaterAddition' | 'Adjunct' | 'FiningOrProcessingAid' | 'Other'`), concrete properties (`manufacturer_name`, `country_of_origin`, `form`, `crop_year >= 1900`, `alpha_acid_percent`, `color_ebc`, `extract_percent` + `extract_basis`, `moisture_percent`, `concentration_percent` + `concentration_basis`, `density_g_per_ml > 0`, `grain_state`), `package_state` (`'Sealed' | 'Open' | 'Unknown'`, default `'Unknown'`), `purchased_on`, `opened_on` (`opened_on IS NULL OR package_state = 'Open'`), `best_before`, `milled_on`, `storage_location`, `shopping_list_item_id` (nullable), `current_valuation_id` (nullable circular FK -> `inventory_valuation(user_id, inventory_item_id, id)`), `notes`, `created_at`, `updated_at`, `concurrency_version >= 1`, `archived_at`.
    - `each` constraint: `initial_unit <> 'each' OR (initial_amount = trunc(initial_amount) AND current_amount = trunc(current_amount))`.
  - [InventoryTransactionRow.cs](file:///d:/Projects/brewbotappfromscratch/server/src/BrewBotApp.Infrastructure/Persistence/Models/Inventory/InventoryTransactionRow.cs) / [InventoryTransactionConfiguration.cs](file:///d:/Projects/brewbotappfromscratch/server/src/BrewBotApp.Infrastructure/Persistence/Configurations/Inventory/InventoryTransactionConfiguration.cs):
    - `brew.inventory_transaction`: `id`, `user_id`, `inventory_item_id`, `operation_id`, `line_number >= 0`, `kind` (`'Receipt' | 'Purchase' | 'BrewUsage' | 'ManualAdjustment' | 'Waste' | 'Correction' | 'Return' | 'Other'`), `amount_delta` (`numeric(18,6) <> 0`), `correction_of_id` (nullable), `occurred_at` (nullable `timestamptz`), `reason` (`btrim <> ''`), `created_at`.
    - Unique index `uq_inventory_transaction_operation_line` on `(user_id, operation_id, line_number)` and history index `ix_inventory_transaction_history` on `(user_id, inventory_item_id, created_at DESC, id)`.
  - [InventoryValuationRow.cs](file:///d:/Projects/brewbotappfromscratch/server/src/BrewBotApp.Infrastructure/Persistence/Models/Inventory/InventoryValuationRow.cs) / [InventoryValuationConfiguration.cs](file:///d:/Projects/brewbotappfromscratch/server/src/BrewBotApp.Infrastructure/Persistence/Configurations/Inventory/InventoryValuationConfiguration.cs): optional valuation row (`price >= 0`, `currency ~ '^[A-Z]{3}$'`, `basis_amount > 0`, `basis_unit IN ('g', 'ml', 'each')`, `source` non-blank, `operation_id`).
  - [01-identity.md](file:///d:/Projects/brewbotappfromscratch/docs/architecture/schema/modules/01-identity.md) / [DomainOperationRow.cs](file:///d:/Projects/brewbotappfromscratch/server/src/BrewBotApp.Infrastructure/Persistence/Models/Identity/DomainOperationRow.cs) / [DomainOperationConfiguration.cs](file:///d:/Projects/brewbotappfromscratch/server/src/BrewBotApp.Infrastructure/Persistence/Configurations/Identity/DomainOperationConfiguration.cs) / [DomainAuditRow.cs](file:///d:/Projects/brewbotappfromscratch/server/src/BrewBotApp.Infrastructure/Persistence/Models/Identity/DomainAuditRow.cs):
    - `brew.domain_operation`: unique `(user_id, idempotency_key)` (`uq_domain_operation_idempotency`), `request_hash` (`^[0-9a-f]{64}$`), `status` (`'Prepared' | 'AwaitingConfirmation' | 'Committed' | 'Rejected' | 'Expired'`), `(status = 'Committed') = (committed_at IS NOT NULL)`, confirmation fields all null when no confirmation is required (`ck_domain_operation_confirmation_evidence`).
    - `brew.domain_audit`: `id`, `user_id`, `operation_id`, `entity_kind`, `entity_id`, `action`, `details` (nullable `jsonb`).
- **Existing Application & Persistence Primitives:**
  - Actor & access: [IApplicationActorContext.cs](file:///d:/Projects/brewbotappfromscratch/server/src/BrewBotApp.Application/Common/Identity/IApplicationActorContext.cs), [IQueryAccessService.cs](file:///d:/Projects/brewbotappfromscratch/server/src/BrewBotApp.Application/Common/Identity/IQueryAccessService.cs), [2026-10-13-basic-read-access.md](file:///d:/Projects/brewbotappfromscratch/docs/decisions/2026-10-13-basic-read-access.md).
  - Read contracts & projections: [IInventoryRepository.cs](file:///d:/Projects/brewbotappfromscratch/server/src/BrewBotApp.Application/Inventory/IInventoryRepository.cs), [InventoryRepository.cs](file:///d:/Projects/brewbotappfromscratch/server/src/BrewBotApp.Infrastructure/Repositories/InventoryRepository.cs), [InventoryPredicateBuilder.cs](file:///d:/Projects/brewbotappfromscratch/server/src/BrewBotApp.Infrastructure/Repositories/InventoryPredicateBuilder.cs), [InventoryPackageDetails.cs](file:///d:/Projects/brewbotappfromscratch/server/src/BrewBotApp.Application/Inventory/Models/Results/InventoryPackageDetails.cs), [InventoryPackageSummary.cs](file:///d:/Projects/brewbotappfromscratch/server/src/BrewBotApp.Application/Inventory/Models/Results/InventoryPackageSummary.cs), [IngredientIdentity.cs](file:///d:/Projects/brewbotappfromscratch/server/src/BrewBotApp.Application/Common/Models/Ingredients/IngredientIdentity.cs), and [CanonicalIngredientQueries.cs](file:///d:/Projects/brewbotappfromscratch/server/src/BrewBotApp.Application/Canonical/Queries/CanonicalIngredientQueries.cs).
  - Unit of Work & DbContext: [IUnitOfWork.cs](file:///d:/Projects/brewbotappfromscratch/server/src/BrewBotApp.Application/Persistence/IUnitOfWork.cs), [EfUnitOfWork.cs](file:///d:/Projects/brewbotappfromscratch/server/src/BrewBotApp.Infrastructure/Persistence/EfUnitOfWork.cs), [BrewBotDbContext.cs](file:///d:/Projects/brewbotappfromscratch/server/src/BrewBotApp.Infrastructure/Persistence/BrewBotDbContext.cs), [CommitOutcomeUnknownException.cs](file:///d:/Projects/brewbotappfromscratch/server/src/BrewBotApp.Application/Persistence/CommitOutcomeUnknownException.cs).
  - Unit conversion: [IUnitConversionCalculator.cs](file:///d:/Projects/brewbotappfromscratch/server/src/BrewBotApp.BrewingCalculations/Units/IUnitConversionCalculator.cs), [UnitConversionCalculator.cs](file:///d:/Projects/brewbotappfromscratch/server/src/BrewBotApp.BrewingCalculations/Units/UnitConversionCalculator.cs).
  - UI & Read Model Constraints: [2026-10-07-reuse-existing-ui.md](file:///d:/Projects/brewbotappfromscratch/docs/decisions/2026-10-07-reuse-existing-ui.md), [2026-10-07-ui-read-models.md](file:///d:/Projects/brewbotappfromscratch/docs/architecture/2026-10-07-ui-read-models.md) (viewer remains read-only; inventory list/detail/history read projections reflect `OriginalName`, optional `CanonicalIngredientId`, `InitialAmount`/`CurrentAmount` + canonical `Unit`, dates, storage, and known/unknown properties).

### Draft Proposals (Require Codex Review & Approval)

Sections 2–4 below are design proposals for `APP-INV-RECEIPT-01`, with explicit open product/design choices flagged in Section 2.5.

---

## 2. Proposed Application Command Contract (`INV-06`)

### 2.1 Interfaces & Signatures

Follow [Inventory/README.md](file:///d:/Projects/brewbotappfromscratch/server/src/BrewBotApp.Application/Inventory/README.md) conventions: place command models in `Models/Commands/` and `Models/Results/`, behavioral handler in `Receipts/`, and write repository boundary in `Inventory/`.

```csharp
// BrewBotApp.Application.Inventory.Receipts.IInventoryReceiptCommands
public interface IInventoryReceiptCommands
{
    Task<CommandResult<RecordInventoryReceiptResult>> RecordReceiptAsync(
        RecordInventoryReceiptCommand command,
        CancellationToken cancellationToken = default
    );
}

// BrewBotApp.Application.Inventory.IInventoryReceiptRepository
public interface IInventoryReceiptRepository
{
    Task<CommandResult<RecordInventoryReceiptResult>> RecordReceiptAsync(
        Guid ownerId,
        PreparedInventoryReceipt receipt,
        CancellationToken cancellationToken = default
    );
}
```

### 2.2 Minimum Request & Optional Fields

```csharp
// BrewBotApp.Application.Inventory.Models.Commands.RecordInventoryReceiptCommand
public sealed record RecordInventoryReceiptCommand(
    string IdempotencyKey,
    string OriginalName,
    decimal Amount,
    string Unit,
    Guid? CanonicalIngredientId = null,
    string? IngredientKind = null,
    string PackageState = "Unknown",
    string? ManufacturerName = null,
    string? CountryOfOrigin = null,
    string? Form = null,
    int? CropYear = null,
    decimal? AlphaAcidPercent = null,
    decimal? ColorEbc = null,
    decimal? ExtractPercent = null,
    string? ExtractBasis = null,
    decimal? MoisturePercent = null,
    decimal? ConcentrationPercent = null,
    string? ConcentrationBasis = null,
    decimal? DensityGPerMl = null,
    string? GrainState = null,
    DateOnly? PurchasedOn = null,
    DateOnly? OpenedOn = null,
    DateOnly? BestBefore = null,
    DateOnly? MilledOn = null,
    string? StorageLocation = null,
    string? Notes = null,
    DateTimeOffset? OccurredAt = null,
    string? Reason = null,
    Guid? SourceMessageId = null
);
```

- **Minimum inputs for `"Купил 1 кг Pilsner"`:**
  - `IdempotencyKey` (server/adapter-generated, never invented by LLM)
  - `OriginalName = "Pilsner"` (retained verbatim after trim)
  - `Amount = 1m`, `Unit = "kg"` (normalized to `1000m`, `"g"`)
  - `CanonicalIngredientId = <Pilsner-Guid>` (resolved beforehand via `canonical_search_ingredients`), OR `null` when Canonical is unknown (preserving `OriginalName` and optional `IngredientKind`)
  - Optional `PurchasedOn` / `Reason` / concrete lot properties (`AlphaAcidPercent`, `GrainState`, `BestBefore`, etc.).
- **No `UserId` argument:** Trusted `ownerId` comes solely from `IApplicationActorContext` via `IQueryAccessService.CheckAccess(cancellationToken)` (or an equivalent shared `ICommandAccessService`).
- **Excluded from `INV-06`:** `ShoppingListItemId` (always `null`; store/shopping-list purchases are `SHP-06` / later Phase 5), `InventoryReservation` / `ReservationEvent` mutations, and `InventoryValuation` (see Section 2.5 on whether optional `Valuation` is deferred or included).

### 2.3 Typed Quantity & Allowed Unit Conversion

Persist canonical base units only (`'g'`, `'ml'`, `'each'`) in `inventory_item.initial_amount`, `inventory_item.initial_unit`, `inventory_item.current_amount`, and `inventory_transaction.amount_delta` (`numeric(18,6)`):

| Input Unit Token (case-insensitive trim) | Canonical Unit | Conversion Factor | Constraints |
| --- | --- | --- | --- |
| `g` | `g` | `× 1m` | `Amount > 0`; rounded to 6 decimal places; converted amount `> 0` |
| `kg` | `g` | `× 1000m` | `Amount > 0`; e.g., `1 kg -> 1000 g` |
| `oz` | `g` | `× 28.349523125m` | Exact 1959 yard/pound factor (`UnitConversionCalculator.cs:18`), rounded to 6 decimals (`28.349523 g`) |
| `lb` | `g` | `× 453.59237m` | Exact factor (`UnitConversionCalculator.cs:17`), rounded to 6 decimals (`453.592370 g`) |
| `ml` | `ml` | `× 1m` | `Amount > 0`; rounded to 6 decimals |
| `l` (or `L`) | `ml` | `× 1000m` | `Amount > 0` |
| `fl_oz`, `us_fl_oz` | `ml` | `× 29.5735295625m` | Exact NIST factor (`UnitConversionCalculator.cs:15`), rounded to 6 decimals |
| `qt`, `us_qt` | `ml` | `× 946.352946m` | Exact NIST factor (`UnitConversionCalculator.cs:14`), rounded to 6 decimals |
| `gal`, `us_gal` | `ml` | `× 3785.411784m` | Exact NIST factor (`UnitConversionCalculator.cs:13`), rounded to 6 decimals |
| `each` | `each` | `× 1m` | `Amount > 0` and must be an exact whole integer (`Amount == decimal.Truncate(Amount)`) per `ck_inventory_item_initial_count` |

- **Precision note (existing gap):** `UnitConversionCalculator` currently rounds `ConvertMass`/`ConvertVolume` outputs to 2 decimal places (`UnitConversionCalculator.cs:220,311`) and has no `each` unit. The receipt slice should convert at `numeric(18,6)` precision (rounding to 6 decimal places) rather than 2 decimal places, without breaking `BrewingCalculations`'s existing 2-decimal public outputs.
- **No implicit mass ↔ volume conversion:** `DensityGPerMl` is stored as a nullable property if provided; mass inputs always yield `'g'`, volume inputs `'ml'`, count inputs `'each'`.

### 2.4 Success Shape, Validation Precedence & Failure/Confirmation Cases

- **Proposed `CommandResult<T>` / `CommandFailureKind`:** Currently only `QueryFailureKind` exists (`QueryFailureKind.cs`: `AuthenticationRequired`, `PermissionDenied`, `InvalidRequest`, `InvalidData`, `NotFound`). A reusable `CommandResult<T>` (`BrewBotApp.Application.Common.Commands`) needs:
  - `AuthenticationRequired` (`UserId == Guid.Empty`, no field)
  - `PermissionDenied` (reserved for future viewer/channel write-restriction enforcement)
  - `InvalidRequest` (with exact `Field`)
  - `NotFound` (e.g., non-existent `CanonicalIngredientId` or `SourceMessageId`)
  - `Conflict` (with `Field = "IdempotencyKey"` on `RequestHash` mismatch or pending/non-committed operation collision)
- **Success DTO (`RecordInventoryReceiptResult`):**
  - `Guid OperationId`
  - `Guid InventoryItemId`
  - `Guid TransactionId`
  - `bool WasReplayed` (`false` on fresh commit; `true` on idempotent replay)
  - `InventoryPackageDetails Package` (reuses existing [InventoryPackageDetails](file:///d:/Projects/brewbotappfromscratch/server/src/BrewBotApp.Application/Inventory/Models/Results/InventoryPackageDetails.cs) with `InitialAmount`, `CurrentAmount`, `Unit`, `OriginalName`, `Ingredient`, `CanonicalName`, `PackageState`, `ConcurrencyVersion = 1`, `CreatedAt`, `UpdatedAt`, and all typed optional properties)
  - `string TransactionKind` (`"Receipt"`), `decimal TransactionDelta` (`+InitialAmount`), `string TransactionReason`, `DateTimeOffset? OccurredAt`.
- **Application Validation Precedence (0 SQL on failure):**
  1. `cancellationToken.ThrowIfCancellationRequested()` -> `OperationCanceledException`.
  2. `accessService.CheckAccess(cancellationToken)` -> `AuthenticationRequired`.
  3. `command is null` -> `InvalidRequest("command")`.
  4. `IdempotencyKey`: blank/whitespace -> `InvalidRequest("IdempotencyKey")`.
  5. `OriginalName`: blank/whitespace -> `InvalidRequest("OriginalName")` (trimmed value saved).
  6. `Amount` & `Unit`: `Amount <= 0` -> `InvalidRequest("Amount")`; blank/unknown `Unit` -> `InvalidRequest("Unit")`; non-integer `Amount` for `each` or converted amount `<= 0` -> `InvalidRequest("Amount")`.
  7. `CanonicalIngredientId == Guid.Empty` -> `InvalidRequest("CanonicalIngredientId")`.
  8. `IngredientKind`: if non-null, trim/validate against `["Malt", "Hop", "Yeast", "WaterAddition", "Adjunct", "FiningOrProcessingAid", "Other"]` (matching `IngredientSelectionValidation.cs`) -> `InvalidRequest("IngredientKind")`.
  9. `PackageState` (`"Sealed" | "Open" | "Unknown"`) -> `InvalidRequest("PackageState")`; `OpenedOn != null && PackageState != "Open"` -> `InvalidRequest("OpenedOn")` (enforcing `ck_inventory_item_open_date`).
  10. Optional concrete properties & text trimming: blank non-null `ManufacturerName`/`CountryOfOrigin`/`Form`/`StorageLocation`/`Notes` -> normalize whitespace-only to `null` or reject (choose consistently; see Section 2.5); `CropYear < 1900` -> `InvalidRequest("CropYear")`; `AlphaAcidPercent`/`ExtractPercent`/`MoisturePercent`/`ConcentrationPercent` outside `0..100` -> `InvalidRequest(<field>)`; `ColorEbc < 0` -> `InvalidRequest("ColorEbc")`; `DensityGPerMl <= 0` -> `InvalidRequest("DensityGPerMl")`; `ExtractPercent != null && ExtractBasis == null` -> `InvalidRequest("ExtractBasis")`; `ConcentrationPercent != null && ConcentrationBasis == null` -> `InvalidRequest("ConcentrationBasis")`; invalid `ExtractBasis` / `ConcentrationBasis` / `GrainState` -> `InvalidRequest(<field>)`; `SourceMessageId == Guid.Empty` -> `InvalidRequest("SourceMessageId")`.
- **Confirmation & Unknown-Canonical Semantics:**
  - **No extra confirmation for standalone receipt:** Adding a new package does not spend stock, alter existing packages, or affect reservations, so `RecordReceiptAsync` commits directly (`domain_operation.status = 'Committed'`, confirmation columns `NULL`), consistent with `2026-10-07-product-clarifications.md` and `ck_domain_operation_confirmation_evidence`.
  - **Unknown vs. Invalid vs. Ambiguous Canonical:**
    - *Unknown* (`CanonicalIngredientId == null`): Valid and committed with `OriginalName` preserved and `CanonicalIngredientId = null`. Visible in existing read projections (`inventory_get_common` with `IsUnmapped = true`, `inventory_get_detailed` with `InventoryItemId != null`, `inventory_list_packages` with `CanonicalName = null`).
    - *Invalid* (`CanonicalIngredientId == Guid.Empty` or unknown/missing UUID in `canonical_ingredient`): Rejected (`InvalidRequest` or `NotFound`); never silently coerced to `null`.
    - *Ambiguous* (e.g., `"Pilsner"` returning `MatchStatus == Ambiguous` from `canonical_search_ingredients`): Handled **upstream** before calling `RecordReceiptAsync`. The write command takes only an exact `Guid? CanonicalIngredientId` and never resolves or guesses by name.

### 2.5 Unresolved Product / Design Questions for Codex

1. **Mapped `IngredientKind` default vs. override (`InventoryPredicateBuilder` gap):** [InventoryPredicateBuilder.BuildPackageIngredientBranch](file:///d:/Projects/brewbotappfromscratch/server/src/BrewBotApp.Infrastructure/Repositories/InventoryPredicateBuilder.cs#L254-L263) filters `inventory_list_packages` by `InventoryItemRow.IngredientKind` rather than `CanonicalIngredient.Kind`. Decide whether `RecordReceiptAsync` auto-populates `inventory_item.ingredient_kind = canonical.Kind` when `CanonicalIngredientId != null` and `command.IngredientKind == null` (recommended so `inventory_list_packages` finds the package by kind), and whether a caller-supplied `IngredientKind != canonical.Kind` is allowed (`packages-reservations.md:45` acknowledges stored kind may differ) or rejected.
2. **Inactive `CanonicalIngredient` (`IsActive == false`) on new receipts:** Should `RecordReceiptAsync` reject an inactive `CanonicalIngredientId` (`InvalidRequest` / `NotFound`) while existing reads continue showing already-owned packages?
3. **Transaction `Kind` (`'Receipt'` vs. `'Purchase'`):** Both are allowed by `ck_inventory_transaction_value_kind`. Decide whether standalone `INV-06` always writes `'Receipt'` (reserving `'Purchase'` for `SHP-06` store purchases) or uses `'Purchase'` when `PurchasedOn != null`.
4. **Optional `InventoryValuation` in slice 1 vs. deferred:** `InventoryValuationRow` (`price`, `currency`, `basis_amount`, `basis_unit`, `source`) is already in the schema. Decide whether slice 1 excludes price/valuation (pure quantity receipt) or includes optional `ReceiptValuationInput`.
5. **Whitespace-only optional strings & `Reason` default:** Decide whether whitespace-only `Notes` / `StorageLocation` / `ManufacturerName` / `Form` / `CountryOfOrigin` normalize to `null` or fail `InvalidRequest`, and the exact server default for `inventory_transaction.reason` when omitted (e.g., `"Standalone inventory receipt"`).
6. **`Viewer` write-blocking boundary:** `IApplicationActorContext` (`IApplicationActorContext.cs`) currently holds only `Guid UserId` (`api_session.permission = 'Viewer'` is enforced at transport/API level later). Confirm no permission flag is added to `IApplicationActorContext` in this Application slice.

---

## 3. Atomic Persistence, Idempotency, Concurrency & Schema Gaps

### 3.1 Exact Rows & Order Within One ACID Transaction

Using `IUnitOfWork` (`EfUnitOfWork`), all rows for a new receipt commit atomically in one `READ COMMITTED` database transaction:

1. **`brew.domain_operation` (`DomainOperationRow`):**
   - `id = Guid.NewGuid()`, `user_id = ownerId`, `kind = "RecordInventoryReceipt"`, `idempotency_key = command.IdempotencyKey.Trim()`, `request_hash = SHA256(canonical request fields)` (64 lowercase hex), `status = "Committed"`, `source_message_id = command.SourceMessageId`, `committed_at = nowUtc`, `created_at = nowUtc`, `updated_at = nowUtc`, `concurrency_version = 1`; all target/candidate/expiry/confirmation/error fields `null`.
2. **`brew.inventory_item` (`InventoryItemRow`):**
   - `id = Guid.NewGuid()`, `user_id = ownerId`, `canonical_ingredient_id = command.CanonicalIngredientId`, `original_name = trimmedOriginalName`, `initial_amount = canonicalAmount`, `initial_unit = canonicalUnit`, `current_amount = canonicalAmount`, `ingredient_kind = resolvedKind`, `package_state = normalizedPackageState`, optional typed properties/dates/storage/notes, `shopping_list_item_id = null`, `current_valuation_id = null`, `created_at = nowUtc`, `updated_at = nowUtc`, `concurrency_version = 1`, `archived_at = null`.
3. **`brew.inventory_transaction` (`InventoryTransactionRow`):**
   - `id = Guid.NewGuid()`, `user_id = ownerId`, `inventory_item_id = item.Id`, `operation_id = operation.Id`, `line_number = 0`, `kind = "Receipt"`, `amount_delta = canonicalAmount` (`> 0`), `correction_of_id = null`, `occurred_at = command.OccurredAt`, `reason = resolvedReason`, `created_at = nowUtc`.
4. **`brew.domain_audit` (`DomainAuditRow`):**
   - `id = Guid.NewGuid()`, `user_id = ownerId`, `operation_id = operation.Id`, `entity_kind = "InventoryItem"`, `entity_id = item.Id`, `action = "InventoryReceiptRecorded"`, `details = null`, `created_at = nowUtc`.

*(If optional `InventoryValuationRow` is enabled later, flush `inventory_item` + `inventory_valuation` first, then set `inventory_item.CurrentValuationId = valuation.Id` and flush again, matching the circular-FK sequence proven in [InventoryRoundTripTests.cs](file:///d:/Projects/brewbotappfromscratch/server/tests/BrewBotApp.RoundTrip.IntegrationTests/Modules/InventoryRoundTripTests.cs#L40-L54).)*

**Tables untouched (no changes required for standalone `INV-06`):** `inventory_reservation`, `reservation_event`, `inventory_mapping_event`, `shopping_list`, `shopping_list_item`, `operation_expectation` (creating a new root has no prior `expected_version`), `operation_stock_line` (no `AwaitingConfirmation` preview unless Codex opts to record committed stock-line metadata too), `operation_plan_impact`, `brew_plan*`, `brew_session*`.

### 3.2 Consistency Under Retry, Replay, Conflict, Concurrency & Failure

- **Balance / Ledger Invariant:** `inventory_item.initial_amount == inventory_item.current_amount == inventory_transaction.amount_delta > 0`, and `domain_operation.status == 'Committed'` commits in the same transaction. No partial `InventoryItem` without its initial `InventoryTransaction` or vice versa is ever visible to concurrent readers.
- **Deterministic `RequestHash`:** Canonical SHA-256 over `ownerId`, normalized `OriginalName`, canonical `Amount`/`Unit`, `CanonicalIngredientId`, `IngredientKind`, `PackageState`, all optional properties/dates/notes, `OccurredAt`, `Reason`, and `SourceMessageId` (excluding `IdempotencyKey` itself and excluding wall-clock `nowUtc`), serialized deterministically (invariant culture, exact decimal representation, fixed field order).
- **Same-Key / Same-Request Replay:**
  - Look up `domain_operation` by `(user_id, idempotency_key)` (`uq_domain_operation_idempotency`).
  - If found with `status == "Committed"` and `request_hash == computedHash`: join/load the existing `InventoryTransactionRow` via `(user_id, operation_id, line_number = 0)` (`uq_inventory_transaction_operation_line`) -> exact `InventoryItemRow` (and `CanonicalIngredientRow` if mapped) -> return `RecordInventoryReceiptResult` with `WasReplayed = true` and the original IDs. Zero duplicate packages or ledger rows.
- **Same-Key / Different-Request Conflict:**
  - If existing `domain_operation.request_hash != computedHash` (or `status != "Committed"`): return `CommandFailureKind.Conflict` (`Field = "IdempotencyKey"`) without modifying any rows.
- **Concurrent Same-Key Race & `EfUnitOfWork` Poisoning Behavior (Critical Finding):**
  - In [EfUnitOfWork.cs](file:///d:/Projects/brewbotappfromscratch/server/src/BrewBotApp.Infrastructure/Persistence/EfUnitOfWork.cs#L212-L328), `ExecuteAsync` is one-shot and **any `FlushAsync` failure (`DbUpdateException` on `23505` `uq_domain_operation_idempotency`) sets `this.poisoned = true` and rolls back**, causing `ThrowIfUnavailable()` (`EfUnitOfWork.cs:677-690`) to throw `ObjectDisposedException` / `InvalidOperationException` on any subsequent query in the same `IUnitOfWork`.
  - **Recommended Mitigation:** Inside the PostgreSQL write transaction, acquire a transaction-scoped advisory lock `pg_advisory_xact_lock(hashtext(ownerId || ':' || idempotencyKey))` (or 64-bit SHA-256 key pair `pg_advisory_xact_lock(int4, int4)`) **before** checking `domain_operation` (consistent with `2026-10-07-database-design.md:370-372`). Concurrent calls with the same `(UserId, IdempotencyKey)` serialize cleanly: the first inserts and commits; the second acquires the lock after commit, reads the committed `DomainOperationRow`, and returns the replay result (or conflict) **without triggering `23505` or poisoning `EfUnitOfWork`**. Retain `23505` mapping (`uq_domain_operation_idempotency`) as a defensive fallback via a fresh read scope or `Conflict` surface.
- **Cancellation & `CommitOutcomeUnknownException`:**
  - Pre-commit cancellation or DB/validation error triggers `EfUnitOfWork` rollback (0 rows persisted).
  - If `CommitAsync` fails ambiguously, `EfUnitOfWork` throws [CommitOutcomeUnknownException.cs](file:///d:/Projects/brewbotappfromscratch/server/src/BrewBotApp.Application/Persistence/CommitOutcomeUnknownException.cs). The command propagates it (never auto-retrying inside the handler); a subsequent explicit client/transport retry with the same `IdempotencyKey` and `RequestHash` safely recovers via the replay path if the commit had succeeded, or commits once if it had rolled back.

### 3.3 Concrete Codebase Gaps (with Source References)

1. **No Application `CommandResult` / `CommandFailureKind` abstraction:** Only [QueryFailureKind.cs](file:///d:/Projects/brewbotappfromscratch/server/src/BrewBotApp.Application/Common/Queries/QueryFailureKind.cs) exists; write commands need `Conflict` (and `CommandResult<T>` / `CommandError`).
2. **`EfUnitOfWork` poisoning on `23505`:** [EfUnitOfWork.cs](file:///d:/Projects/brewbotappfromscratch/server/src/BrewBotApp.Infrastructure/Persistence/EfUnitOfWork.cs#L212-L328) cannot perform a post-`DbUpdateException` replay query on the same instance, motivating `pg_advisory_xact_lock` serialization or a separate read scope.
3. **`UnitConversionCalculator` precision & missing `each`:** [UnitConversionCalculator.cs](file:///d:/Projects/brewbotappfromscratch/server/src/BrewBotApp.BrewingCalculations/Units/UnitConversionCalculator.cs#L220-L315) rounds `g` and `ml` to 2 decimals instead of `numeric(18,6)` and does not support `each`.
4. **`InventoryPredicateBuilder` package-kind filter mismatch:** [InventoryPredicateBuilder.cs](file:///d:/Projects/brewbotappfromscratch/server/src/BrewBotApp.Infrastructure/Repositories/InventoryPredicateBuilder.cs#L254-L263) checks `InventoryItemRow.IngredientKind` directly on `inventory_list_packages` (unlike `BuildBalanceIngredientBranch` at lines 196–202 which falls back to `CanonicalIngredient.Kind`), making `IngredientKind` population on mapped receipts consequential.
5. **No `CanonicalIngredient` lookup-by-ID repository helper:** [CanonicalIngredientSearchRepository.cs](file:///d:/Projects/brewbotappfromscratch/server/src/BrewBotApp.Infrastructure/Repositories/CanonicalIngredientSearchRepository.cs) only supports text/filter search (`CountMatchesAsync` / `ListMatchesAsync`).
6. **Schema check:** No schema migration is needed! `uq_domain_operation_idempotency`, `uq_inventory_transaction_operation_line` (leading prefix `(user_id, operation_id)` supports replay lookup), `fk_inventory_item_canonical_ingredient_id`, and all `CHECK` constraints already exist and were verified in `20261007192548_InitialFullSchema`.

---

## 4. Proposed Implementation Scope & Verification Plan

### 4.1 Proposed Bounded Write Scope (`APP-INV-RECEIPT-01`)

- **Application (`server/src/BrewBotApp.Application/`):**
  - `Common/Commands/CommandFailureKind.cs`, `CommandError.cs`, `CommandResult.cs`
  - `Inventory/IInventoryReceiptRepository.cs`
  - `Inventory/Models/Commands/RecordInventoryReceiptCommand.cs` (plus `PreparedInventoryReceipt.cs` internal/repository handoff model if separated)
  - `Inventory/Models/Results/RecordInventoryReceiptResult.cs`
  - `Inventory/Receipts/IInventoryReceiptCommands.cs`, `InventoryReceiptCommands.cs`, and `InventoryUnitConverter.cs` (internal exact 6-decimal converter for `g`/`kg`/`oz`/`lb`/`ml`/`L`/`fl_oz`/`qt`/`gal`/`each`)
- **Infrastructure (`server/src/BrewBotApp.Infrastructure/`):**
  - `Repositories/InventoryReceiptRepository.cs`
  - `DependencyInjection.cs` (scoped registrations for `IInventoryReceiptCommands` and `IInventoryReceiptRepository`)
- **Tests:**
  - `server/tests/BrewBotApp.Application.Tests/Inventory/InventoryReceiptCommandsTests.cs`
  - `server/tests/BrewBotApp.Infrastructure.Tests/InventoryReceiptRepositoryTests.cs`
  - `server/tests/BrewBotApp.Infrastructure.Tests/InventoryReceiptRegistrationTests.cs`
  - `server/tests/BrewBotApp.Postgres.IntegrationTests/Commands/InventoryReceiptDatabaseTests.cs` (owned disposable DB via `OwnedPersistenceFixture`; executed only when explicitly authorized)
- **Tool Catalog & Report:**
  - `docs/agent-tools/inventory/receipt.md` (`inventory_record_receipt`, future card) and `docs/agent-tools/README.md`
  - `docs/superpowers/reports/<date>-inventory-receipt-antigravity.md`

### 4.2 Expected Behavioral RED Cases (Before Implementation)

- **`Application.Tests` (`InventoryReceiptCommandsTests`):**
  - Cancellation precedes auth and validation; unauthenticated `Guid.Empty` returns `AuthenticationRequired` with 0 repo calls.
  - Validation precedence & exact field names (`command`, `IdempotencyKey`, `OriginalName`, `Amount`, `Unit`, `CanonicalIngredientId`, `IngredientKind`, `PackageState`, `OpenedOn`, `CropYear`, `AlphaAcidPercent`, `ExtractBasis`, `ConcentrationBasis`, `DensityGPerMl`, `SourceMessageId`).
  - Exact unit conversions (`"1 kg"` -> `1000m`, `"g"`; `"1.5 L"` -> `1500m`, `"ml"`; `"1 lb"` -> `453.592370m`, `"g"`; `"2 each"` -> `2m`, `"each"`; `"1.5 each"` -> `InvalidRequest("Amount")`).
  - Unknown Canonical (`CanonicalIngredientId = null`) succeeds with trimmed `OriginalName` and optional `IngredientKind`; deterministic `RequestHash` ignores `IdempotencyKey` and whitespace differences on trimmed strings.
- **`Infrastructure.Tests` (`InventoryReceiptRepositoryTests`, `InventoryReceiptRegistrationTests`):**
  - Disconnected `RepositoryTestUnitOfWork` verifies atomic creation of `DomainOperationRow` (`Committed`, SHA-256 `RequestHash`), `InventoryItemRow` (`InitialAmount == CurrentAmount`, `ShoppingListItemId == null`), `InventoryTransactionRow` (`Receipt`, `LineNumber = 0`, `+AmountDelta`), and `DomainAuditRow` (`InventoryReceiptRecorded`).
  - Canonical validation (`NotFound` on missing `CanonicalIngredientId`), `IngredientKind` population when omitted on mapped receipt, `IdempotencyKey` + matching `RequestHash` replay (`WasReplayed = true`, 0 new rows added), `IdempotencyKey` + mismatched `RequestHash` -> `Conflict("IdempotencyKey")`, `CommitOutcomeUnknownException` propagation, and scoped DI registration.
- **`Postgres.IntegrationTests` (`InventoryReceiptDatabaseTests`, when authorized):**
  - Post-commit read verification using `IInventoryQueries.GetDetailedAsync`, `IInventoryPackageQueries.ListPackagesAsync` & `GetPackageAsync` on an **owned disposable database** (`OwnedPersistenceFixture`): proves `"Купил 1 кг Pilsner"` updates `CurrentAmount = 1000 g` and `InventoryTransaction` history (`Receipt`, `+1000`), and unmapped receipt appears with `IsUnmapped = true` / `CanonicalIngredientId = null` and `OriginalName` intact.
  - Concurrent same-key race, `uq_domain_operation_idempotency` / `Conflict`, missing `CanonicalIngredientId` FK, and transaction rollback on cancellation/failure.

### 4.3 Verification Under Targeted Integration Policy

Under [2026-10-11-targeted-integration-tests.md](file:///d:/Projects/brewbotappfromscratch/docs/decisions/2026-10-11-targeted-integration-tests.md):

- **Persistent GET database (`.env.get-tests.local`):** **Never mutated.** Because `APP-INV-RECEIPT-01` adds a write command with no schema change and no modification to `InventoryRepository`, `InventoryQueries`, `InventoryPackageQueries`, or `InventoryPredicateBuilder`, **zero persistent GET scenarios are affected** (`inventory.summary`, `inventory.detailed`, `inventory.packages`, `inventory.reservations`, `canonical.search` remain unselected unless `InventoryPredicateBuilder` is changed—in which case `inventory.packages` becomes affected).
- **Mutating PostgreSQL tests (`InventoryReceiptDatabaseTests`):** Run on owned disposable databases (`OwnedPersistenceFixture`), **not** automatically on task completion; they require explicit user authorization (or a schema change). Any unrun DB write suite must be disclosed as deferred verification in the implementation report.

---

## 5. Task Execution Evidence, Tool Limitations & Cleanup

- **Context7 MCP Disclosure:** Context7 MCP tools were not exposed in this Gemini IDE session toolset. Pinned EF Core (`10.0.12`), Npgsql (`10.0.3`), and xUnit (`2.9.3`) behavior was verified against local repository source ([EfUnitOfWork.cs](file:///d:/Projects/brewbotappfromscratch/server/src/BrewBotApp.Infrastructure/Persistence/EfUnitOfWork.cs), [BrewBotDbContext.cs](file:///d:/Projects/brewbotappfromscratch/server/src/BrewBotApp.Infrastructure/Persistence/BrewBotDbContext.cs), [InventoryRoundTripTests.cs](file:///d:/Projects/brewbotappfromscratch/server/tests/BrewBotApp.RoundTrip.IntegrationTests/Modules/InventoryRoundTripTests.cs), [ConstraintTests.cs](file:///d:/Projects/brewbotappfromscratch/server/tests/BrewBotApp.Postgres.IntegrationTests/Persistence/ConstraintTests.cs)). No live database connection or credentials were read or opened.
- **Commands & Results:**

| Check | Command | Exit Code | Result |
| --- | --- | ---: | --- |
| Baseline git status & diff | `git status --short; git diff --check` | 0 | Clean diff (`0`); preserved pre-existing modified `AGENTS.md`, `GEMINI.md`, `docs/agent-collaboration.md` and untracked `Calculators/`, `docs/architecture/2026-10-09-infrastructure-review.md`, `docs/superpowers/plans/2026-12-02-inventory-receipt-discovery.md`, `external knowledge/`, `transcriber/`. |
| Source & contract survey | File enumeration (`Get-ChildItem`) and `Select-String` across `docs/` and `server/` | 0 | Verified all schema, EF configuration, Unit of Work, unit conversion, and inventory read files. |
| Cited path & final diff check | Verified all `file:///` links and ran `git status --short; git diff --check` after writing report | 0 | `40` unique cited paths verified (`0` missing); `git diff --check` exited `0`; only `docs/superpowers/reports/2026-12-02-inventory-receipt-discovery-antigravity.md` added. |

- **Cleanup & Stop Confirmation:** No temporary files were created in `.artifacts/` or elsewhere; only this report was written. All commands and writes stop prior to publishing `RESULT`.
