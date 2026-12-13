# Design Spec: Slice 7A — BrewSession Start, Metadata, Step Lifecycle, Example D Timing & Progress (`BRE-01`, `BRE-07`..`BRE-11`, `BRE-20`)

**Date:** 2026-12-11
**Branch:** `feat/application`
**Status:** Approved for Slice 7A Implementation
**Authoritative Inputs:**
- [Architecture Spec](../../requirements/ai_first_homebrewing_architecture_spec.md) (§§30, 37–42, 64, 69, Example D)
- [Product Clarifications](../../decisions/2026-10-07-product-clarifications.md)
- [User Command Catalog](../../planning/2026-10-09-user-command-catalog.md) (`BRE-01`, `BRE-07`..`BRE-11`, `BRE-20`, `SYS-04`)
- [UI Read Models](../../architecture/2026-10-07-ui-read-models.md)
- [Schema Module 06 (Brewing)](../../architecture/schema/modules/06-brewing.md)
- [Schema Module 04 (Recipes & Plans)](../../architecture/schema/modules/04-recipes-plans.md)
- [Targeted Integration Policy](../../decisions/2026-10-11-targeted-integration-tests.md)

---

## 1. Scope & Boundary

Slice 7A implements the first vertical slice of **Section 9 (Actual Brewing, Fermentation & Completion)** on top of existing `IBrewSessionQueries` (`BRE-02`/`BRE-03`):

| Intent | Service & Method | Kind | Scope |
| --- | --- | --- | --- |
| `BRE-01` | `IBrewSessionLifecycleCommands.StartSessionAsync` | Write | Starts a `BrewSession` (`Status = "Brewing"`) from a `Draft` or `Planned` plan; evaluates live `BrewPlanCoverage` & `EquipmentWarnings`; requires explicit `ConfirmStartWithShortfalls` confirmation if shortfalls exist (zero writes when unconfirmed); freezes `BrewPlan` (`Status = "Started"`, `FrozenRevisionId = CurrentRevisionId`, `FrozenAt = now`), clones `BrewPlanStep` hierarchy into `BrewSessionStep`s (`Status = "Pending"` with initial `EstimatedStartAt`/`EstimatedEndAt`), and logs `BrewEvent` (`SessionStarted`). |
| `BRE-20` | `IBrewSessionLifecycleCommands.UpdateSessionMetadataAsync` | Write | Updates optional `Name`, `InternalNotes`, and/or `PublicNotes` (`BrewSessionFieldPatch<string?>`) on any non-archived session (`Brewing`..`Cancelled`), increments `ConcurrencyVersion + 1`, and logs `BrewEvent` (`SessionMetadataUpdated`). |
| `BRE-07` | `IBrewSessionStepCommands.StartStepAsync` | Write | Transitions a `Pending` step -> `Active` on an active session (`Brewing`/`Fermenting`/`Packaging`), records `ActualStartAt` & `ConfirmedAt`, updates `EstimatedEndAt`, cascades downstream `Pending` steps (`SYS-04`), and logs `BrewEvent` (`StepStarted`). |
| `BRE-08` | `IBrewSessionStepCommands.CompleteStepAsync` | Write | Explicitly completes an `Active` or `Pending` step -> `Completed` at `OccurredAt ?? now` (never auto-completes from elapsed timer), sets `ActualStartAt` if previously `Pending`, cascades downstream `Pending` steps (`SYS-04`), and logs `BrewEvent` (`StepCompleted`). |
| `BRE-09` | `IBrewSessionStepCommands.ReportTemperatureReachedAsync` | Write | Implements Spec §30 & Example D ("72°C was reached 1 minute ago"): completes an `Active`/`Pending` heating/wait step at `ReachedAt ?? now`, logs `BrewEvent` (`TemperatureReached` with optional `ReportedTemperatureC`), optionally starts the next `Pending` sibling step (`AutoStartNextStep = true`) at `ReachedAt`, and cascades downstream `Pending` steps (`SYS-04`). |
| `BRE-10` | `IBrewSessionStepCommands.CorrectStepTimingAsync` | Write | Implements `SYS-04` timing correction on `Active` or `Completed` steps (even on `Completed`/`Cancelled` sessions, preserving terminal status): updates `ActualStartAt` and/or `ActualEndAt`, validates `ActualEndAt >= ActualStartAt`, cascades downstream `Pending` steps when session is active, and logs `BrewEvent` (`StepTimingCorrected` with previous & new timestamps and optional `Reason`). |
| `BRE-11` | `IBrewSessionProgressQueries.GetSessionProgressAsync` | Read | Read-only (`AsNoTracking()`) current step, next step(s), step counts, planned targets (`DurationSeconds`, `RelativeOffsetSeconds`, temperature/pH ranges, `ExpectedMeasurement`, `Description`), and `ElapsedSeconds`/`RemainingSeconds`/`IsOverdue` relative to `AsOf ?? now`. |

### Explicit Exclusions
- `BRE-04`, `BRE-05`, `BRE-06`, `BRE-12`, `BRE-21` (actual ingredient usage, stock deductions, reservation fulfillment, usage corrections, and full event-timeline read queries) -> **Slice 7B**.
- `BRE-13`..`BRE-18` (fermentation/packaging transitions, transfers & `BrewEquipmentUse` occupancy lifecycle, packaging entries, session completion & cancellation) -> **Slice 7C**.
- `MES-01`..`MES-09` (measurements & actual calculations) and `NTF-01`..`NTF-05` (`Notification` reminders) -> **Slices 8–9**.
- Existing positional record signatures of `BrewSessionSummary`, `BrewSessionDetails`, `BrewSessionActualStep`, `BrewSessionActualIngredient`, `BrewSessionFrozenPlanReference`, and `IBrewSessionQueries` remain **unchanged** to preserve Slice 2/GET compatibility.

---

## 2. Behavioral Rules & Invariants

1. **Actor & Ownership Isolation:**
   - Queries use `IQueryAccessService.CheckAccess` (`AuthenticationRequired` when empty).
   - Commands use `IApplicationActorContext.UserId` (`AuthenticationRequired` when empty).
   - All reads and writes scope `BrewPlan`, `BrewSession`, `BrewSessionStep`, `Equipment`, and `BrewEvent` by `UserId == ownerId`. Missing or cross-owner entities return `NotFound`.
2. **Shortfall Confirmation Gate (`BRE-01`):**
   - Evaluates live `BrewPlanCoverage` via `IBrewPlanReservationReadRepository.GetPlanCoverageAsync` (preserving `INV-13` pool coupling and cumulative physical backing checks) and live `EquipmentWarnings` via `BrewPlanEquipmentWarningsEvaluator`.
   - When `(coverage.ShortfallLineCount > 0 || coverage.Lines.Any(l => l.PhysicalBackingShortfallAmount > 0m)) && !command.ConfirmStartWithShortfalls`, returns `CommandResult<StartBrewSessionResult>.Success` with `Started = false`, `RequiresShortfallConfirmation = true`, `OperationId = null`, `SessionDetails = null`, `PlanConcurrencyVersion = planRow.ConcurrencyVersion`, `Coverage = coverage`, `EquipmentWarnings = warnings`, and performs **zero DB writes** (no `DomainOperationRow`, no `BrewPlan` freeze, no `BrewSession`).
   - Confirmed start never deducts `InventoryItem.CurrentAmount` and never modifies `InventoryReservation` rows.
   - `StartSessionAsync` does **not** create `BrewEquipmentUseRow` rows (fermenter occupancy starts upon actual vessel fill in Slice 7C, per `06-brewing.md`).
3. **Database Constraint & Topological Insert Compliance:**
   - `brew_plan.frozen_revision_id` and `frozen_at` must both be set equal to `current_revision_id` / `now` before inserting `brew_session` (`fk_brew_session_user_id_brew_plan_id_plan_revision_id` is `NOT DEFERRABLE`).
   - `domain_operation.target_session_id` FK (`fk_domain_operation_user_id_target_session_id`) is `NOT DEFERRABLE`, so `DomainOperationRow` is first created as `Prepared` (`TargetPlanId = plan.Id`, `TargetSessionId = null`) and updated to `Committed` with `TargetSessionId = session.Id` in Phase 4 after `BrewSession` and `BrewSessionStep` waves are saved.
   - `brew_session_step` parent FK (`fk_brew_session_step_user_id_brew_session_id_parent_step_id`) is `NOT DEFERRABLE`, so steps are inserted in topological depth waves (root steps first, then children wave by wave).
   - Empty/whitespace `Name`, `InternalNotes`, `PublicNotes`, `Notes`, and `Reason` normalize to `null` (satisfying `btrim(...) <> ''` CHECK constraints).
4. **Deterministic Step Scheduling (`BrewSessionStepScheduler`, `SYS-04`, Example D):**
   - `ComputeInitialEstimates(startedAt, steps)` assigns `EstimatedStartAt` / `EstimatedEndAt` for `Pending` steps across top-level siblings (`Position ASC, Id ASC`) chained by `DurationSeconds`, and child steps anchored from parent start + `RelativeOffsetSeconds` (or sequential child chaining within parent). When an antecedent duration is unknown (`null`), subsequent unknown-anchor steps stay `EstimatedStartAt = null, EstimatedEndAt = null`.
   - `RecalculateDependentEstimates(steps)` recalculates **only** `Pending` steps: `Active`, `Completed`, `Skipped`, and `Cancelled` steps keep their actual and prior confirmed timestamps untouched.
5. **Step State Machine (`BRE-07`..`BRE-10`):**
   - `StartStepAsync`: session must be `Brewing` / `Fermenting` / `Packaging` and non-archived; step must be `Pending`.
   - `CompleteStepAsync`: session must be active; step must be `Active` or `Pending`; if `Pending`, `ActualStartAt = command.ActualStartAt ?? actualEnd`; enforces `actualEnd >= effectiveStart` (`InvalidRequest("OccurredAt")`).
   - `ReportTemperatureReachedAsync`: session must be active; step must be `Active` or `Pending`; completes step at `reachedAt = command.ReachedAt ?? now` (`actualStart = ActualStartAt ?? reachedAt`, rejecting `reachedAt < ActualStartAt` with `InvalidRequest("ReachedAt")`). When `AutoStartNextStep == true`, selects the first `Pending` sibling sharing the same `ParentStepId` strictly after `(Position, Id)` and transitions it to `Active` with `ActualStartAt = reachedAt`.
   - `CorrectStepTimingAsync`: allowed on any non-archived session (`Brewing`..`Cancelled`); step must be `Active` or `Completed`; at least one patch (`ActualStartAt` or `ActualEndAt`) must be specified; `ActualEndAt` cannot be set on an `Active` step (`Conflict("Status")`); enforces `effectiveEnd >= effectiveStart` (`InvalidRequest("ActualEndAt")`); cascades `Pending` steps only when session is active.

---

## 3. Locking, Concurrency & Idempotency

- **Global Advisory Lock Ordering (Deadlock-Free):**
  1. `InventoryWriteLocks.AcquireIdempotencyLockAsync(dbContext, ownerId, idempotencyKey)`
  2. `BrewPlanWriteLocks.AcquireOwnerPlanLockAsync(dbContext, ownerId)` *(only for `StartSessionAsync`)*
  3. `BrewSessionWriteLocks.AcquireOwnerSessionLockAsync(dbContext, ownerId)`
- **Idempotency & Replay:**
  - Canonical SHA-256 `RequestHash` via `BrewSessionRequestHashWriter` with UTC microsecond truncation.
  - Replay checks `DomainOperationRow` by `(UserId, IdempotencyKey)` with `(Status == "Committed", Kind, RequestHash)`, validates `TargetSessionId` on `StartSessionAsync`, and reconstructs results from `DomainAuditRow` (`EntityKind = "BrewSession"`).
- **Optimistic Concurrency:**
  - `StartSessionAsync`: checks `ExpectedPlanConcurrencyVersion`, advances `BrewPlan.ConcurrencyVersion + 1`, creates `BrewSession` and `BrewSessionStep`s at `ConcurrencyVersion = 1L`, and suppresses version advance during Phase 4 `DomainOperation` finalization.
  - `UpdateSessionMetadataAsync`: checks `ExpectedConcurrencyVersion`, advances `BrewSession.ConcurrencyVersion + 1`.
  - `StartStepAsync`, `CompleteStepAsync`, `ReportTemperatureReachedAsync`, `CorrectStepTimingAsync`: check `ExpectedSessionConcurrencyVersion` (and optional `ExpectedStepConcurrencyVersion`), advance `BrewSession.ConcurrencyVersion + 1`, and advance `BrewSessionStep.ConcurrencyVersion + 1` on every modified step.

---

## 4. Test & Verification Strategy

- **Application TDD (`RED -> GREEN`):** `BrewSessionStepSchedulerTests`, `BrewSessionProgressQueriesTests`, `BrewSessionLifecycleCommandsTests`, `BrewSessionStepCommandsTests`.
- **Infrastructure & Replay Tests:** `BrewSessionSlice7ARegistrationTests`, `BrewSessionProgressReadRepositoryTests` (SQL translation `.ToQueryString()` + `AsOf` elapsed/remaining/overdue + next steps + guards), `BrewSessionWriteReplayTests` (4-phase `Start`, shortfall confirmation gate, topological waves, Example D `now - 1m`, `SYS-04` cascade, metadata, advisory lock order, replay/conflict/corrupt audit, tracked `ConcurrencyVersion` `+1`).
- **Targeted Persistent GET Integration Tests:** `BrewSessionProgressReadTests` (`[Trait("GetScenario", "sessions.progress")]`) against `inventory-history-v1` (zero DB mutations, empty `ChangeTracker`).
