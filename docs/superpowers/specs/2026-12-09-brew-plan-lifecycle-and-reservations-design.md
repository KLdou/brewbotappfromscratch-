# Design Spec: BrewPlan Lifecycle, Scheduling, Reservations, Coverage & Retry (`PLN-05`, `PLN-11`, `PLN-12`, `PLN-13`, `PLN-15`, `PLN-17`, `ArchivePlan`)

**Date:** 2026-12-09
**Branch:** `feat/application`
**Status:** Approved for Slice 6B Implementation
**Authoritative Inputs:**
- [Architecture Spec](../../requirements/ai_first_homebrewing_architecture_spec.md) (§§12, 34–36, Example A)
- [Product Clarifications](../../decisions/2026-10-07-product-clarifications.md)
- [User Command Catalog](../../planning/2026-10-09-user-command-catalog.md) (`PLN-05`, `PLN-11`, `PLN-12`, `PLN-13`, `PLN-15`, `PLN-16`, `PLN-17`)
- [UI Read Models](../../architecture/2026-10-07-ui-read-models.md)
- [Schema Module 04 (Recipes & Plans)](../../architecture/schema/modules/04-recipes-plans.md)
- [Schema Module 05 (Inventory & Reservations)](../../architecture/schema/modules/05-inventory.md)
- [Targeted Integration Policy](../../decisions/2026-10-11-targeted-integration-tests.md)

---

## 1. Scope & Boundary

Slice 6B completes Stage 1 (`Этап = 1`) of **Section 8 (Planning & Reservations)** of the user command catalog:

| Intent | Service & Method | Kind | Scope |
| --- | --- | --- | --- |
| `PLN-11` | `IBrewPlanReservationQueries.GetPlanCoverageAsync` | Read / Calc | Computes per-ingredient requirements, physical stock, active reservations (this plan vs other plans), truly free stock, and deficits/shortfalls for any plan (`Draft`..`Completed`) and selected revision without mutating state. |
| `PLN-13` | `IBrewPlanReservationQueries.GetPlanReservationsAsync` | Read | Lists `inventory_reservation` rows for a specific plan (active and optionally inactive `Fulfilled`/`Released`/`Cancelled`), with joined plan ingredient identity/name, optional `InventoryItem` summary, computed `DeficitAmount`, and optional `reservation_event` history (`IncludeEvents`). |
| `PLN-05`, `PLN-16` | `IBrewPlanLifecycleCommands.SchedulePlanAsync` | Write | Assigns or reschedules (`Unscheduled`, `Date`, `Instant`) a `Draft` or `Planned` (including overdue `Planned`) plan, resolving omitted `ScheduleTimeZone` from `UserSettingsRow.TimeZone` (`"UTC"` fallback) and preserving existing reservations. |
| `PLN-12` | `IBrewPlanLifecycleCommands.ConfirmPlanAsync` | Write | Transitions `Draft -> Planned` in one atomic transaction, creating `inventory_reservation` (`Status = "Active"`) and `reservation_event` rows for all `Tracked` ingredients, allocating up to available unreserved physical stock and recording shortages (`ReservedAmount < RequiredAmount`, including `0m`) without blocking confirmation and without decreasing `InventoryItem.CurrentAmount`. |
| `PLN-15`, `PLN-16` | `IBrewPlanLifecycleCommands.CancelPlanAsync` | Write | Cancels an unstarted (`Draft` or `Planned`, `FrozenRevisionId == null`) plan -> `Status = "Cancelled"`, releasing all `Active` reservations (`Status = "Cancelled"`, `ReservedAmount = 0m`) and recording negative-delta `reservation_event` rows (`Reason ?? "PlanCancelled"`). |
| `PLN-17` | `IBrewPlanLifecycleCommands.RetryPlanAsync` | Write | Creates a new `Draft` plan (`Status = "Draft"`, `SchedulePrecision = "Unscheduled"`, `ConcurrencyVersion = 1L`, `RevisionNumber = 1`) cloned from the latest/frozen revision of a `Cancelled` plan (ingredients, steps, equipment snapshots, water groups/additions), returning live `EquipmentWarnings` without modifying the cancelled plan or reserving stock. |
| Lifecycle | `IBrewPlanLifecycleCommands.ArchivePlanAsync` | Write | Archives a non-active plan (`Status` in `Draft`, `Cancelled`, `Completed`) by setting `ArchivedAt = now`. Rejects `Planned` (must cancel via `PLN-15` first so active reservations are not orphaned) and `Started`. |

### Explicit Exclusions
- `PLN-14` (explicit manual reservation edit/redistribution across plans), `PLN-18`/`PLN-20` (editing composition of an already `Planned` plan), `PLN-19` (composite prep summary), `PLN-21` (pinning a specific canonical package) remain `?` candidates in the catalog and are excluded from Slice 6B.
- `BRE-01` (starting a `BrewSession`, freezing `FrozenRevisionId`/`FrozenAt`) belongs to Section 9 (Slice 7).

---

## 2. Behavioral Rules & Invariants

1. **Actor & Ownership Isolation:**
   - All queries use `IQueryAccessService.CheckAccess` (`AuthenticationRequired` when empty).
   - All commands use `IApplicationActorContext.UserId` (`AuthenticationRequired` when empty).
   - All queries and commands scope `BrewPlan`, `BrewPlanRevision`, `InventoryItem`, `InventoryReservation`, `Equipment`, and `UserSettings` by `UserId == ownerId`. Missing or cross-owner IDs return `NotFound`.
2. **Schedule Constraint Compliance (`PLN-05`, `ck_brew_plan_schedule`):**
   - `SchedulePrecision` normalizes case-insensitively to `"Unscheduled"`, `"Date"`, or `"Instant"`.
   - `"Unscheduled"`: `ScheduledOn`, `ScheduledAt`, and `ScheduleTimeZone` must all be `null`.
   - `"Date"`: `ScheduledOn` is required (`!= null`); `ScheduledAt` must be `null`; `ScheduleTimeZone` is validated as `"UTC"` or IANA ID (`TimeZoneInfo.TryConvertIanaIdToWindowsId`, max 100 chars) if provided, or resolved from `UserSettingsRow.TimeZone` (`"UTC"` fallback) in the repository when omitted.
   - `"Instant"`: `ScheduledAt` is required (`!= null`, normalized to UTC); `ScheduleTimeZone` is validated or resolved as above; if `ScheduledOn` is `null`, it is derived from `ScheduledAt.Value` converted into the resolved `TimeZoneInfo` (or UTC if system lacks timezone data, though Windows/ICU maps IANA IDs).
   - Allowed plan statuses: `"Draft"` or `"Planned"` (`FrozenRevisionId == null`, `ArchivedAt == null`). Overdue `Planned` plans remain reschedulable (`PLN-16`), and reservations are untouched (`ExpiresAt` remains `null` / unchanged).
3. **Reservation Allocation Rules (`PLN-12`):**
   - `AssumedAvailable` plan ingredients (`StockMode == "AssumedAvailable"`) do **not** create `inventory_reservation` rows (`ck_inventory_reservation` is only for tracked inventory requirements).
   - `Tracked` canonical ingredients (`CanonicalIngredientId != null`) create **unbound** reservations (`InventoryItemId = null`, `CanonicalIngredientId = ing.CanonicalIngredientId`) against the pool of non-archived `InventoryItem` rows matching `(ownerId, CanonicalIngredientId, InitialUnit == ing.Unit)`.
   - `Tracked` unmapped ingredients (`CanonicalIngredientId == null`) MUST have `UnmappedPackageId != null` (`ck_brew_plan_ingredient_unmapped_tracked`) and create **package-bound** reservations (`CanonicalIngredientId = null`, `InventoryItemId = ing.UnmappedPackageId`).
   - Free stock calculation prevents double-counting across:
     - Existing `Active` reservations (`ReservedAmount > 0m`) on other plans (including package-bound reservations on packages within a canonical pool, AND unbound canonical reservations if an unmapped package was later mapped via `INV-13`).
     - Earlier lines of the **same** plan being confirmed in `Position ASC, Id ASC` order!
   - For `RequiredUnit == "each"`, amounts are validated/truncated to whole integers (`ck_inventory_reservation_count`).
   - Shortfalls never block `Draft -> Planned`: an `InventoryReservationRow` is still created with `Status = "Active"`, `RequiredAmount = ing.Amount`, `FulfilledAmount = 0m`, `ReservedAmount = allocated` (even `0m`), `ExpiresAt = null`, `ConcurrencyVersion = 1L`, plus a `ReservationEventRow` (`ReservedDelta = allocated`, `FulfilledDelta = 0m`, `Reason = allocated > 0m ? "PlanConfirmed" : "PlanConfirmedShortfall"`).
   - `InventoryItem.CurrentAmount` is **never** modified by reservation creation or release.
4. **Coverage Projection (`PLN-11`):**
   - Read-only; zero DB writes, zero `ChangeTracker` entries.
   - Supports any plan status (`Draft`, `Planned`, `Started`, `Cancelled`, `Completed`) and optional `RevisionId` (`null` -> `CurrentRevisionId`).
   - Mirrors `INV-13` canonical/unmapped pool coupling: when an unmapped `UnmappedPackageId` has since been mapped to a `CanonicalIngredientId`, sibling packages and unbound canonical reservations for that canonical ingredient are included in `ReservedByOtherPlansAmount`, `FreeStockAmount`, sequential Draft simulation, and `PhysicalBackingShortfallAmount`.
   - For `Draft` (or revisions without active reservations and non-`Fulfilled` lines), sequentially tracks remaining unreserved stock in `Position ASC, Id ASC` order across duplicate or `INV-13`-coupled ingredient lines in the same plan (truncating `"each"` quantities to whole integers) so total shortfall matches `ConfirmPlanAsync`.
   - Lines whose reservation is `Status == "Fulfilled"` (or `FulfilledAmount >= RequiredAmount`) yield `ShortfallAmount = 0m` and `PhysicalBackingShortfallAmount = 0m` without deducting Draft free stock.
   - For `Planned`/`Started` with active reservations, uses `Deficit = max(0m, RequiredAmount - FulfilledAmount - ReservedAmount)` and evaluates `PhysicalBackingShortfallAmount` cumulatively in `Position ASC, Id ASC` order against remaining unreserved physical backing (`max(0m, TotalPhysicalAmount - ReservedByOtherPlansAmount)`) across active lines of the same plan if stock was manually depleted below active reservations.
5. **Cancellation & Release (`PLN-15`):**
   - Only `"Draft"` or `"Planned"` plans with `FrozenRevisionId == null` and `ArchivedAt == null` can be cancelled via `CancelPlanAsync`.
   - Sets `BrewPlan.Status = "Cancelled"` (leaving `FrozenRevisionId = null`, `FrozenAt = null`).
   - Transitions all `Active` `InventoryReservationRow`s for `plan.Id` to `Status = "Cancelled"`, `ReservedAmount = 0m`, `UpdatedAt = now`, `ConcurrencyVersion += 1`, and inserts `ReservationEventRow` with `ReservedDelta = -previousReserved`, `FulfilledDelta = 0m`, `Reason = normalizedReason ?? "PlanCancelled"`.
6. **Retry Cancelled Brew (`PLN-17`):**
   - Requires `sourcePlan.Status == "Cancelled"`. Respects `AllowArchivedSource` (`false` by default -> `Conflict("ArchivedAt")` if archived; `true` allows cloning an archived cancelled plan).
   - Creates a brand-new `BrewPlan` (`Status = "Draft"`, `SchedulePrecision = "Unscheduled"`, `FrozenRevisionId = null`, `ConcurrencyVersion = 1L`) and `RevisionNumber = 1` cloning all ingredients, steps (in topological depth waves), equipment snapshots (evaluating live `EquipmentWarnings`), water groups, and water additions from `sourcePlan.CurrentRevisionId`.
   - Never modifies the cancelled `sourcePlan` and creates zero reservations.
7. **Archive Plan (`ArchivePlanAsync`):**
   - Requires `ArchivedAt == null` (`Conflict("ArchivedAt")`) and `Status` in `{"Draft", "Cancelled", "Completed"}` (`Conflict("Status")` for `"Planned"` or `"Started"`).

---

## 3. Locking, Concurrency & Idempotency

- **Global Advisory Lock Ordering (Deadlock-Free):**
  All commands follow the strict total order:
  1. `InventoryWriteLocks.AcquireIdempotencyLockAsync(dbContext, ownerId, idempotencyKey)`
  2. `InventoryWriteLocks.AcquireOwnerStockLockAsync(dbContext, ownerId)` *(only for stock/reservation-mutating commands: `ConfirmPlanAsync`, `CancelPlanAsync`)*
  3. `BrewPlanWriteLocks.AcquireOwnerPlanLockAsync(dbContext, ownerId)`
- **Idempotency & Replay:**
  - Every command computes a canonical SHA-256 `RequestHash` via `BrewPlanRequestHashWriter`.
  - Replay checks `DomainOperationRow` by `(UserId, IdempotencyKey)`, verifies `(Status == "Committed", Kind, RequestHash)`, and reconstructs the exact result from `DomainAuditRow` (`EntityKind = "BrewPlan"`).
  - Mismatched `Kind`/`RequestHash` returns `Conflict("IdempotencyKey")`.
- **Optimistic Concurrency:**
  - `SchedulePlanAsync`, `ConfirmPlanAsync`, `CancelPlanAsync`, and `ArchivePlanAsync` check `ExpectedConcurrencyVersion` and advance `BrewPlan.ConcurrencyVersion` strictly by `+1` in a single `SaveChangesAsync`.
  - `ConfirmPlanAsync` and `CancelPlanAsync` also advance `InventoryReservationRow.ConcurrencyVersion` (`1L -> 2L` on cancel) within the same transaction.

---

## 4. Test & Verification Strategy

- **TDD RED -> GREEN** in `BrewBotApp.Application.Tests/BrewPlans/`:
  - `BrewPlanReservationQueriesTests.cs` (`PLN-11`, `PLN-13`)
  - `BrewPlanLifecycleCommandsTests.cs` (`PLN-05`, `PLN-12`, `PLN-15`, `PLN-17`, `ArchivePlan`)
- **Infrastructure & Replay Tests** in `BrewBotApp.Infrastructure.Tests/`:
  - `BrewPlanLifecycleRegistrationTests.cs`
  - `BrewPlanReservationReadRepositoryTests.cs` (EF Npgsql `.ToQueryString()` SQL translation for all queryables, sequential pool coverage, event inclusion)
  - `BrewPlanLifecycleWriteReplayTests.cs` (5-phase Retry save, single `+1` tracked `ConcurrencyVersion`, reservation allocation/shortage/each-truncation/unmapped/release, idempotent replay, corrupt audit rejection, lock/conflict guards)
- **Targeted Persistent GET Tests** in `BrewBotApp.Get.IntegrationTests/Queries/BrewPlanReservationReadTests.cs`:
  - `[Trait("GetScenario", "plans.coverage")]` and `[Trait("GetScenario", "plans.reservations")]` executed live against `inventory-history-v1` (zero mutations, empty `ChangeTracker`).
- **Targeted Integration Policy:** Compile `BrewBotApp.Postgres.IntegrationTests` in `server/BrewBotApp.slnx -c Release -m` without running mutating suites (no schema change, no explicit user request).
