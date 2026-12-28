# Design Spec: Slice 7B — BrewSession Actual Ingredient Usage, Stock/Reservation Effects, Corrections, Forecast & Timeline (`BRE-04`, `BRE-05`, `BRE-06`, `BRE-12`, `BRE-21`)

**Date:** 2026-12-14
**Branch:** `feat/application`
**Status:** Approved for Slice 7B Implementation
**Authoritative Inputs:**
- [Architecture Spec](../../requirements/ai_first_homebrewing_architecture_spec.md) (§§10–13, 39–40, 69, 80–82, Example E, Invariants 2–3, 6–7, 10, 14–15)
- [Product Clarifications](../../decisions/2026-10-07-product-clarifications.md) (sections: Остатки и фактический расход, Самостоятельные изменения склада, Отмена и завершение, Ингредиенты без Canonical)
- [User Command Catalog](../../planning/2026-10-09-user-command-catalog.md) (`BRE-04`, `BRE-05`, `BRE-06`, `BRE-12`, `BRE-21`)
- [Schema Module 06 (Brewing)](../../architecture/schema/modules/06-brewing.md)
- [Schema Module 05 (Inventory)](../../architecture/schema/modules/05-inventory.md)
- [Schema Module 01 (Identity)](../../architecture/schema/modules/01-identity.md)
- [Targeted Integration Policy](../../decisions/2026-10-11-targeted-integration-tests.md)

---

## 1. Scope & Boundary

Slice 7B implements actual ingredient usage tracking, stock/reservation coupling, audited corrections (including `Completed` and `Cancelled` sessions), standalone transaction association, actual-composition forecasting, and session event/usage history:

| Intent | Service & Method | Kind | Scope |
| --- | --- | --- | --- |
| `BRE-04` | `IBrewSessionUsageCommands.RecordIngredientUsageAsync` | Write | Records `Tracked` (physical `InventoryItem` deduction, `InventoryTransaction(Kind = "BrewUsage")`, `UsageLedgerAllocation(Kind = "StockEffect")`) or `AssumedAvailable` (policy-backed, no stock change) usage; fulfills own-plan `InventoryReservation`; enforces physical shortage gate, cross-plan impact confirmation (preferring latest scheduled plan), and terminal session confirmation (`Completed`/`Cancelled`); emits warnings (`ExpiredPackage`, `UnknownHopAlphaAcid`, `UnmappedCanonical`). |
| `BRE-05` | `IBrewSessionUsageCommands.CorrectIngredientUsageAsync` | Write | Creates immutable `BrewUsageRevision` (`RevisionNumber + 1`) or voids usage (`IsVoid = true, Amount = 0m`) or atomically swaps tracked package (void old + create new); adjusts stock by delta via `InventoryTransaction(Kind = "Correction")` + `UsageLedgerAllocation(Kind = "StockEffect")` or emits `UsageLedgerAllocation(Kind = "ReverseAssociation")` without returning stock for `Associate`-backed usage; preserves `Completed`/`Cancelled` status and frozen `BrewPlan`. |
| `BRE-06` | `IBrewSessionUsageCommands.AssociateStandaloneTransactionAsync` | Write | Links an existing outgoing standalone `InventoryTransaction` (e.g., `ManualAdjustment`/`Waste`/`Correction`/`Other`) to a `BrewSession` via `UsageLedgerAllocation(Kind = "Associate")` after explicit `ConfirmAssociation = true`, fulfilling own-plan reservation if matched, with zero `InventoryItem.CurrentAmount` mutation and zero new `InventoryTransaction`. |
| `BRE-12` | `IBrewSessionAnalysisQueries.ForecastActualCompositionAsync` | Read | Read-only (`AsNoTracking()`) forecast from non-void current `BrewUsageRevision`s using `IBrewRecipeAndBatchCalculator.RecalculateBatchForGrainBillChange` and `CalculateRecipeSummary` without modifying `BrewPlan` or `RecipeVersion`. |
| `BRE-21` | `IBrewSessionAnalysisQueries.ListSessionTimelineAsync` | Read | Read-only (`AsNoTracking()`) paginated chronological `BrewEvent` timeline (`CreatedAt ASC, Id ASC`) and per-usage revision + `UsageLedgerAllocation` history. |

### Explicit Exclusions
- `BRE-13`..`BRE-18` (fermentation/packaging stages, `BrewEquipmentUse` occupancy, packaging entries, session completion & cancellation) -> **Slice 7C**.
- `MES-01`..`MES-09` and `NTF-01`..`NTF-05` -> **Slices 8–9**.
- Existing positional signatures of `IBrewSessionQueries`, `IBrewSessionProgressQueries`, `IBrewSessionLifecycleCommands`, `IBrewSessionStepCommands`, `BrewSessionDetails`, `BrewSessionActualIngredient`, `BrewSessionActualStep`, and `BrewSessionEventSummary` remain **unchanged**.

---

## 2. Behavioral Rules & Invariants

1. **Actor, Ownership & Mutation Permission:**
   - Commands use `ICommandAccessService.CheckMutationAccess()`: `UserId == Guid.Empty` -> `AuthenticationRequired`, `!CanMutateDomain` -> `PermissionDenied` (`Field = null`).
   - Queries use `IQueryAccessService.CheckAccess()`: `CanMutateDomain == false` is allowed for reads.
   - All entities (`BrewSession`, `InventoryItem`, `InventoryTransaction`, `InventoryReservation`, `IngredientStockPolicy`, `BrewPlanIngredient`) are scoped by `UserId == ownerId`. Missing or cross-owner entities return `NotFound`.
2. **Physical Shortage vs Cross-Plan Reservation Impact (`BRE-04`, `BRE-05`):**
   - Insufficient physical `InventoryItem.CurrentAmount` returns `BrewIngredientUsageOperationStatus.InsufficientPhysicalStock` with `MissingPhysicalAmount` and `AvailablePhysicalAmount` and zero DB writes.
   - When physical stock suffices, own-plan reservation fulfillment is computed first (`FulfilledAmount += f`, `ReservedAmount -= r`, `Status = "Fulfilled"` if `newFulfilled == required`).
   - Remaining free pool after own fulfillment is checked against OTHER active plans (`r.BrewPlanId != session.BrewPlanId`). If impacted and `!ConfirmCrossPlanReservationImpact`, returns `ConfirmationRequired` with `AffectedPlans` sorted by latest scheduled date DESC (`ScheduledAt ?? ScheduledOn midnight UTC`, nulls last, tie-break `BrewPlanId`). If the top plans tie on scheduled date or all top impacted plans have unknown dates, `RequiresTargetPlanClarification = true` and `ProposedAffectedPlanId = null`.
   - On confirmed cross-plan impact, reduces affected other-plan `InventoryReservation.ReservedAmount`, logs `ReservationEventRow` and `OperationPlanImpactRow`, and keeps `Status = "Active"` (preserving `RequiredAmount` and allowing `GetPlanCoverageAsync` to continue reporting the active deficit).
3. **Terminal Session Gate (`Completed` / `Cancelled`):**
   - Mutating `BRE-04`, `BRE-05`, or `BRE-06` on a `Completed` or `Cancelled` non-archived session requires `ConfirmTerminalSessionMutation == true` (otherwise returns `ConfirmationRequired` with `RequiresTerminalSessionConfirmation = true` and zero writes).
   - Terminal status, `CompletedAt`, `CancelledAt`, and frozen `BrewPlan` remain unchanged. `BrewSession.CurrentCalculationId` is cleared (`null`) on any committed usage change, and `BrewSession.ConcurrencyVersion` advances `+1`.
4. **Two-Phase NOT DEFERRABLE FK Compliance:**
   - `fk_brew_ingredient_usage_user_id_id_current_revision_id` is `NOT DEFERRABLE`.
   - New `BrewIngredientUsageRow` is inserted with `CurrentRevisionId = null` alongside `BrewUsageRevisionRow` (`RevisionNumber = 1`), flushed via `SaveChangesAsync`, and updated in Phase 2 to `CurrentRevisionId = revision.Id` with `dbContext.SuppressConcurrencyVersionAdvance()` so `ConcurrencyVersion` stays `1L`.
5. **DB CHECK Constraints:**
   - `ck_brew_usage_revision_amount_void`: `(is_void AND amount = 0) OR (NOT is_void AND amount > 0)`.
   - `ck_usage_ledger_allocation_reversal`: `(kind = 'ReverseAssociation') = (reverses_id IS NOT NULL)` and `consumed_delta <> 0`.
   - `ck_inventory_reservation_accounting`: `fulfilled_amount + reserved_amount <= required_amount` and `ck_inventory_reservation_inactive`: `status = 'Active' OR reserved_amount = 0`.
   - `ck_brew_ingredient_usage_tracking`: `(stock_mode = 'Tracked') = (inventory_item_id IS NOT NULL)`.
   - `ck_brew_usage_revision_extract_basis` / `ck_brew_usage_revision_concentration_basis` / `ck_brew_usage_revision_density_positive`.
6. **Clean Rollback on Early Exits:**
   - Use `await transaction.RollbackCleanAsync(ct)` only for clean exits before changes or flush,
     including non-writing previews and shortage gates. After a domain flush, preserve a recalculation
     failure and let transaction disposal roll back. A failed flush already triggers rollback in
     `EfUnitOfWork`; never roll back twice. Retry failed writes in a fresh scope.

---

## 3. Locking, Concurrency & Idempotency

- **Global Advisory Lock Ordering (Deadlock-Free):**
  1. `InventoryWriteLocks.AcquireIdempotencyLockAsync(dbContext, ownerId, idempotencyKey, ct)`
  2. `InventoryWriteLocks.AcquireOwnerStockLockAsync(dbContext, ownerId, ct)` *(for Tracked & Associate)*
  3. `BrewPlanWriteLocks.AcquireOwnerPlanLockAsync(dbContext, ownerId, ct)` *(when touching reservations)*
  4. `BrewSessionWriteLocks.AcquireOwnerSessionLockAsync(dbContext, ownerId, ct)`
- **Idempotency:** Canonical SHA-256 `RequestHash` with `-0m` normalized to `0m` and UTC microsecond timestamp truncation. Replay validates `(Status == "Committed", Kind, RequestHash)` and reconstructs `BrewIngredientUsageOperationResult` from `DomainAuditRow` (`EntityKind = "BrewSession"`).
- **Optimistic Concurrency:** Checks `ExpectedSessionConcurrencyVersion` (and optional `ExpectedUsageConcurrencyVersion`, `ExpectedPackageConcurrencyVersion`, `ExpectedReplacementPackageConcurrencyVersion`); advances `BrewSession.ConcurrencyVersion + 1`, `InventoryItem.ConcurrencyVersion + 1`, `InventoryReservation.ConcurrencyVersion + 1`, and `BrewIngredientUsage.ConcurrencyVersion + 1` where modified.

---

## 4. Verification Plan

- **Application TDD (`RED -> GREEN`):** `BrewSessionReservationImpactCalculatorTests`, `BrewSessionActualForecastCalculatorTests`, `BrewSessionUsageCommandsTests`, `BrewSessionAnalysisQueriesTests`.
- **Infrastructure Tests:** `BrewSessionSlice7BRegistrationTests`, `BrewSessionAnalysisReadRepositoryTests` (`.ToQueryString()` + filters + ordering), `BrewSessionUsageWriteReplayTests` (all behavioral paths, Example E, void/Associate reversal, package replacement, terminal gate, clean rollback, lock order, replay).
- **Targeted Persistent GET Integration Tests:** `BrewSessionAnalysisReadTests` (`sessions.forecast`, `sessions.timeline`) against `inventory-history-v1` (with honest disclosure if any table lacks `GRANT SELECT` on the read-only role).
- **PostgreSQL Command Integration Tests:** `BrewSessionSlice7BDatabaseTests` compiled in `BrewBotApp.Postgres.IntegrationTests` (execution deferred per [Targeted Integration Policy](../../decisions/2026-10-11-targeted-integration-tests.md)).
