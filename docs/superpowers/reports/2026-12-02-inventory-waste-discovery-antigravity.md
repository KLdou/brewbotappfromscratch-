# Design Discovery: Standalone Inventory Write-Off (`APP-INV-WASTE-01-DESIGN` / `INV-08`)

- **Task ID:** `APP-INV-WASTE-01-DESIGN`
- **Branch / Base Commit:** `feat/application` at `023dbe340a8a6b57c0b624b96191ec563e359346`
- **Assignment Plan:** [2026-12-02-inventory-waste-discovery.md](file:///D:/Projects/brewbotappfromscratch/docs/superpowers/plans/2026-12-02-inventory-waste-discovery.md)
- **Report Path:** `D:\Projects\brewbotappfromscratch\docs\superpowers\reports\2026-12-02-inventory-waste-discovery-antigravity.md`
- **Executor / Transport:** Antigravity (`antigravity/file`)
- **Date:** `2026-12-02`
- **Context7 MCP Limitation:** Context7 MCP tools are not available in this Antigravity session's toolset. All technical conclusions below are derived directly from verified repository source files, EF Core configurations, PostgreSQL schema documentation, and accepted plans/reports in this checkout. No builds, tests, or database connections were executed.

---

## 1. Minimum Application Contract, Outcomes, Validation, and Schema Facts

### 1.1. Application Interfaces, DTOs, and Repository Port

Proposed types in `BrewBotApp.Application.Inventory` (matching the structure of `Receipts` and `Balances`):

```csharp
public interface IInventoryWasteCommands
{
    Task<CommandResult<RecordInventoryWasteResult>> RecordWasteAsync(
        RecordInventoryWasteCommand command,
        CancellationToken cancellationToken = default
    );
}

public sealed record RecordInventoryWasteCommand(
    string IdempotencyKey,
    Guid PackageId,
    decimal Amount,
    string Unit,
    long ExpectedConcurrencyVersion,
    string Reason,
    DateTimeOffset? OccurredAt = null
);

public sealed record PreparedInventoryWaste(
    string IdempotencyKey,
    string RequestHash,
    Guid PackageId,
    decimal Amount,
    string Unit,
    long ExpectedConcurrencyVersion,
    string Reason,
    DateTimeOffset? OccurredAt
);

public enum RecordInventoryWasteStatus
{
    Committed,
    ConfirmationRequired,
    InsufficientPhysicalStock,
}

public sealed record RecordInventoryWasteResult(
    RecordInventoryWasteStatus Status,
    Guid? OperationId,
    Guid PackageId,
    Guid? InventoryTransactionId,
    decimal PreviousAmount,
    decimal RequestedAmount,
    decimal? RemainingAmount,
    decimal? DeltaAmount,
    string Unit,
    long ResultingConcurrencyVersion,
    DateTimeOffset? CommittedAt,
    bool WasReplayed,
    decimal? MissingPhysicalAmount,
    IReadOnlyList<InventoryBalanceShortfall> Shortfalls
);

public interface IInventoryWasteRepository
{
    Task<CommandResult<RecordInventoryWasteResult>> RecordWasteAsync(
        Guid ownerId,
        PreparedInventoryWaste waste,
        CancellationToken cancellationToken = default
    );
}
```

#### Rationale for Key Contract Decisions

1. **Trusted Actor & Stable Selector:**
   - `ownerId` is read exclusively from `IApplicationActorContext.UserId` (never passed on the command or future tool).
   - `PackageId` selects one concrete physical `inventory_item` owned by `ownerId`, consistent with [InventoryPackageQuery.cs](file:///D:/Projects/brewbotappfromscratch/server/src/BrewBotApp.Application/Inventory/Models/Queries/InventoryPackageQuery.cs) and [InventoryRepository.cs](file:///D:/Projects/brewbotappfromscratch/server/src/BrewBotApp.Infrastructure/Repositories/InventoryRepository.cs).
2. **Positive Quantity, Dimension Rules, and Zero/Underflow Rejection:**
   - Reuse `InventoryReceiptQuantity.TryNormalize(command.Amount, command.Unit, allowZero: false, amountFieldName: nameof(RecordInventoryWasteCommand.Amount), ...)` in [InventoryReceiptQuantity.cs](file:///D:/Projects/brewbotappfromscratch/server/src/BrewBotApp.Application/Inventory/Receipts/InventoryReceiptQuantity.cs) unchanged.
   - Accepts `g`, `kg`, `oz`, `lb` (-> `g`), `ml`, `l`, `fl_oz`, `qt`, `gal` (-> `ml`), and `each` (-> `each`) with US liquid measures and 6-place `MidpointRounding.AwayFromZero` rounding.
   - Rejects `<= 0` (including literal `0`), positive quantities that round/underflow to `0`, fractional `each`, arithmetic overflow, and normalized values `> 999999999999.999999`.
   - Repository verifies exact `string.Equals(package.InitialUnit, waste.Unit, StringComparison.Ordinal)` (`InvalidRequest("Unit")` on mismatch; no mass-to-volume conversion).
3. **Required Nonblank `Reason`:**
   - Unlike `INV-07` (`Manual balance correction` fallback), `INV-08` ("Списать вне варки с причиной: «Выбросил 30 г испорченного хмеля»") requires an explicit nonblank `Reason`.
   - Reject `null`, whitespace-only, or embedded `'\0'` with `InvalidRequest("Reason")`; trim leading/trailing whitespace and preserve case, punctuation, and internal spacing (satisfying `ck_inventory_transaction_value_reason`: `btrim(reason) <> ''`).
4. **Value of Optional `OccurredAt` vs Server Recording Time:**
   - `OccurredAt` (`DateTimeOffset?`) records **when the physical spoilage/disposal occurred** (e.g., "I threw out 30 g yesterday"), whereas `InventoryTransactionRow.CreatedAt` and `DomainOperationRow.CommittedAt` record **when the server committed the entry**.
   - Keeping `OccurredAt` optional (normalized to UTC microseconds when supplied; `null` stays `null`) avoids forcing callers to supply a clock or fabricating today's timestamp when the disposal time is unknown, aligning with [2026-10-07-product-clarifications.md](file:///D:/Projects/brewbotappfromscratch/docs/decisions/2026-10-07-product-clarifications.md).
   - `ix_inventory_transaction_history` in [05-inventory.md](file:///D:/Projects/brewbotappfromscratch/docs/architecture/schema/modules/05-inventory.md#L276) paginates by `(user_id, inventory_item_id, created_at DESC, id)` so late-recorded physical events do not reorder/break historical audit pagination while `OccurredAt` remains available for physical timelines.
5. **Typed Noncommitting Outcomes vs `CommandError`:**
   - **Recommended (Option 1 — `RecordInventoryWasteStatus` on `RecordInventoryWasteResult`):** `CommandError` only carries `(CommandFailureKind Kind, string? Field = null)` ([CommandError.cs](file:///D:/Projects/brewbotappfromscratch/server/src/BrewBotApp.Application/Common/Commands/CommandError.cs)). Returning `CommandResult<RecordInventoryWasteResult>.Success(...)` with `Status = ConfirmationRequired` or `InsufficientPhysicalStock` lets the command return typed quantities (`PreviousAmount = 100m`, `RequestedAmount = 110m`, `MissingPhysicalAmount = 10m`, `Shortfalls = [...]`, `ResultingConcurrencyVersion = package.ConcurrencyVersion`) without modifying `Common/Commands`, matching [2026-10-07-roadmap.md](file:///D:/Projects/brewbotappfromscratch/docs/planning/2026-10-07-roadmap.md#L96) ("Commands return structured missing-input, choice, warning and confirmation outcomes"). On noncommitting outcomes, `OperationId`, `InventoryTransactionId`, `RemainingAmount`, `DeltaAmount`, and `CommittedAt` are `null`, and zero database writes occur.
   - **Alternative (Option 2 — Failure kinds on `CommandError`):** Extend `CommandFailureKind` or `CommandError` with structured metadata so `IsSuccess` is `false` whenever no deduction occurred. This prevents callers that only inspect `result.IsSuccess` from mistaking `ConfirmationRequired`/`InsufficientPhysicalStock` for a committed write, at the cost of altering shared `Common/Commands` types. Either way, `Status` MUST be checked by callers and future tool adapters.

### 1.2. Validation Precedence and Error Matrix

**Application-layer precedence (0 repository calls on rejection):**
1. `cancellationToken.ThrowIfCancellationRequested()` -> propagates `OperationCanceledException`
2. `actorContext.UserId == Guid.Empty` -> `Failure(AuthenticationRequired, null)`
3. `command is null` -> `Failure(InvalidRequest, "command")`
4. `IdempotencyKey` (blank, `'\0'`, or `> 256` UTF-8 bytes after `Trim()`) -> `Failure(InvalidRequest, "IdempotencyKey")`
5. `PackageId == Guid.Empty` -> `Failure(InvalidRequest, "PackageId")`
6. `Unit` (blank or unknown token, validated before `Amount`) -> `Failure(InvalidRequest, "Unit")`
7. `Amount` (`<= 0`, fractional `each`, underflow to `0`, overflow, `> 999999999999.999999`) -> `Failure(InvalidRequest, "Amount")`
8. `ExpectedConcurrencyVersion < 1L` -> `Failure(InvalidRequest, "ExpectedConcurrencyVersion")`
9. `Reason` (`null`, blank, or contains `'\0'`) -> `Failure(InvalidRequest, "Reason")`

**Repository-layer error matrix:**

| Condition | Result | Notes |
| --- | --- | --- |
| Idempotent replay hit (matching `Kind`, `Status = Committed`, `RequestHash`) | `Success(Status = Committed, WasReplayed = true, ...)` | Checked first under advisory lock; independent of live balance/version/archive/reserves |
| `IdempotencyKey` exists with different `Kind`, `Status != Committed`, or different `RequestHash`, or `uq_domain_operation_idempotency` hit | `Failure(Conflict, "IdempotencyKey")` | Serialized across `RecordInventoryReceipt`, `CorrectInventoryPackageBalance`, and `RecordInventoryWaste` |
| Historical replay data missing or corrupt (`CommittedAt == null`, missing/invalid `Waste` line 0, corrupt `domain_audit.details`, arithmetic mismatch) | `Failure(InvalidData, "IdempotencyKey")` | Same strictness as [InventoryBalanceRepository.cs](file:///D:/Projects/brewbotappfromscratch/server/src/BrewBotApp.Infrastructure/Repositories/InventoryBalanceRepository.cs) |
| Unknown or foreign `PackageId` | `Failure(NotFound, "PackageId")` | Enforces actor isolation |
| Archived package (`ArchivedAt != null`) | `Failure(Conflict, "PackageId")` | Package exists for owner but requires unarchive (`INV-17`) first |
| Unit dimension mismatch (`waste.Unit != package.InitialUnit`) | `Failure(InvalidRequest, "Unit")` | Rejects incompatible dimensions |
| Stale version (`package.ConcurrencyVersion != ExpectedConcurrencyVersion`), `long.MaxValue`, or `DbUpdateConcurrencyException` | `Failure(Conflict, "ExpectedConcurrencyVersion")` | Prevents blind write over concurrent mutation |
| `waste.Amount > package.CurrentAmount` | `InsufficientPhysicalStock` (`MissingPhysicalAmount = waste.Amount - package.CurrentAmount`) | No DB writes; confirmation cannot supply missing physical stock |
| `waste.Amount <= package.CurrentAmount` and new/increased reservation shortfall | `ConfirmationRequired` (`Shortfalls` non-empty) | First direct-write slice performs no DB writes |
| `waste.Amount <= package.CurrentAmount` and no new/increased shortfall | `Committed` (`RemainingAmount = previous - waste.Amount`, `DeltaAmount = -waste.Amount`) | Commits even when `RemainingAmount == 0`; `ArchivedAt` stays `null` |

### 1.3. Schema Verification for `Waste`, Negative `AmountDelta`, and `CorrectionOfId`

Verified against [05-inventory.md](file:///D:/Projects/brewbotappfromscratch/docs/architecture/schema/modules/05-inventory.md#L231-L278) and [InventoryTransactionConfiguration.cs](file:///D:/Projects/brewbotappfromscratch/server/src/BrewBotApp.Infrastructure/Persistence/Configurations/Inventory/InventoryTransactionConfiguration.cs):
- `ck_inventory_transaction_value_kind`: allows `'Waste'` (`('Receipt', 'Purchase', 'BrewUsage', 'ManualAdjustment', 'Waste', 'Correction', 'Return', 'Other')`).
- `ck_inventory_transaction_nonzero` & `ck_inventory_transaction_value_amount_delta`: require `amount_delta <> 0` and `<> 'NaN'::numeric`; negative `-Amount` is valid.
- `ck_inventory_transaction_value_line_number`: `line_number >= 0`; `LineNumber = 0` with `uq_inventory_transaction_operation_line (user_id, operation_id, line_number)`.
- `correction_of_id`: nullable self-FK `(user_id, inventory_item_id, correction_of_id) -> (user_id, inventory_item_id, id)`. Must stay `null` for a fresh `INV-08` write-off (`correction_of_id` is reserved for correcting an erroneous earlier transaction such as `INV-16`).
- `ck_inventory_item_value_current_amount`: `current_amount >= 0`; `0` is valid and `ArchivedAt` remains `null` (explicit write-off to zero does not auto-archive).

---

## 2. Reserve Protection, Confirmation Boundary, and Physical-Loss Edge Case

### 2.1. Exact Comparison and Reuse of `InventoryReservationShortfallCalculator`

When `waste.Amount <= package.CurrentAmount`:
- Compute `previousAmount = package.CurrentAmount` and `projectedRemainingAmount = previousAmount - waste.Amount`.
- Load the exact same owner/unit snapshot as [InventoryBalanceRepository.cs](file:///D:/Projects/brewbotappfromscratch/server/src/BrewBotApp.Infrastructure/Repositories/InventoryBalanceRepository.cs):
  - If `package.CanonicalIngredientId is Guid canonicalId`: project all non-archived same-owner packages with `(canonicalId, package.InitialUnit)` (`Id`, `CurrentAmount`) and all active (`Status == "Active"`, `ReservedAmount > 0m`, `RequiredUnit == package.InitialUnit`) same-owner reservations bound to those pool packages or unbound (`InventoryItemId == null && CanonicalIngredientId == canonicalId`).
  - If unmapped (`CanonicalIngredientId == null`): project only active positive same-unit reservations bound to `package.Id`.
  - Do **not** subtract `FulfilledAmount` again (`ReservedAmount` already reflects remaining active reserve under `ck_inventory_reservation_accounting`: `fulfilled_amount + reserved_amount <= required_amount`), and do **not** filter out historical `ExpiresAt` timestamps.
- Call `InventoryReservationShortfallCalculator.Calculate(package.Id, package.CanonicalIngredientId, package.InitialUnit, previousAmount, projectedRemainingAmount, poolPackages, reservations)` ([InventoryReservationShortfallCalculator.cs](file:///D:/Projects/brewbotappfromscratch/server/src/BrewBotApp.Application/Inventory/Balances/InventoryReservationShortfallCalculator.cs)):
  - **Package-bound check:** `oldPkg = max(0, pinnedDemand - previousAmount)`, `newPkg = max(0, pinnedDemand - projectedRemainingAmount)`. Triggers if `newPkg > oldPkg`.
  - **Canonical-pool check:** for each pool package `p`, `free(p) = max(0, amount(p) - pinned(p))`. `oldPool = max(0, unboundDemand - sum(freeBefore))`, `newPool = max(0, unboundDemand - sum(freeAfter))`. Triggers if `newPool > oldPool`. Package-bound reservations reduce their own package's free contribution (`free(p)`) and are never double-counted into `unboundDemand`.
  - **Outcome rule for first executable slice:**
    - If `shortfalls.Count == 0`: proceed with atomic commit (`Status = Committed`).
    - If `shortfalls.Count > 0`: return `ConfirmationRequired` with `Shortfalls` (`Package` before `CanonicalPool`, sorted distinct `BrewPlanIds`, group `MissingAmount` without inventing a per-plan split), leaving `inventory_item`, `inventory_transaction`, `inventory_reservation`, and `domain_operation` untouched.

### 2.2. First Executable Slice vs Later Confirmation Slice

| Capability | First Direct-Write Slice (`APP-INV-WASTE-01`) | Later Confirmation Slice (`AwaitingConfirmation`) |
| --- | --- | --- |
| **Available stock without reserve impact** | Commits `-Amount` (`Waste`) atomically | Same (fast path without confirmation) |
| **Physical insufficiency (`Amount > CurrentAmount`)** | Returns `InsufficientPhysicalStock` (`MissingPhysicalAmount`); no DB writes | Same (confirmation cannot fabricate physical stock) |
| **Reserve shortage (`Shortfalls.Count > 0`)** | Returns noncommitting `ConfirmationRequired` identifying `Scope`, `MissingAmount`, and all participating `BrewPlanIds` | Creates `DomainOperationRow` (`Status = AwaitingConfirmation`, `ExpiresAt != null`, `ConfirmedPreviewHash`), `OperationExpectationRow`, `OperationStockLineRow`, and `OperationPlanImpactRow` |
| **Latest-plan preference & ties** | Not needed; returns group `BrewPlanIds` without per-plan allocation | Uses `ix_brew_plan_schedule (user_id, scheduled_on DESC, scheduled_at DESC, id)` ([04-recipes-plans.md](file:///D:/Projects/brewbotappfromscratch/docs/architecture/schema/modules/04-recipes-plans.md#L482)) to propose impacting the latest scheduled `Planned` plan; if dates are equal or `SchedulePrecision == 'Unscheduled'`, requires explicit user plan choice |
| **Preview lifetime, owner binding, and confirm recheck** | N/A (zero pending state in DB) | Must hold **no** DB transaction/lock while awaiting reply ([01-identity.md](file:///D:/Projects/brewbotappfromscratch/docs/architecture/schema/modules/01-identity.md#L370)); confirm checks actor `UserId`, `ExpiresAt`, `ConfirmedPreviewHash`, `ck_domain_operation_confirmation_evidence` (`ConfirmationSourceMessageId` XOR 32-byte `ConfirmationCallbackDigest`), re-acquires locks, re-verifies package/reservation versions & quantities (failing with stale-preview conflict if changed), then commits stock + `Waste` + any confirmed `ReservationEventRow` reductions |

### 2.3. Product Edge Case to Settle Before Adding Automatic Confirmation/Override

Unlike `BRE-04` (choosing whether to consume reserved hops for a different brew), `INV-08` ("Выбросил 30 г испорченного хмеля") frequently reports a **past physical loss** where the stock is already in the bin.
- **Alternative 1 (Reserve-protected confirmation — used in Slice 1 above):** Refuses direct commit (`ConfirmationRequired`) until the user sees the plan impact and confirms, avoiding unacknowledged shortfalls. *Trade-off:* until confirmed, the database still shows physically discarded stock as on hand.
- **Alternative 2 (Alert-only physical write-off, like `INV-07`):** If the stock is already physically lost, commit `-30 g` `Waste` immediately and return reservation shortage alerts without blocking the physical fact.
- **Impact on tests if Alternative 2 were later chosen:** Acceptance examples 3 and 5 (and the pre-existing deficit increase case) would expect `Status = Committed`, updated `CurrentAmount`, a persisted `-Amount` `Waste` row, and `WasReplayed = true` with stored `Shortfalls`, instead of noncommitting `ConfirmationRequired`.

---

## 3. Transaction Boundaries, Advisory Locks, and Immutable Relative Replay

### 3.1. Scoped Transaction and Lock Coordination

1. **Single Scoped Unit of Work:** Use `IUnitOfWork.BeginTransactionAsync`, `BrewBotDbContext`, and `TimeProvider` (UTC truncated to PostgreSQL microseconds: `utcTicks - (utcTicks % 10L)`).
2. **Lock Convention and Order:**
   - First: `InventoryWriteLocks.AcquireIdempotencyLockAsync(this.dbContext, ownerId, waste.IdempotencyKey, cancellationToken)` (`brewbot:inv-receipt:v1:{ownerId:N}:{idempotencyKey}`). Sharing the exact idempotency lock namespace across `RecordReceipt`, `CorrectPackageBalance`, and `RecordWaste` guarantees deterministic serialization whenever the same `(ownerId, IdempotencyKey)` collides across different operation kinds.
   - Second: Replay check on `DomainOperationRow` (`UserId == ownerId && IdempotencyKey == waste.IdempotencyKey`).
   - Third (new-write path only): `InventoryWriteLocks.AcquireOwnerStockLockAsync(this.dbContext, ownerId, cancellationToken)` (`brewbot:inv-stock:v1:{ownerId:N}`).
   - **Future Reservation Writers:** All upcoming reservation writers (`BrewPlan` `Draft -> Planned`, `BRE-04/05`, `BRE-18`) must acquire `InventoryWriteLocks.AcquireOwnerStockLockAsync(dbContext, ownerId)` in the same `idempotency -> owner stock` order so stock write-offs, balance corrections, and reservation mutations never observe torn pool snapshots.
3. **Optimistic Concurrency & Database Persistence:**
   - Load tracked `InventoryItemRow` (`UserId == ownerId && Id == waste.PackageId`). Reject `null` (`NotFound`), `ArchivedAt != null` (`Conflict("PackageId")`), unit mismatch (`InvalidRequest("Unit")`), and `ConcurrencyVersion == long.MaxValue || ConcurrencyVersion != waste.ExpectedConcurrencyVersion` (`Conflict("ExpectedConcurrencyVersion")`).
   - Check `waste.Amount > package.CurrentAmount` -> return `InsufficientPhysicalStock` (transaction disposes/rolls back cleanly, zero writes).
   - Compute `shortfalls` -> if non-empty, return `ConfirmationRequired` (transaction disposes/rolls back cleanly, zero writes).
   - Otherwise, set `package.CurrentAmount = previousAmount - waste.Amount` (so [BrewBotDbContext.AdvanceConcurrencyVersions()](file:///D:/Projects/brewbotappfromscratch/server/src/BrewBotApp.Infrastructure/Persistence/BrewBotDbContext.cs#L90-L114) enforces `WHERE concurrency_version = @OriginalValue` and increments `ConcurrencyVersion` + `UpdatedAt`), and add:
     - `DomainOperationRow` (`Kind = "RecordInventoryWaste"`, `Status = "Committed"`, `RequestHash`, `CommittedAt = committedAt`, `CreatedAt = committedAt`, `UpdatedAt = committedAt`, `ConcurrencyVersion = 1L`)
     - `InventoryTransactionRow` (`LineNumber = 0`, `Kind = "Waste"`, `AmountDelta = -waste.Amount`, `CorrectionOfId = null`, `OccurredAt = waste.OccurredAt`, `Reason = waste.Reason`, `CreatedAt = committedAt`)
     - `DomainAuditRow` (`EntityKind = "InventoryItem"`, `EntityId = package.Id`, `Action = "InventoryWasteRecorded"`, `Details = jsonb`, `CreatedAt = committedAt`)
   - Flush once (`SaveChangesAsync`), commit once (`CommitAsync`). Catch `DbUpdateConcurrencyException` as `Conflict("ExpectedConcurrencyVersion")`; catch `uq_domain_operation_idempotency` (`23505`) as `Conflict("IdempotencyKey")`. Propagate `CommitOutcomeUnknownException` to caller for safe fresh-scope retry.

### 3.2. Request Hash and Immutable Replay for a Relative Write-Off

- **Request Hash (`InventoryWasteRequestHash`):** Length-delimited UTF-8 lowercase SHA-256 over `"RecordInventoryWaste:v1"`, `PackageId`, normalized `Amount` (`"0.############################"` invariant), canonical `Unit`, `ExpectedConcurrencyVersion`, normalized `Reason`, and nullable normalized `OccurredAt` (in that order). Equivalent inputs like `30 g` and `0.030 kg` hash identically; `IdempotencyKey`, `ownerId`, and server `CommittedAt` stay outside the hash.
- **Why Replay Needs Audit Snapshot Recovery:** Because `RecordInventoryWasteCommand` supplies a **relative** deduction (`30 g`) rather than an absolute remaining balance, neither `RequestHash` nor `InventoryTransactionRow.AmountDelta` (`-30 g`) preserves `PreviousAmount` (`100 g`) and `RemainingAmount` (`70 g`) after subsequent stock changes (`INV-07` or another `INV-08`).
- **Schema-Compliant Replay Storage (`domain_audit.details`):**
  - Store a versioned JSONB snapshot in `DomainAuditRow.Details`:
    ```json
    {
      "schemaVersion": 1,
      "previousAmount": 100,
      "remainingAmount": 70
    }
    ```
  - Primary stock and ledger facts remain in `inventory_item` and `inventory_transaction` (`Details` is strictly supplementary audit/replay provenance per [01-identity.md](file:///D:/Projects/brewbotappfromscratch/docs/architecture/schema/modules/01-identity.md#L546)).
  - **Replay Validation Rules (`InvalidData` on `IdempotencyKey` when damaged):**
    - `CommittedAt is null` or `ExpectedConcurrencyVersion == long.MaxValue` -> `InvalidData`
    - Not exactly 1 `InventoryTransactionRow` (`UserId == ownerId && OperationId == op.Id && LineNumber == 0 && Kind == "Waste" && InventoryItemId == waste.PackageId`) joined to `InventoryItemRow.InitialUnit` -> `InvalidData`
    - `AmountDelta >= 0m` (must be strictly negative for `Waste`), `AmountDelta != -waste.Amount`, `InitialUnit != waste.Unit`, `decimal.Round(AmountDelta, 6) != AmountDelta`, or fractional `AmountDelta` when `InitialUnit == "each"` -> `InvalidData`
    - Not exactly 1 `DomainAuditRow` (`EntityKind == "InventoryItem" && EntityId == waste.PackageId && Action == "InventoryWasteRecorded"`) with valid JSONB `schemaVersion == 1`, `previousAmount` and `remainingAmount` in `[0, 999999999999.999999]` (and integral for `each`), and exact equality `previousAmount - remainingAmount == -AmountDelta` -> `InvalidData`
    - Does **not** depend on live `package.CurrentAmount`, `package.ConcurrencyVersion`, `package.ArchivedAt`, or live `InventoryReservationRow`s.

---

## 4. Proposed Write Scope, Tool Cards, and Test Plan

### 4.1. Proposed Implementation File Allowlist

| Layer | Action | Proposed Paths |
| --- | --- | --- |
| Application | Add | `server/src/BrewBotApp.Application/Inventory/Models/Commands/RecordInventoryWasteCommand.cs`, `PreparedInventoryWaste.cs` |
| Application | Add | `server/src/BrewBotApp.Application/Inventory/Models/Results/RecordInventoryWasteResult.cs`, `RecordInventoryWasteStatus.cs` |
| Application | Add | `server/src/BrewBotApp.Application/Inventory/IInventoryWasteRepository.cs` |
| Application | Add | `server/src/BrewBotApp.Application/Inventory/Waste/IInventoryWasteCommands.cs`, `InventoryWasteCommands.cs`, `InventoryWasteRequestHash.cs` |
| Application | Reuse unchanged | `InventoryReceiptQuantity.cs` (normalization), `InventoryReservationShortfallCalculator.cs` (shortfalls), `InventoryBalanceShortfall.cs` |
| Infrastructure | Add | `server/src/BrewBotApp.Infrastructure/Repositories/InventoryWasteRepository.cs` |
| Infrastructure | Reuse unchanged | `InventoryWriteLocks.cs` (shared idempotency + owner stock advisory locks) |
| Infrastructure | Modify | `server/src/BrewBotApp.Infrastructure/DependencyInjection.cs` (add `IInventoryWasteCommands` and `IInventoryWasteRepository` scoped registrations only) |
| Unit Tests | Add | `server/tests/BrewBotApp.Application.Tests/Inventory/InventoryWasteCommandsTests.cs` |
| Infra Tests | Add | `server/tests/BrewBotApp.Infrastructure.Tests/InventoryWasteRegistrationTests.cs`, `Repositories/InventoryWasteReplayTests.cs` |
| Postgres Tests | Add | `server/tests/BrewBotApp.Postgres.IntegrationTests/Commands/InventoryWasteDatabaseTests.cs` |
| Tool Docs | Add / Modify | `docs/agent-tools/inventory/waste.md` (future `inventory_record_waste` card), `docs/agent-tools/README.md` (link new card only; existing `inventory_record_receipt` and `inventory_correct_package_balance` cards unchanged) |

### 4.2. Targeted Integration Selection & Persistent GET Impact

- **Affected Persistent GET Scenarios:** **Zero.** Existing [InventoryQueries.cs](file:///D:/Projects/brewbotappfromscratch/server/src/BrewBotApp.Application/Inventory/Queries/InventoryQueries.cs), [InventoryPackageQueries.cs](file:///D:/Projects/brewbotappfromscratch/server/src/BrewBotApp.Application/Inventory/Packages/InventoryPackageQueries.cs), and [InventoryReservationQueries.cs](file:///D:/Projects/brewbotappfromscratch/server/src/BrewBotApp.Application/Inventory/Reservations/InventoryReservationQueries.cs) remain untouched and already expose `CurrentAmount`, `ConcurrencyVersion`, and active reserves. All new snapshot queries exist solely inside `InventoryWasteRepository`.
- **Mutating PostgreSQL Verification:** Requires explicit per-task authorization on an owned disposable lease via `OwnedPersistenceFixture` and `BrewBotApp.TestSupport` cleanup (`dotnet ... BrewBotApp.TestSupport.dll cleanup --report ...`) under [2026-10-11-targeted-integration-tests.md](file:///D:/Projects/brewbotappfromscratch/docs/decisions/2026-10-11-targeted-integration-tests.md).

### 4.3. Test-First Verification Matrix (Acceptance Examples & Coverage)

| Scenario | Test Layer | Expected Outcome & Concrete Proof |
| --- | --- | --- |
| 1. Package `100 g`, `60 g` pinned to plan A, write off `30 g` | Postgres (`InventoryWasteDatabaseTests`) + Unit (`InventoryReservationShortfallCalculatorTests`) | `Status = Committed`, `PreviousAmount = 100`, `RemainingAmount = 70`, `DeltaAmount = -30`, 1 `Waste` row (`LineNumber = 0`, `CorrectionOfId = null`, exact `Reason`), `ConcurrencyVersion +1`, Plan A reserve `60 g` untouched; `GetPackageAsync`/`GetDetailedAsync` show `70 g` |
| 2. Package `100 g`, `60 g` pinned to plan A, write off `40 g` | Postgres + Unit | `Status = Committed`, `RemainingAmount = 60`, `DeltaAmount = -40`; exact equality with reserve produces no shortage |
| 3. Package `100 g`, `60 g` pinned to plan A, write off `50 g` | Postgres + Unit | `Status = ConfirmationRequired`, `Shortfalls = [Package(10 g, [A])]`, `RemainingAmount = null`, zero DB writes, package remains `100 g` / version unchanged, Plan A reserve unchanged |
| 4. Package `100 g`, `60 g` pinned to plan A, write off `110 g` | Postgres | `Status = InsufficientPhysicalStock`, `PreviousAmount = 100`, `RequestedAmount = 110`, `MissingPhysicalAmount = 10`, zero DB writes, balance/reserve/ledger unchanged |
| 5. Pool: P1 `100 g` (`40 g` pinned), P2 `70 g` (`30 g` pinned), unbound B `60 g` & C `30 g`; write off `20 g` from P1 | Postgres + Unit | `Status = ConfirmationRequired`, `Shortfalls = [CanonicalPool(10 g, [B, C])]` sorted without per-plan split, zero DB writes |
| 6. Exclusion filters: foreign `100 g` package, archived `100 g` package, active `100 ml` package, different `CanonicalIngredientId`, inactive (`Released`) reservations | Postgres + Unit | None offsets the `10 g` pool shortage in scenario 5; inactive/wrong-canonical/wrong-unit/foreign rows ignored |
| 7. Package `30 g` free, no reserves, write off `30 g` | Postgres | `Status = Committed`, `RemainingAmount = 0`, `DeltaAmount = -30`, `ArchivedAt == null` (no auto-archive) |
| 8. Replay in equivalent units (`0.030 kg` after `30 g`) after later stock correction/archive; conflicting intent or cross-kind key reuse | Postgres + Infra (`InventoryWasteReplayTests`) | Replay returns original `PreviousAmount = 100`, `RemainingAmount = 70`, `DeltaAmount = -30`, `WasReplayed = true`, preserves later balance, appends 0 rows; different intent or key shared with `RecordInventoryReceipt`/`CorrectInventoryPackageBalance` returns `Conflict("IdempotencyKey")` |
| 9. Concurrent same-version write-offs (different keys), concurrent same-key race, and flush/pre-commit failure rollback + retry | Postgres (`CommitBarrierInterceptor`, `LockAttemptObserverInterceptor`, `FailBeforeCommitInterceptor`) | Same-version race yields 1 commit + 1 `Conflict("ExpectedConcurrencyVersion")`; same-key race yields 1 commit + 1 `WasReplayed = true` and 1 ledger row; pre-commit failure leaves 0 rows and fresh-scope retry succeeds |
| 10. Partially fulfilled reserve (`Required = 100`, `Fulfilled = 40`, `Reserved = 60`) & increased pre-existing deficit (`50 g` on hand, `60 g` pinned, write off `20 g`) | Postgres + Unit | Partial fulfillment uses `ReservedAmount = 60` (`40 g` -> `Committed`, `41 g` -> `ConfirmationRequired` with `1 g` shortage); worsened deficit (`10 -> 30 g`) triggers `ConfirmationRequired` with `30 g` shortage |
| 11. Auth/validation precedence, malformed keys/GUIDs/reasons, literal `0`/underflow/`each`, `OccurredAt` microsecond normalization, hash equivalence, actor/token propagation, DI scoping | Unit (`InventoryWasteCommandsTests`) + Infra (`InventoryWasteRegistrationTests`) | Exact error precedence, zero repo calls on rejection, `CommitOutcomeUnknownException` propagation, scoped DI validation |
| 12. Corrupt replay history (`previous - remaining != -delta`, `> 999999999999.999999`, fractional `each`, missing/corrupt `details`, missing `CommittedAt`) | Infra (`InventoryWasteReplayTests`) | Returns `Failure(InvalidData, "IdempotencyKey")` |

*(In-repo fixture & cleanup paths: `OwnedPersistenceFixture`, `UnitOfWorkDatabaseTests.CreateInventoryGraph`/`RecipePlanGraph` or `SeedOwnerCanonicalAndPlanInfrastructureAsync` from [InventoryBalanceDatabaseTests.cs](file:///D:/Projects/brewbotappfromscratch/server/tests/BrewBotApp.Postgres.IntegrationTests/Commands/InventoryBalanceDatabaseTests.cs), and `BrewBotApp.TestSupport` `cleanup --report` under `.artifacts/inventory-waste/<runId>/`.)*

---

## 5. Verification, Status, and Cleanup

- **Commands run (read-only checks only):**
  - Inspected control files and git state (`git branch --show-current` -> `feat/application`, `git rev-parse HEAD` -> `023dbe340a8a6b57c0b624b96191ec563e359346`, `git status --short`).
  - Read all referenced specs, schemas, decisions, acceptance reports, and inventory Application/Infrastructure source files.
  - Executed `git diff --check` (after writing this report, before publishing `RESULT`).
- **Scope & Preservation:** No source files, tests, schemas, fixtures, or existing reports were modified; no builds, tests, or database connections were executed. No temporary `.artifacts/` files remain.
- **Confirmation:** All task commands and writes have stopped prior to publishing `RESULT` with `commands_stopped=true`.
