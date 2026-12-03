# Inventory Movement History Discovery (`INV-04`)

- **Task ID:** `APP-INV-HISTORY-01-DESIGN`
- **Branch / Baseline:** `feat/application` at `f1da3fde73e19710b6db545a75bba282bc94baa7`
- **Workspace:** `D:\Projects\brewbotappfromscratch`
- **Plan:** [2026-12-03-inventory-history-discovery.md](../plans/2026-12-03-inventory-history-discovery.md)
- **Status:** Draft discovery proposal for Codex review; Codex owns the final Application contract, tool card design, and implementation assignment.

---

## 1. Paged Package-History Query Contract (`INV-04`)

### 1.1 Service Boundary and Method Placement

Two clean options exist in the current `Inventory` Application layout ([Inventory/README.md](../../../server/src/BrewBotApp.Application/Inventory/README.md)):

1. **Option A (Recommended — cohesive package-read interface):** Add `ListPackageHistoryAsync` to [`IInventoryPackageQueries`](../../../server/src/BrewBotApp.Application/Inventory/Packages/IInventoryPackageQueries.cs) / [`InventoryPackageQueries`](../../../server/src/BrewBotApp.Application/Inventory/Packages/InventoryPackageQueries.cs) and the matching read port methods to [`IInventoryRepository`](../../../server/src/BrewBotApp.Application/Inventory/IInventoryRepository.cs) / [`InventoryRepository`](../../../server/src/BrewBotApp.Infrastructure/Repositories/InventoryRepository.cs).
   - *Why:* `InventoryPackageQueries` already injects `IInventoryRepository`, `IQueryAccessService`, and `IQueryRequestValidator` — the exact three dependencies needed. Package history (`INV-04`) is a sibling read of the package card (`INV-03`, `GetPackageAsync`) using the same `PackageId` and `IncludeArchived` semantics.
   - *Trade-off:* Extending `IInventoryPackageQueries` and `IInventoryRepository` requires updating existing test doubles ([`InventoryReadTestDoubles.cs`](../../../server/tests/BrewBotApp.Application.Tests/Inventory/InventoryReadTestDoubles.cs)) and registration assertions ([`InventoryPackageReservationRegistrationTests.cs`](../../../server/tests/BrewBotApp.Infrastructure.Tests/InventoryPackageReservationRegistrationTests.cs)), which are small, localized edits.
2. **Option B (Isolated feature folder):** Create a dedicated `IInventoryHistoryQueries` / `InventoryHistoryQueries` under `Inventory/History/` and `IInventoryHistoryRepository` / `InventoryHistoryRepository`, with two new scoped registrations in [`DependencyInjection.cs`](../../../server/src/BrewBotApp.Infrastructure/DependencyInjection.cs).
   - *Why:* Leaves existing `IInventoryPackageQueries` / `IInventoryRepository` interfaces and doubles untouched, matching the standalone `BrewMeasurements` pattern ([`BrewMeasurementQueries.cs`](../../../server/src/BrewBotApp.Application/BrewMeasurements/Queries/BrewMeasurementQueries.cs)).

Both options keep the exact same DTOs, validation, SQL, and tool card contract; Option A avoids redundant DI wiring while Option B isolates test doubles.

### 1.2 Proposed Query Input and Pagination Bounds

```csharp
// Recommended minimal first slice (Option 1 — unfiltered)
public sealed record InventoryPackageHistoryQuery(
    Guid PackageId,
    bool IncludeArchived = false,
    int Offset = 0,
    int Limit = 50
);
```

- **`PackageId`** (`Guid`, required): target physical package (`inventory_item.id`). `Guid.Empty` is rejected.
- **`IncludeArchived`** (`bool`, default `false`): matches [`InventoryPackageQuery`](../../../server/src/BrewBotApp.Application/Inventory/Models/Queries/InventoryPackageQuery.cs) (`GetPackageAsync`) and [`BrewMeasurementListQuery`](../../../server/src/BrewBotApp.Application/BrewMeasurements/Models/Queries/BrewMeasurementListQuery.cs).
- **`Offset`** (`int`, default `0`): non-negative (`>= 0`, `int.MaxValue` permitted), validated by [`IQueryRequestValidator.ValidatePagination`](../../../server/src/BrewBotApp.Application/Common/Validation/IQueryRequestValidator.cs).
- **`Limit`** (`int`, default `50`, maximum `200`, minimum `1`): validated by `IQueryRequestValidator.ValidatePagination`.

### 1.3 Authorization and Validation Precedence

Under [the basic read access decision](../../decisions/2026-10-13-basic-read-access.md), all authenticated users read their own inventory without separate `InventoryRead` capability grants. No `UserId` or permission parameter is accepted on the query or future tool.

Execution order before any repository or database call (**0 SQL** on any rejection):

| Step | Check | Failure / Exception | `QueryError.Field` |
| --- | --- | --- | --- |
| 1 | `cancellationToken.ThrowIfCancellationRequested()` (via `IQueryAccessService.CheckAccess`) | `OperationCanceledException` | — |
| 2 | Trusted actor (`IApplicationActorContext.UserId == Guid.Empty`) | `QueryFailureKind.AuthenticationRequired` | `null` |
| 3 | `query is null` | `QueryFailureKind.InvalidRequest` | `"query"` |
| 4 | `query.PackageId == Guid.Empty` | `QueryFailureKind.InvalidRequest` | `"PackageId"` |
| 5 | `Offset < 0` (via `IQueryRequestValidator.ValidatePagination`) | `QueryFailureKind.InvalidRequest` | `"Offset"` |
| 6 | `Limit < 1 \|\| Limit > 200` (via `IQueryRequestValidator.ValidatePagination`) | `QueryFailureKind.InvalidRequest` | `"Limit"` |
| 7 | *(Only if optional `Kind` filter is adopted)* non-blank unknown `Kind` | `QueryFailureKind.InvalidRequest` | `"Kind"` |
| 8 | Repository package gate: missing, foreign (`user_id != ownerId`), or archived when `IncludeArchived == false` | `QueryFailureKind.NotFound` | `null` |

### 1.4 Archive Visibility and Owner Opt-In

- **Default (`IncludeArchived = false`):** An archived package (`inventory_item.archived_at != null`) is hidden and returns `QueryFailureKind.NotFound` (`Field = null`), indistinguishable from a foreign-owned or nonexistent package.
- **Owner opt-in (`IncludeArchived = true`):** Because archival preserves history ([architecture spec §77](../../requirements/ai_first_homebrewing_architecture_spec.md#L2398-L2420); [command catalog §4](../../planning/2026-10-09-user-command-catalog.md#L191-L193)) and `INV-03` (`GetPackageAsync`) already supports `IncludeArchived = true` so the owner can inspect an archived package card, allowing `IncludeArchived = true` on `INV-04` keeps the package card and its ledger history aligned.
- **Safety:** `IncludeArchived = true` never exposes another owner's archived package; `user_id == ownerId` is enforced unconditionally.

### 1.5 Owned Empty History vs. Foreign or Absent Package

| Case | Outcome | Payload / Error |
| --- | --- | --- |
| Owned, visible package with **0 matching movements** (or `Offset >= TotalRows`) | **Success** (`IsSuccess = true`) | `Items = []`, `TotalRows = 0` (or exact `TotalRows`), `HasMore = false`, `PackageId`, `Unit` |
| Foreign-owned package (`user_id != ownerId`), regardless of `IncludeArchived` | **Failure** (`IsSuccess = false`) | `QueryFailureKind.NotFound`, `Field = null` |
| Nonexistent `PackageId` | **Failure** (`IsSuccess = false`) | `QueryFailureKind.NotFound`, `Field = null` |
| Owned archived package with `IncludeArchived = false` | **Failure** (`IsSuccess = false`) | `QueryFailureKind.NotFound`, `Field = null` |

### 1.6 Scoping Optional Filters to the Viewer Use Case

In the simplified viewer ([UI reuse decision](../../decisions/2026-10-07-reuse-existing-ui.md); [UI read models](../../architecture/2026-10-07-ui-read-models.md)), `INV-04` renders the movement ledger inside one package's detail view (`Inventory list/detail`).

- **Recommended minimal first slice:** Keep `INV-04` unfiltered beyond `(PackageId, IncludeArchived, Offset, Limit)`.
  - *Rationale:* A single physical package typically accumulates a modest number of movements (receipt, recount, waste, brew additions). Unfiltered paging aligns 1-to-1 with `ix_inventory_transaction_history (user_id, inventory_item_id, created_at DESC, id)` without partial-selectivity scans.
  - *Why `OccurredAt` date filters are deferred:* Unlike `measurement_revision.observed_on` (a `NOT NULL DateOnly`), `inventory_transaction.occurred_at` is **nullable** (`occurred_at timestamptz NULL`) and omitted on standalone receipts ([`InventoryReceiptRepository.cs`](../../../server/src/BrewBotApp.Infrastructure/Repositories/InventoryReceiptRepository.cs#L232)). Date-range filtering on `OccurredAt` would either silently drop receipts or mix recording time with physical event time.
- **Optional filter candidate if viewer tabs need kind filtering:** `string? Kind = null` (or `IReadOnlyList<string>? Kinds = null`), trimmed and normalized case-insensitively (`OrdinalIgnoreCase`) against the 8 schema kinds (`Receipt`, `Purchase`, `BrewUsage`, `ManualAdjustment`, `Waste`, `Correction`, `Return`, `Other`), where `null`/whitespace means unfiltered. Adding `string? Kind = null` as a trailing optional parameter (or in a follow-up) is backwards-compatible, and its filtered `TotalRows` behavior is included in Section 4.

### 1.7 Why a Cross-Package Movement Feed Needs a Separate Task

`INV-04` is scoped to one `PackageId`. A cross-package movement feed (e.g., "show all stock movements across my inventory this month" or global cost/ledger audit) requires a separate task because:

1. **Index mismatch:** `ix_inventory_transaction_history` leads with `(user_id, inventory_item_id, created_at DESC, id)` ([05-inventory.md](../../architecture/schema/modules/05-inventory.md#L276)). A user-wide chronological feed queries `(user_id, created_at DESC, id)` without `inventory_item_id`, which has no dedicated index in the current schema.
2. **Different projection & joins:** A cross-package row needs package metadata (`OriginalName`, `CanonicalIngredientId`, `CanonicalName`, `ArchivedAt`) joined from `inventory_item` (and optionally `canonical_ingredient`), whereas single-package history shares one `PackageId` and `Unit`.
3. **Different archive & filter rules:** Global feeds need explicit rules for whether archived packages' movements appear by default and for multi-package/ingredient filtering (`Ingredients` selection), plus separate report-screen scope outside the first viewer subset ([UI reuse decision](../../decisions/2026-10-07-reuse-existing-ui.md#L15-L18)).

---

## 2. Proposed Outputs, Exact Sources, and Semantic Boundaries

### 2.1 Proposed Output DTOs

```csharp
public sealed record InventoryPackageHistoryPage(
    Guid PackageId,
    string Unit,
    IReadOnlyList<InventoryPackageMovement> Items,
    InventoryPackageHistoryQuery Query,
    int TotalRows,
    bool HasMore
);

public sealed record InventoryPackageMovement(
    Guid Id,
    Guid PackageId,
    Guid OperationId,
    string Kind,
    decimal AmountDelta,
    string Unit,
    string Reason,
    DateTimeOffset? OccurredAt,
    DateTimeOffset CreatedAt,
    Guid? CorrectionOfId
);
```

*(Note on `Unit` placement: carrying `Unit` on both `InventoryPackageHistoryPage` and each `InventoryPackageMovement` ensures every movement row is self-contained with its unit per [agent-tools/README.md](../../agent-tools/README.md#L92), while `Page.Unit` guarantees the unit is still explicit when `Items` is empty. Carrying `PackageId` on both avoids ambiguity in downstream adapters while keeping the page header concise.)*

### 2.2 Field-by-Field Mapping and Evaluation

| DTO Field | C# Type | Exact Database Source | Nullability / Format | Evaluation & Rationale |
| --- | --- | --- | --- | --- |
| `Id` | `Guid` | `inventory_transaction.id` | Non-null UUID | Stored ledger movement ID; stable tie-breaker and future target for `CorrectionOfId` or `BRE-06` association. |
| `PackageId` | `Guid` | `inventory_transaction.inventory_item_id` (validated against `inventory_item.id`) | Non-null UUID | Identifies the owning physical package. |
| `OperationId` | `Guid` | `inventory_transaction.operation_id` | Non-null UUID | Direct typed column on `inventory_transaction` (no join to `domain_operation`). Allows correlating movements produced by the same atomic command (including `RecordReceiptAsync`, `CorrectPackageBalanceAsync`, `RecordWasteAsync`, or future multi-line operations) without exposing `idempotency_key` or `request_hash`. *Alternative:* omit `OperationId` if Codex prefers excluding internal operation IDs from read DTOs as in [`BrewMeasurementListReadTests.cs`](../../../server/tests/BrewBotApp.Get.IntegrationTests/Queries/BrewMeasurementListReadTests.cs#L452); keeping it is safe because it is a non-secret UUID on `inventory_transaction` itself. |
| `Kind` | `string` | `inventory_transaction.kind` | Non-null `varchar(40)` | Closed schema enum via `ck_inventory_transaction_value_kind`: `Receipt`, `Purchase`, `BrewUsage`, `ManualAdjustment`, `Waste`, `Correction`, `Return`, `Other`. Returned verbatim. |
| `AmountDelta` | `decimal` | `inventory_transaction.amount_delta` | Non-null `numeric(18,6)`, `!= 0` | Signed delta per `ck_inventory_transaction_nonzero`: positive (`> 0`) for inflows/upward adjustments, negative (`< 0`) for outflows/downward adjustments. |
| `Unit` | `string` | `inventory_item.initial_unit` | Non-null (`"g"`, `"ml"`, `"each"`) | `inventory_transaction` stores no duplicate unit column ([05-inventory.md](../../architecture/schema/modules/05-inventory.md#L245)); all movements on a package share `inventory_item.initial_unit`. |
| `Reason` | `string` | `inventory_transaction.reason` | Non-null trimmed text | Preserved verbatim (`btrim(reason) <> ''`). Treated strictly as user/domain data, never as agent instructions. |
| `OccurredAt` | `DateTimeOffset?` | `inventory_transaction.occurred_at` | Nullable UTC `timestamptz` | Physical event timestamp when known/supplied; stays `null` when unspecified (e.g., standalone receipts). Never defaulted from `CreatedAt` or `PurchasedOn`. |
| `CreatedAt` | `DateTimeOffset` | `inventory_transaction.created_at` | Non-null UTC `timestamptz` | Server audit timestamp when the ledger row was recorded. |
| `CorrectionOfId` | `Guid?` | `inventory_transaction.correction_of_id` | Nullable UUID | Self-FK `(user_id, inventory_item_id, correction_of_id)` referencing the amended ledger row in the same owner & package; `null` for fresh movements. |

- **Evaluation of `inventory_transaction.line_number`:** `line_number` (`int >= 0`) is part of `uq_inventory_transaction_operation_line (user_id, operation_id, line_number)` ([05-inventory.md](../../architecture/schema/modules/05-inventory.md#L256)). For single-line commands (`Receipt`, `ManualAdjustment`, `Waste`), it is always `0`. It is omitted from the first-slice DTO as internal operation-line sequencing metadata (`CreatedAt DESC, Id ASC` defines page order per `ix_inventory_transaction_history`), though it could be added later if multi-line operations on the same package need intra-operation line display.

### 2.3 Semantic Distinctions Preserved

1. **Event time (`OccurredAt`) vs. recording time (`CreatedAt`):**
   - A late-entered movement (e.g., user reports on October 12 a `Waste` or `ManualAdjustment` that happened on October 5) preserves `OccurredAt = 2026-10-05...Z` alongside `CreatedAt = 2026-10-12...Z`.
   - Movements without a supplied physical timestamp (e.g., `RecordReceiptAsync`) preserve `OccurredAt = null` alongside non-null `CreatedAt`.
2. **Movement history (`AmountDelta`) vs. current balance (`inventory_item.current_amount`):**
   - `INV-04` returns immutable signed ledger deltas (`+173 g`, `-100 g`, `-30 g`), not running balances and not `inventory_item.current_amount`.
   - Current balance (`CurrentAmount`) and `InitialAmount` remain owned by `INV-03` (`GetPackageAsync` -> [`InventoryPackageDetails`](../../../server/src/BrewBotApp.Application/Inventory/Models/Results/InventoryPackageDetails.cs)). Keeping `CurrentAmount` out of `InventoryPackageMovement` prevents treating a single historical movement as the current stock level.
3. **Correction link (`CorrectionOfId`) vs. fresh adjustment (`ManualAdjustment` / `Waste`):**
   - Fresh standalone adjustments (`CorrectPackageBalanceAsync` -> `Kind = "ManualAdjustment"`) and fresh write-offs (`RecordWasteAsync` -> `Kind = "Waste"`) record a new physical observation or disposal and therefore keep `CorrectionOfId = null`.
   - A ledger correction (`Kind = "Correction"`, e.g., `INV-16`) sets `CorrectionOfId` to the prior same-owner, same-package `inventory_transaction.id` being corrected, leaving the original row immutable.

### 2.4 Representing All Existing Kinds Without Disclosing Sensitive or Generic Payloads

- **Closed kind representation:** Every row in `inventory_transaction` satisfies `ck_inventory_transaction_value_kind` (`'Receipt'`, `'Purchase'`, `'BrewUsage'`, `'ManualAdjustment'`, `'Waste'`, `'Correction'`, `'Return'`, `'Other'`). Projecting `tx.Kind` directly handles all 8 existing and future ledger writers uniformly without switching on `domain_operation.kind` or `domain_audit.action`.
- **Non-disclosure boundaries:**
  - **Actor ID (`user_id`):** Never returned in any DTO or query parameter; `tx.UserId == ownerId` is only a server-side predicate.
  - **Idempotency keys & request hashes:** Never read or joined from `domain_operation` (`idempotency_key`, `request_hash`, `error_code`, `source_message_id`).
  - **Generic audit payloads:** `domain_audit` (`details` JSONB shortfall snapshots, `action`) is never joined or returned.
- **Explicit first-slice exclusions:**
  - **Brew attribution** (`usage_ledger_allocation`, `brew_ingredient_usage`, `brew_session`, `operation_stock_line`) — `inventory_transaction` intentionally has no `brew_session_id` column in the implemented schema ([05-inventory.md](../../architecture/schema/modules/05-inventory.md#L231-L278)); brew linkage lives in `usage_ledger_allocation` ([06-brewing.md](../../architecture/schema/modules/06-brewing.md#L458-L506)) and belongs to a separate brew-usage/attribution read slice.
  - **Valuation / cost** (`inventory_valuation`) — excluded from this first slice per [UI reuse decision](../../decisions/2026-10-07-reuse-existing-ui.md) and task scope.

---

## 3. Owner Predicates, Ordering, SELECT Budget, Consistency, and Candidate Paths

### 3.1 Repository Guard and Owner Predicates

Mirroring [`BrewMeasurementRepository`](../../../server/src/BrewBotApp.Infrastructure/Repositories/BrewMeasurementRepository.cs#L28-L33) and [`InventoryRepository`](../../../server/src/BrewBotApp.Infrastructure/Repositories/InventoryRepository.cs#L84-L87), the repository validates `ownerId != Guid.Empty` (`ArgumentException`), `query != null` (`ArgumentNullException`), and `query.PackageId != Guid.Empty` (`ArgumentException`), plus pagination bounds before touching `IUnitOfWork`.

1. **Step 1 — Package gate (scalar projection on `inventory_item`, `AsNoTracking()`):**
   ```csharp
   var package = await this.unitOfWork.GetTable<InventoryItemRow>()
       .AsNoTracking()
       .Where(item =>
           item.UserId == ownerId
           && item.Id == query.PackageId
           && (query.IncludeArchived || item.ArchivedAt == null)
       )
       .Select(item => new { item.Id, item.InitialUnit })
       .SingleOrDefaultAsync(cancellationToken);
   ```
   - If `package is null`, return `QueryFailureKind.NotFound` (`Field = null`).
   - Loads only `Id` and `InitialUnit` (no `CurrentAmount`, notes, or navigations).

2. **Step 2 — Total count (`CountAsync` on `inventory_transaction`, `AsNoTracking()`):**
   ```csharp
   var movements = this.unitOfWork.GetTable<InventoryTransactionRow>()
       .AsNoTracking()
       .Where(tx => tx.UserId == ownerId && tx.InventoryItemId == package.Id);
   // If optional Kind filter is adopted:
   // if (query.Kind is not null) movements = movements.Where(tx => tx.Kind == query.Kind);

   var totalRows = await movements.CountAsync(cancellationToken);
   if (totalRows == 0 || query.Offset >= totalRows)
   {
       return QueryResult<InventoryPackageHistoryPage>.Success(
           new InventoryPackageHistoryPage(
               package.Id,
               package.InitialUnit,
               [],
               query,
               totalRows,
               false
           )
       );
   }
   ```
   - Repeating `tx.UserId == ownerId` alongside `tx.InventoryItemId == package.Id` enforces tenant/owner isolation on `inventory_transaction` itself and matches the leading keys of `ix_inventory_transaction_history`.

3. **Step 3 — Paged projection (`ToListAsync` on `inventory_transaction`, `AsNoTracking()`):**
   ```csharp
   var items = await movements
       .OrderByDescending(tx => tx.CreatedAt)
       .ThenBy(tx => tx.Id)
       .Skip(query.Offset)
       .Take(query.Limit)
       .Select(tx => new InventoryPackageMovement(
           tx.Id,
           tx.InventoryItemId,
           tx.OperationId,
           tx.Kind,
           tx.AmountDelta,
           package.InitialUnit,
           tx.Reason,
           tx.OccurredAt,
           tx.CreatedAt,
           tx.CorrectionOfId
       ))
       .ToListAsync(cancellationToken);

   var hasMore = (long)query.Offset + items.Count < totalRows;
   ```
   - Zero joins, zero navigation loading, zero `Include`, zero change tracking (`AsNoTracking()`), zero N+1 queries.

### 3.2 Ordering Alignment with `ix_inventory_transaction_history`

In [`InventoryTransactionConfiguration.cs`](../../../server/src/BrewBotApp.Infrastructure/Persistence/Configurations/Inventory/InventoryTransactionConfiguration.cs#L118-L123) and [`05-inventory.md`](../../architecture/schema/modules/05-inventory.md#L276), the committed index is:

- `ix_inventory_transaction_history`: `btree (user_id, inventory_item_id, created_at DESC, id)` (`IsDescending(false, false, true, false)`).

Ordering by `OrderByDescending(tx => tx.CreatedAt).ThenBy(tx => tx.Id)` (`created_at DESC, id ASC`) matches `ix_inventory_transaction_history` **column-for-column and direction-for-direction**:
- `CreatedAt` is `NOT NULL` (`timestamptz`), giving a total order across late-entered movements and movements with `OccurredAt = null` (unlike `OccurredAt`, which is nullable).
- `Id ASC` (`uuid`) is a deterministic, unique tie-breaker when multiple movements share the exact same `CreatedAt` timestamp (including across `Offset`/`Limit` page boundaries).

### 3.3 SELECT Budget per Outcome

| Outcome | Total SQL `SELECT`s | Tables Touched |
| --- | --- | --- |
| Pre-cancellation, `AuthenticationRequired`, or `InvalidRequest` | **0** | None |
| Missing, foreign, or hidden-archived package (`NotFound`) | **1** | `inventory_item` |
| Owned visible package with `TotalRows == 0` or `Offset >= TotalRows` | **2** | `inventory_item`, `inventory_transaction` (`COUNT`) |
| Owned visible package with non-empty page (`Offset < TotalRows`) | **3** | `inventory_item`, `inventory_transaction` (`COUNT` + paged `SELECT`) |

### 3.4 Consistency Limits of Separate `COUNT` and Page Queries

- Under PostgreSQL default `READ COMMITTED`, Steps 1, 2, and 3 execute as separate `SELECT` statements without a shared snapshot transaction (consistent with [`InventoryPackageQueries`](../../../server/src/BrewBotApp.Application/Inventory/Packages/InventoryPackageQueries.cs#L47-L57) and [`BrewMeasurementRepository`](../../../server/src/BrewBotApp.Infrastructure/Repositories/BrewMeasurementRepository.cs#L136-L189)).
- **Implications:**
  1. If a concurrent write commits a new movement for the same package between Step 2 (`COUNT`) and Step 3 (`SELECT`), `Items` can include the newly committed movement at the top (`CreatedAt DESC`) while `TotalRows` reflects the pre-commit count (or vice versa across sequential page 1 -> page 2 calls, shifting subsequent offsets by 1).
  2. If the package is archived between Step 1 and Step 2, Steps 2–3 still succeed because `inventory_transaction` rows are immutable and `IncludeArchived` was evaluated at Step 1.
  3. Computing `hasMore` via `(long)query.Offset + items.Count < totalRows` prevents integer overflow at `Offset = int.MaxValue` and safely returns `false` if `items.Count` catches up to `totalRows`.
- These limits are acceptable for an append-only history viewer; `inventory_transaction` rows are never updated or deleted in place.

### 3.5 Exact Candidate Implementation, Test, and Tool-Card Paths

Using Option A placement (or Option B paths in parentheses if Codex prefers a separate service/repository):

| Layer / Role | Candidate Path |
| --- | --- |
| Application query input | `server/src/BrewBotApp.Application/Inventory/Models/Queries/InventoryPackageHistoryQuery.cs` *(new)* |
| Application result DTOs | `server/src/BrewBotApp.Application/Inventory/Models/Results/InventoryPackageHistoryPage.cs` *(new)*, `server/src/BrewBotApp.Application/Inventory/Models/Results/InventoryPackageMovement.cs` *(new)* |
| Application service & port | [`server/src/BrewBotApp.Application/Inventory/Packages/IInventoryPackageQueries.cs`](../../../server/src/BrewBotApp.Application/Inventory/Packages/IInventoryPackageQueries.cs), [`InventoryPackageQueries.cs`](../../../server/src/BrewBotApp.Application/Inventory/Packages/InventoryPackageQueries.cs), [`IInventoryRepository.cs`](../../../server/src/BrewBotApp.Application/Inventory/IInventoryRepository.cs) *(or `Inventory/History/{IInventoryHistoryQueries,InventoryHistoryQueries}.cs` and `Inventory/IInventoryHistoryRepository.cs`)* |
| Infrastructure repository | [`server/src/BrewBotApp.Infrastructure/Repositories/InventoryRepository.cs`](../../../server/src/BrewBotApp.Infrastructure/Repositories/InventoryRepository.cs) *(or `Repositories/InventoryHistoryRepository.cs` + `DependencyInjection.cs`)* |
| Application unit tests | [`server/tests/BrewBotApp.Application.Tests/Inventory/Packages/InventoryPackageQueriesTests.cs`](../../../server/tests/BrewBotApp.Application.Tests/Inventory/Packages/InventoryPackageQueriesTests.cs) *(or `History/InventoryHistoryQueriesTests.cs`)* and [`InventoryReadTestDoubles.cs`](../../../server/tests/BrewBotApp.Application.Tests/Inventory/InventoryReadTestDoubles.cs) |
| Infrastructure unit tests | [`server/tests/BrewBotApp.Infrastructure.Tests/Repositories/InventoryRepositoryTests.cs`](../../../server/tests/BrewBotApp.Infrastructure.Tests/Repositories/InventoryRepositoryTests.cs) *(or `Repositories/InventoryHistoryRepositoryTests.cs`)* and [`InventoryPackageReservationRegistrationTests.cs`](../../../server/tests/BrewBotApp.Infrastructure.Tests/InventoryPackageReservationRegistrationTests.cs) |
| Persistent GET integration tests | `server/tests/BrewBotApp.Get.IntegrationTests/Queries/InventoryPackageHistoryReadTests.cs` *(new)* and [`PersistentGetFixture.cs`](../../../server/tests/BrewBotApp.Get.IntegrationTests/PersistentGetFixture.cs) *(if adding a helper/new interface)* |
| GET scenario catalog | [`artifacts/reusable/get-test-scenarios.json`](../../../artifacts/reusable/get-test-scenarios.json) — note [`verify-get-queries.ps1`](../../../artifacts/reusable/verify-get-queries.ps1#L30) enforces `^[a-z][a-z0-9]*(\.[a-z][a-z0-9]*)+$`, so use e.g. `inventory.history` or `inventory.packagehistory` (underscores are rejected). |
| Future linked tool card | `docs/agent-tools/inventory/package-history.md` *(new, or section in [`packages-reservations.md`](../../agent-tools/inventory/packages-reservations.md))* linked from [`docs/agent-tools/README.md`](../../agent-tools/README.md) (e.g., `inventory_list_package_history`). |

---

## 4. Behavioral Test Matrix, Committed Fixture Coverage, and Targeted GET Verification

### 4.1 Committed Persistent GET Fixture Inventory

Inspection of [`ReadFixtureIds.cs`](../../../server/tests/BrewBotApp.TestSupport/Fixtures/Reads/ReadFixtureIds.cs), [`ReadFixtureData.cs`](../../../server/tests/BrewBotApp.TestSupport/Fixtures/Reads/ReadFixtureData.cs), [`read-fixtures.manifest.json`](../../../server/tests/BrewBotApp.TestSupport/Fixtures/Reads/read-fixtures.manifest.json), [`brew-measurement-fixtures.manifest.json`](../../../server/tests/BrewBotApp.TestSupport/Fixtures/Reads/brew-measurement-fixtures.manifest.json), and [`ReadFixtureProfiles.cs`](../../../server/tests/BrewBotApp.TestSupport/Postgres/Reads/ReadFixtureProfiles.cs) (no database connection or local DB settings inspected) establishes:

1. **Committed profiles in `ReadFixtureProfiles`:** `baseline-v1` (16 tables), `brew-plan-v1`, `brew-plan-resources-v1`, `brew-session-detail-v1`, and `brew-measurement-v1` (29 tables).
2. **Committed `inventory_item` rows (`ReadFixtureData.CreateInventoryItems()`, 10 rows total):**
   - `OwnerA` (`00000001-0000-0000-0000-000000000001`):
     - `OwnerAPilsnerPackage1` (`00000003-0000-0000-0000-000000000001`): Pilsner Malt, `Malt`, `1000 g` initial / `1000 g` current, `Sealed`, active
     - `OwnerAPilsnerPackage2` (`00000003-0000-0000-0000-000000000002`): Pilsner Malt, `Malt`, `500 g` initial / `500 g` current, `Open`, active
     - `OwnerAViennaPackage` (`00000003-0000-0000-0000-000000000003`): Vienna Malt, `Malt`, `200 g` initial / `200 g` current, `Sealed`, active
     - `OwnerAMagnumPackage` (`00000003-0000-0000-0000-000000000004`): Magnum Pellets, `Hop`, `100 g` initial / `100 g` current, `Sealed`, active
     - `OwnerAUnmappedPackage` (`00000003-0000-0000-0000-000000000005`): Unmapped Farm Malt (`CanonicalIngredientId = null`), `Malt`, `500 g`, `Sealed`, active
     - `OwnerAEmptyPackage` (`00000003-0000-0000-0000-000000000006`): Empty Pilsner, `Malt`, `500 g` initial / **`0 g` current**, `Open`, active
     - `OwnerAArchivedPackage` (`00000003-0000-0000-0000-000000000007`): Archived Vienna, `Malt`, `500 g` initial / `500 g` current, `Open`, **`ArchivedAt = 2026-10-10T12:00:00Z`**
     - `OwnerAKindMismatchPackage` (`00000003-0000-0000-0000-000000000008`): Pilsner Mislabeled as Hop, `Hop`, `50 g`, `Sealed`, active
     - `OwnerASaazPackage` (`00000003-0000-0000-0000-00000000000a`): Saaz Pellets, `Hop`, `75 g`, `Sealed`, active
   - `OwnerB` (`00000001-0000-0000-0000-000000000002`):
     - `OwnerBPackage` (`00000003-0000-0000-0000-000000000009`): Owner B Pilsner, `Malt`, `3000 g` initial / `3000 g` current, `Sealed`, active
3. **Committed `inventory_transaction` rows in GET fixtures:** **0 rows.** `inventory_transaction` is **not** included in `read-fixtures.manifest.json`, `brew-measurement-fixtures.manifest.json`, or any `ReadFixtureProfiles` profile. (The only `InventoryTransactionRow` in `TestSupport` is in [`InventoryGraph.cs`](../../../server/tests/BrewBotApp.TestSupport/Fixtures/InventoryGraph.cs#L144-L156) for disposable round-trip tests.)
4. **Committed GET scenario catalog ([`get-test-scenarios.json`](../../../artifacts/reusable/get-test-scenarios.json)):** Currently defines `inventory.summary`, `inventory.detailed`, `inventory.packages`, `inventory.reservations`, `canonical.search`, `recipes.list`, `recipes.detail`, `equipment.list`, `equipment.detail`, `fixture.profile`, `plans.list`, `plans.resources`, `plans.detail`, `sessions.list`, `sessions.detail`, `measurements.list`, `measurements.detail`. None cover `inventory_transaction` history.

### 4.2 Test Matrix (Unit + Persistent GET, Committed vs. Proposed Examples)

| # | Case | Inputs / Fixture State | Independently Expected Outcome | Committed Fixture Status & Layer |
| --- | --- | --- | --- | --- |
| 1 | **Signed sequence & original reasons** *(Proposed example)* | Package P1 (`g`): Receipt `+173 g` (`T1`, `"Standalone inventory receipt"`), ManualAdjustment `-100 g` (`T2`, `"Measured 73 g on scale"`), Waste `-30 g` (`T3`, `"Discarded spoiled pellets"`). Current balance is `43 g`. | `TotalRows = 3`, ordered `[T3, T2, T1]`. Deltas remain `-30m`, `-100m`, `+173m` (`Unit = "g"`) with exact original `Reason`s; never collapsed or replaced by `43 g`. | **Proposed example** (missing from GET fixtures). Unit (`RepositoryTestUnitOfWork`) + future refreshed GET fixture. |
| 2 | **Late-entered movement** *(Proposed example)* | Movement recorded at `CreatedAt = 2026-10-12T09:00:00Z` with `OccurredAt = 2026-10-05T14:30:00Z`. | `OccurredAt` (`2026-10-05T14:30:00Z`) and `CreatedAt` (`2026-10-12T09:00:00Z`) returned separately; ordering uses `CreatedAt DESC`. | **Proposed example**. Unit + future refreshed GET fixture. |
| 3 | **Nullable `OccurredAt`** *(Proposed example)* | Receipt row with `OccurredAt = null` and `CreatedAt = 2026-10-11T12:00:00Z`. | `OccurredAt` stays `null`; never filled with `CreatedAt` or `PurchasedOn`. | **Proposed example**. Unit + future refreshed GET fixture. |
| 4 | **Valid `CorrectionOfId` vs. fresh adjustment** *(Proposed example)* | Fresh `ManualAdjustment` (`CorrectionOfId = null`) and `Correction` (`CorrectionOfId = priorTxId`, same owner & package). | Original row remains in history; `Correction` exposes `CorrectionOfId = priorTxId`; fresh adjustment has `CorrectionOfId = null`. | **Proposed example**. Unit + future refreshed GET fixture. |
| 5 | **Identical `CreatedAt` across page boundary** *(Proposed example)* | 3 rows with identical `CreatedAt` and distinct UUIDs `Id1 < Id2 < Id3` across `Limit = 2`, `Offset = 0` and `Offset = 2`. | Page 1 returns `[Id1, Id2]`, `TotalRows = 3`, `HasMore = true`. Page 2 returns `[Id3]`, `TotalRows = 3`, `HasMore = false`. No duplication or skip. | **Proposed example**. Unit + future refreshed GET fixture. |
| 6 | **Empty owned package & out-of-range page** | Active owned package with 0 rows (`OwnerAPilsnerPackage1` in current `baseline-v1`!), and non-empty package with `Offset >= TotalRows` / `Offset = int.MaxValue`. | Empty package: `Success`, `Items = []`, `TotalRows = 0`, `HasMore = false`, `Unit = "g"`, **2 SELECTs**. Out-of-range: `Success`, `Items = []`, exact `TotalRows`, `HasMore = false`, **2 SELECTs**. | **Committed fixture (`baseline-v1`)** for 0-row package (`OwnerAPilsnerPackage1`); out-of-range non-empty in Unit + future GET fixture. |
| 7 | **Zero-balance active package** | `OwnerAEmptyPackage` (`CurrentAmount = 0m`, `ArchivedAt = null`). | `Success` (not hidden by zero balance), `Unit = "g"`, returns its rows (currently `[]`, `TotalRows = 0` in `baseline-v1`), **2 SELECTs**. | **Committed fixture (`baseline-v1`)**: `OwnerAEmptyPackage` (`00000003-0000-0000-0000-000000000006`). |
| 8 | **Archived package visibility & opt-in** | `OwnerAArchivedPackage` (`ArchivedAt = 2026-10-10T12:00:00Z`), with `IncludeArchived = false` vs `true`. *(Proposed: also seed 1+ movement on an archived package in future profile.)* | `IncludeArchived = false` -> `NotFound` (`Field = null`, **1 SELECT**). `IncludeArchived = true` -> `Success` (`Items = []`, `TotalRows = 0` in `baseline-v1`, **2 SELECTs**). | **Committed fixture (`baseline-v1`)**: `OwnerAArchivedPackage` (`00000003-0000-0000-0000-000000000007`). |
| 9 | **Foreign & missing package isolation** | `OwnerA` queries `OwnerBPackage` (`IncludeArchived = false` and `true`) or missing `00000003-0000-0000-0000-000000000099`. | Identical `QueryFailureKind.NotFound`, `Field = null`, **1 SELECT**. Cross-owner `inventory_transaction` rows never leak even if `PackageId` is guessed. | **Committed fixture (`baseline-v1`)**: `OwnerBPackage` (`00000003-0000-0000-0000-000000000009`). |
| 10 | **Validation precedence, anonymous, & cancellation** | Pre-cancelled token; `UserId == Guid.Empty` (even with null query); `query == null`; `PackageId == Guid.Empty`; `Offset = -1`; `Limit = 0`; `Limit = 201`. | `OperationCanceledException`; `AuthenticationRequired` (`Field = null`); `InvalidRequest` on `"query"`, `"PackageId"`, `"Offset"`, `"Limit"` in exact order. **0 SQL, 0 mutations, 0 tracked entities**. | Unit + **Committed GET fixture (`baseline-v1`)**. |
| 11 | **Existing schema kinds & units (`ml`, `each`)** *(Proposed example)* | Rows with `Purchase`, `BrewUsage`, `Return`, `Other` and packages in `ml` / integer `each`. | `Kind` preserved verbatim; `Unit` matches package `InitialUnit` (`ml`, `each`); `AmountDelta` preserves decimal precision / integer counts. | **Proposed example**. Unit + future refreshed GET fixture. |
| 12 | **Filtered totals *(only if `Kind` filter is adopted)*** *(Proposed example)* | Package with 3 rows (`Receipt`, `ManualAdjustment`, `Waste`), query `Kind = " waste "`, `Limit = 1`, `Offset = 0`, and `Kind = "Invalid"`. | Valid `Kind` normalizes to `"Waste"`, returns `TotalRows = 1`, `Items = [WasteRow]`, `HasMore = false`. Invalid `Kind` returns `InvalidRequest("Kind")` with **0 SQL**. | **Proposed example**. Unit + future refreshed GET fixture. |

### 4.3 Targeted Read-Only PostgreSQL Verification Proposal

Under [the targeted integration policy](../../decisions/2026-10-11-targeted-integration-tests.md):
- **Phase A — Before any persistent DB refresh (immediately testable in the implementation step against `baseline-v1` / current persistent GET store):**
  - Register a new GET scenario key (e.g., `inventory.history`) in [`get-test-scenarios.json`](../../../artifacts/reusable/get-test-scenarios.json) and add `InventoryPackageHistoryReadTests` covering **committed `baseline-v1` facts** (Cases 6-empty, 7, 8, 9, 10: `OwnerAPilsnerPackage1`, `OwnerAEmptyPackage`, `OwnerAArchivedPackage` with `false`/`true`, `OwnerBPackage` foreign check, missing ID, `Guid.Empty` actor, validation errors, cancellation, SELECT budgets 0/1/2, `AsNoTracking()`, and zero mutations).
  - *Existing GET scenarios affected:* **None** (`inventory.packages`, `inventory.summary`, `inventory.detailed`, `inventory.reservations`, etc. are untouched).
  - *Mutating / round-trip suites:* **Not selected** (no schema change, read-only query slice).
- **Phase B — Missing fixture coverage requiring a separately authorized fixture profile & persistent DB refresh:**
  - Because `inventory_transaction` has **0 rows** in `baseline-v1` through `brew-measurement-v1`, real PostgreSQL proof of:
    1. `ix_inventory_transaction_history` ordering (`CreatedAt DESC, Id ASC`) and tied-timestamp page boundaries,
    2. non-empty signed rows (`+173` / `-100` / `-30`, `OccurredAt` null vs non-null, late-entered `OccurredAt` < `CreatedAt`, `CorrectionOfId`, `ml`/`each` units, and non-empty archived-package history),
    3. `READ COMMITTED` `COUNT` + paged `SELECT` (3 SELECTs) against real Npgsql/PostgreSQL
  - remains **pending** until a separate authorized fixture-maintenance task adds `inventory_transaction` rows (e.g., an `inventory-history-v1` profile in `ReadFixtureProfiles`) and refreshes a persistent GET database generation.

---

## 5. Open Product / Contract Questions for Codex

1. **Placement:** Extend `IInventoryPackageQueries` + `IInventoryRepository` (Option A) or add a dedicated `IInventoryHistoryQueries` + `IInventoryHistoryRepository` (Option B)?
2. **Optional `Kind` filter in v1:** Keep the first slice strictly `(PackageId, IncludeArchived, Offset, Limit)` or include `string? Kind = null`?
3. **`OperationId` exposure:** Include `OperationId` on `InventoryPackageMovement` (safe typed correlation UUID on `inventory_transaction`) or omit it from read models to match `measurements.list`?
4. **Persistent GET fixture rollout:** Run Phase A (`baseline-v1` empty/ownership/archive/guard checks) in the implementation slice and defer non-empty PostgreSQL GET verification to a separate fixture refresh, or bundle fixture profile preparation first?

---

## 6. Limitations, Context7 Disclosure, Verification Checks, and Cleanup

- **Context7 MCP:** Unavailable in this Gemini session (no Context7 MCP tool attached). PostgreSQL 18 / EF Core 10 behavior and existing query patterns were verified directly against committed repository sources (`InventoryTransactionConfiguration.cs`, `InventoryRepository.cs`, `BrewMeasurementRepository.cs`, `05-inventory.md`, and official documentation links already recorded in [`2026-12-02-inventory-receipt.md`](../plans/2026-12-02-inventory-receipt.md#L19)).
- **Scope restrictions honored:** Read-only discovery; no source edits, builds, test runs, database connections, local DB settings inspection, staging, or commits were performed. Existing modifications (`AGENTS.md`, `GEMINI.md`, `docs/agent-collaboration.md`) and untracked directories/files (`Calculators/`, `docs/architecture/2026-10-09-infrastructure-review.md`, `docs/superpowers/plans/2026-12-03-inventory-history-discovery.md`, `external knowledge/`, `transcriber/`) were preserved untouched.

### Commands and Results

| Check | Command | Result |
| --- | --- | --- |
| Mailbox / STOP / git baseline | `Test-Path ".agent-exchange\STOP"; Test-Path ".agent-exchange\writer.lock"; git branch --show-current; git rev-parse HEAD` | Exit `0`: `False`, `False`, `feat/application`, `f1da3fde73e19710b6db545a75bba282bc94baa7` |
| Initial `git status` | `git status --short --branch` | Exit `0`: `## feat/application...origin/feat/application [ahead 21]`, pre-existing `M AGENTS.md`, `M GEMINI.md`, `M docs/agent-collaboration.md`, untracked `Calculators/`, `docs/architecture/2026-10-09-infrastructure-review.md`, `docs/superpowers/plans/2026-12-03-inventory-history-discovery.md`, `external knowledge/`, `transcriber/` |
| Cited repo path verification | PowerShell `Test-Path -LiteralPath` across all 62 cited repository paths | Exit `0`: `Total=62 Missing=0` |
| Post-write `git status` | `git status --short --branch` | Exit `0`: added only `?? docs/superpowers/reports/2026-12-03-inventory-history-discovery-antigravity.md`; pre-existing edits/untracked files preserved |
| Whitespace & link check | `git diff --check` and relative Markdown link resolution | Exit `0` (`diff-check-exit=0`; `MarkdownLinks=58 Broken=0`) |

- **Cleanup:** No temporary files, `.artifacts/` entries, or database resources were created by this task; only this report and `.agent-exchange/mailbox.json` bookkeeping exist.
- **Stop confirmation:** All task commands and repository writes have stopped prior to publishing `RESULT` with `commands_stopped=true`.
