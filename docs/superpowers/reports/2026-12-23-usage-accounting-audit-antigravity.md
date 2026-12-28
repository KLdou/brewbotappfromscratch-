# Audit & Remediation Draft: BRE-04/05/06 Usage Accounting, Reservations & History (`P2-USAGE-ACCOUNTING-AUDIT`)

## Metadata & Scope

- **Task ID:** `P2-USAGE-ACCOUNTING-AUDIT` (`READY #493` -> `RUNNING #494`, session `a9529df5-9dba-4400-ba0a-c3a8398527b3`)
- **Reviewed Revisions:** `ed4d309aa452eb3a8c0c744dae1f6f60b00de4ee` (Slice 7B) and current `HEAD` `796805aee532f62647916db3d84544317b1e493d` (`feat/application`), cross-checked against unified pool contracts in `bc7ae0a8cce7ada2f00785b9ed32719ae1ba3066` and `ActualResult` auto-recalculation in `9b865c6` / `05c20ea`.
- **Scope:** Independent static verification of findings `#1`–`#8` and `#14`–`#15` from local inbox `ExternalReview/brewbot-review-ed4d309aa452.md` (treated strictly as untrusted observations). Excludes forecast `#9`–`#13`, integration fixture `#16`, and unrelated subsystems.
- **Authoritative Sources Checked:**
  - `docs/requirements/ai_first_homebrewing_architecture_spec.md` (Example E, §§10–13, invariants)
  - `docs/decisions/2026-10-07-fresh-start.md`, `docs/decisions/2026-10-07-product-clarifications.md` (lines 66–120)
  - `docs/superpowers/specs/2026-12-14-brew-session-usage-forecast-timeline-design.md`
  - `docs/agent-tools/sessions/usage-and-analysis.md`
  - `docs/architecture/schema/modules/05-inventory.md`, `06-brewing.md`
  - `bc7ae0a` reservation pool contract (`docs/superpowers/plans/2026-12-23-reservation-pool.md`)
- **Delta Between `ed4d309` and `HEAD` (`796805a`):**
  - Only `9b865c6` modified `BrewSessionUsageWriteRepository*.cs` (adding `ActualResult` auto-recalculation hooks after domain flush).
  - `BrewSessionReservationImpactCalculator.cs`, `BrewSessionUsageAuditSnapshots.cs`, `BrewSessionAnalysisReadRepository.cs`, `BrewSessionUsageRevisionSummary.cs`, and `InventoryReservationShortfallCalculator.cs` are **unchanged** since `ed4d309`.
  - Consequently, **all 10 audited findings (`#1`–`#8`, `#14`–`#15`) remain Confirmed at `HEAD` (`796805a`)** (none superseded).

---

## 1. Finding-by-Finding Assessment

### Finding #1 — Package swap computes deduction on pre-return stock & reservation state
- **Status:** **Confirmed** (at `ed4d309` and `HEAD` `796805a`).
- **Code Evidence (`HEAD`):**
  - `BrewSessionUsageWriteRepository.Corrections.cs`: lines 291–342 (`ComputeDeductionImpactPlanAsync` runs on pre-return `replacementPackage` and pre-return DB state), lines 519–575 (`oldPackage.CurrentAmount += netStockEffect` and `ReverseOwnPlanReservationIfActiveAsync`), lines 760–808 (`repPkg.CurrentAmount -= targetAmount` and `ApplyReservationImpactPlanAsync(increaseImpactPlan)` writing stale pre-return absolute `NewFulfilledAmount`/`NewReservedAmount` and stale cross-plan reductions).
  - `BrewSessionUsageWriteRepository.Helpers.cs`: lines 366–484, 543–631.
  - `BrewSessionReservationImpactCalculator.cs`: lines 88–118 (`Status == "Active"` skips already-`Fulfilled` own reservation).
- **Independent Numeric Examples:**
  1. *Fulfilled own reservation zeroed:* Plan requires `30 g` Canonical C; `30 g` consumed from Pack A (`Fulfilled=30, Reserved=0, Status="Fulfilled"`). Swap Pack A -> `30 g` Pack B (same Canonical C). Pre-return calculator sees `Status="Fulfilled"` and emits `OwnPlanAdjustment = null`. Return of A calls `ReverseOwnPlanReservationIfActiveAsync` -> `Fulfilled=0, Reserved=30, Status="Active"`. `ApplyReservationImpactPlanAsync` does nothing for own reservation. Final state: `30 g` active usage from B, yet own reservation is `Fulfilled=0, Reserved=30, Status="Active"`.
  2. *Partial fulfillment double-counted & event sum drift:* Plan requires `50 g`; `20 g` consumed from A (`Fulfilled=20, Reserved=30`). Swap A -> `20 g` B. Pre-return calc computes `NewFulfilled=40, NewReserved=10, FulfilledDelta=+20`. Return of A writes `Fulfilled=0, Reserved=50` (event `-20/+20`), then `ApplyReservationImpactPlanAsync` overwrites with absolute `Fulfilled=40, Reserved=10` (event `+20/-20`). Event sum `20 - 20 + 20 = 20`, stored row = `40`.
  3. *False cross-plan shortage in shared pool:* Other plan P2 reserves `60 g` pool of Canonical C; Pack A = `0 g` (`25 g` used by S1), Pack B = `60 g`. Swapping S1's `25 g` A -> `25 g` B leaves A=`25 g`, B=`35 g` (pool still `60 g`, shortfall `0`). Code inspects `B: 60 -> 35` with `A=0`, triggers unnecessary cross-plan confirmation, and cuts P2's reservation to `35 g`.
- **Outstanding Risk:** Corrupts active session reservations, reservation event ledger sums, and other plans' reservations on every active package swap.

### Finding #2 — Cross-plan confirmation does not enforce mandatory target-plan selection or preview binding
- **Status:** **Confirmed** (at `ed4d309` and `HEAD` `796805a`).
- **Code Evidence (`HEAD`):**
  - `BrewSessionReservationImpactCalculator.cs`: lines 185–209, 236–287 (populates GUID-ordered `OtherPlanReductions` even when `RequiresTargetPlanClarification = true`), lines 343–364 (tie check compares `ordered[0].BrewPlanId != ordered[1].BrewPlanId` on raw reservation rows, not grouped plans).
  - `BrewSessionUsageWriteRepository.cs`: lines 219–252 (only checks `!command.ConfirmCrossPlanReservationImpact`; ignores `impactPlan.RequiresTargetPlanClarification` when `ConfirmCrossPlanReservationImpact == true`).
  - `BrewSessionUsageWriteRepository.Corrections.cs`: lines 323–341, 370–388 (same missing clarification gate, AND omits even the `W:240–252` check that `TargetAffectedPlanId` exists in `OtherPlanReductions`).
  - `BrewSessionUsageWriteRepository.Helpers.cs`: `CreateCommittedOperationRow` never populates `domain_operation` confirmation evidence columns (`ConfirmedPreviewHash`, `ConfirmedAt`, etc.).
- **Independent Numeric Example:**
  - Plan P1 (`2026-12-30`) has two `20 g` rows; Plan P2 (`2026-12-30`) has one `20 g` row. Shortfall = `15 g`. `ordered[0]` and `ordered[1]` are both P1 -> `ordered[0].BrewPlanId == ordered[1].BrewPlanId` -> `RequiresTargetPlanClarification` is falsely `false`, silently reducing P1 without asking the user.
  - Even when `RequiresTargetPlanClarification == true`, submitting `ConfirmCrossPlanReservationImpact = true, TargetAffectedPlanId = null` commits arbitrary GUID-ordered reductions.
  - Concurrent mutation of another plan's reservation between preview and confirm does not change `BrewSession.ConcurrencyVersion` or `InventoryItem.ConcurrencyVersion`, so stale confirmations can reduce a different plan or larger amount.
- **Outstanding Risk:** Violates `product-clarifications.md` lines 71–77 (mandatory user choice on tied/unknown dates and explicit confirmation of affected plan).

### Finding #3 — Corrections fail to reverse own-plan fulfillment for implicit `PlanIngredientId` and `Associate`-backed usages
- **Status:** **Confirmed** (at `ed4d309` and `HEAD` `796805a`).
- **Code Evidence (`HEAD`):**
  - `BrewSessionUsageWriteRepository.cs`: line 316 saves raw `command.PlanIngredientId` (`null`) even after `FindMatchingOwnPlanReservationAsync` (`Helpers.cs:486–541`) matched and fulfilled a reservation by `InventoryItemId` or `CanonicalIngredientId`. Same in `Corrections.cs:1414` (`AssociateStandaloneTransactionAsync`).
  - `BrewSessionUsageWriteRepository.Helpers.cs`: lines 649–661 (`ReverseOwnPlanReservationIfActiveAsync`) only queries `InventoryReservationRow` when `planIngredientId.HasValue`; when `null`, it exits silently.
  - `BrewSessionUsageWriteRepository.Corrections.cs`: `AssociateStandaloneTransactionAsync` (`line 1477`) fulfills own reservation via `FulfillOwnPlanReservationOnAssociationAsync`, but void (`lines 519–600`) and reduction (`lines 979–1074`) invoke `ReverseOwnPlanReservationIfActiveAsync` **only** inside `StockEffect` branches, skipping `ReverseAssociation` branches (`lines 577–600`, `1039–1074`).
- **Independent Numeric Example:**
  - Plan requires `25 g`; `BRE-06` associates `25 g` standalone `ManualAdjustment` -> `Fulfilled=25, Reserved=0, Status="Fulfilled"`. `BRE-05` reduces `25 -> 15 g` -> emits `ReverseAssociation(-10 g)` (no stock return, correct), revision becomes `15 g`, but own reservation stays `Fulfilled=25, Reserved=0`.
- **Outstanding Risk:** Permanent fulfillment inflation; must also ensure re-reservation on `Associate` reversal is capped by currently free pool stock (never inventing reserved stock that does not physically exist) and never reopens reservations on terminal sessions.

### Finding #4 — Over-consumption reduction/void wrongly subtracts from valid fulfillment
- **Status:** **Confirmed** (at `ed4d309` and `HEAD` `796805a`).
- **Code Evidence (`HEAD`):**
  - `BrewSessionReservationImpactCalculator.cs`: lines 290–331 (`ComputeOwnPlanReversal` uses `Math.Min(ownPlanReservation.FulfilledAmount, returnedAmount)` with no knowledge of remaining active usage amount).
  - `BrewSessionUsageWriteRepository.Corrections.cs`: lines 566–574, 1026–1034.
- **Independent Numeric Example:**
  - Required = `20 g`. Recorded = `30 g` -> `Fulfilled=20, Reserved=0, Status="Fulfilled"`.
  - Reduce `30 -> 25 g` (`returnedAmount = 5 g`): current code computes `newFulfilled = 20 - 5 = 15, newReserved = 5, Status="Active"`, even though `25 g` still satisfies `20 g`!
  - Expected: `30 -> 25 g` keeps `Fulfilled=20, Reserved=0, Status="Fulfilled"`; subsequent `25 -> 15 g` drops `Fulfilled=15, Reserved=min(5, freeStock), Status="Active"`.
- **Outstanding Risk:** Spurious active reservation & false deficit on any over-consumption correction or void of an excess second addition.

### Finding #5 — Reassigning `PlanIngredientId` leaves reservations inconsistent and returns/audits stale `PlanIngredientId`
- **Status:** **Confirmed** (at `ed4d309` and `HEAD` `796805a`).
- **Code Evidence (`HEAD`):**
  - `BrewSessionUsageWriteRepository.Corrections.cs`:
    - Lines 441–443 compute `mergedPlanIngredientId`; lines 1026–1034 pass `mergedPlanIngredientId` (NEW line) instead of `usage.PlanIngredientId` (OLD line) to `ReverseOwnPlanReservationIfActiveAsync`.
    - When `deltaAmount == 0m` (metadata/reassignment-only `A -> B` or `A -> null`), neither `deltaAmount > 0` nor `deltaAmount < 0` executes -> Reservation A stays fulfilled, Reservation B stays unfulfilled.
    - Line 1149 calls `MapActualIngredient(usage, nextRevRow)` and line 1170 serializes `corrResult` into `DomainAuditRow` **before** line 1183 executes `usage.PlanIngredientId = mergedPlanIngredientId`. Direct response, audit JSON, and all idempotent replays return the OLD `PlanIngredientId`, while PostgreSQL stores the NEW `PlanIngredientId`.
- **Outstanding Risk:** Silent divergence between DB state, API response, audit snapshot, replay output, and both plan-line reservations.

### Finding #6 — Entire own plan excluded from free-stock calculation & nondeterministic own-reservation selection
- **Status:** **Confirmed** (at `ed4d309` and `HEAD` `796805a`; directly conflicts with `bc7ae0a` pool contract).
- **Code Evidence (`HEAD`):**
  - `BrewSessionUsageWriteRepository.Helpers.cs`: line 422 (`r.BrewPlanId != sessionPlanId`) excludes ALL reservations of `sessionPlanId`, including sibling plan lines of the same plan/session.
  - `BrewSessionReservationImpactCalculator.cs`: line 124 repeats `r.BrewPlanId != sessionPlanId`.
  - `BrewSessionUsageWriteRepository.Helpers.cs`: lines 495–540 (`FindMatchingOwnPlanReservationAsync`) loads own-plan reservations with **no `Status == "Active"` filter and no `OrderBy`**, then calls `FirstOrDefault`.
- **Independent Numeric Example (aligned with `bc7ae0a`):**
  - Pool for Canonical C has `100 g`. Own plan has Line 1 (`20 g` reserved) and sibling Line 2 (`40 g` reserved); other plan P2 has `40 g` reserved.
  - User records `30 g` for Line 1 (releasing Line 1's `20 g` reservation, consuming `10 g` extra). Remaining physical = `70 g`; remaining active reservations = Line 2 (`40 g`) + P2 (`40 g`) = `80 g` -> **`10 g` pool shortfall**.
  - Current code excludes Line 2 (`BrewPlanId == sessionPlanId`), sees only P2's `40 g` against `70 g` physical, reports zero shortfall, and leaves `80 g` reserved against `70 g` physical!
- **Outstanding Risk:** Over-commits pool beyond physical stock whenever a session has sibling lines sharing a canonical pool (e.g., bittering + aroma hops of the same variety).

### Finding #7 — `AssumedAvailable` policy leaks across ingredients, bypasses `Tracked` overrides, and lacks FK pre-check
- **Status:** **Confirmed** (at `ed4d309` and `HEAD` `796805a`).
- **Code Evidence (`HEAD`):**
  - `BrewSessionUsageWriteRepository.Helpers.cs`: lines 292–350 (`ValidateAssumedAvailablePolicyAsync`) projects only `pi.StockMode` (ignoring `pi.CanonicalIngredientId`).
  - Line 335 (`|| string.Equals(planIngStockMode, stockModeAssumed)`) allows passing `canonicalIngredientId = Malt` (no user policy) against a `BrewPlanIngredient` for Salt (`StockMode = "AssumedAvailable"`) and succeeds with zero stock deduction!
  - Lines 344–347: when `canonicalIngredientId == null` and `planIngStockMode == "AssumedAvailable"`, `IngredientStockPolicy` is never checked for the plan line's own `CanonicalIngredientId` even if the user explicitly set it to `Tracked`.
  - No existence check is performed on `canonicalIngredientId` in `canonical_ingredient`, allowing a raw FK error on `SaveChangesAsync`.
- **Outstanding Risk:** Stock tracking bypass for tracked ingredients and unhandled FK exceptions on invalid canonical IDs.

### Finding #8 — Package swap copies old package's properties onto replacement package when replacement has `null`
- **Status:** **Confirmed** (at `ed4d309` and `HEAD` `796805a`).
- **Code Evidence (`HEAD`):**
  - `BrewSessionUsageWriteRepository.Corrections.cs`: lines 392–436 apply `command.<Prop>.IsSpecified ? command.<Prop>.Value : (replacementPackage?.<Prop> ?? currentRev.<Prop>)` to all 14 package-intrinsic properties (`IngredientKind`, `ManufacturerName`, `CountryOfOrigin`, `Form`, `CropYear`, `AlphaAcidPercent`, `ColorEbc`, `ExtractPercent`, `ExtractBasis`, `MoisturePercent`, `ConcentrationPercent`, `ConcentrationBasis`, `DensityGPerMl`, `GrainState`).
- **Independent Numeric Example:**
  - Pack A has `AlphaAcidPercent = 12%`; Pack B has `AlphaAcidPercent = null` (unknown). Swapping A -> B without explicit AA patch sets Pack B's new usage revision to `12%` and suppresses `UnknownHopAlphaAcid` (`X:835–840`), violating `product-clarifications.md` lines 86–88.
- **Outstanding Risk:** Silently fabricates chemical/origin attributes on replacement packages and hides missing-data warnings.

### Finding #14 — `BRE-06` idempotent replay loses `AssociationPreview`
- **Status:** **Confirmed** (at `ed4d309` and `HEAD` `796805a`).
- **Code Evidence (`HEAD`):**
  - `BrewSessionUsageWriteRepository.Corrections.cs`: lines 1355–1365 & 1520+ include `AssociationPreview: preview` on initial commit.
  - `BrewSessionUsageAuditSnapshots.cs`: lines 11–109 never serialize `associationPreview`; line 182 hard-codes `null` in `TryParseOperationAudit`.
- **Outstanding Risk:** Breaks idempotency contract (`Replay` response differs from initial `Committed` response).

### Finding #15 — Timeline omits changed properties, correction reason, and old-usage linkage on package swap
- **Status:** **Confirmed** (at `ed4d309` and `HEAD` `796805a`).
- **Code Evidence (`HEAD`):**
  - `BrewSessionUsageRevisionSummary.cs`: lines 3–16 omit all ingredient properties (`AlphaAcidPercent`, `ColorEbc`, `ExtractPercent`, etc.) and `Reason`.
  - `BrewSessionUsageWriteRepository.Corrections.cs`: lines 1125–1133 emit `Description = "Corrected usage of '...' to 20 g."` with `Metadata = null` (omitting `command.Reason` and which property changed); line 828 sets `UsageId = newUsageId` with `Metadata = null` on `IngredientUsagePackageReplaced`, so `BrewSessionAnalysisReadRepository.cs:342–346` (`Where(e => e.UsageId == usageId)`) hides the swap event when filtering by `oldUsageId`.
- **Outstanding Risk:** Property-only corrections (e.g., AA `12% -> 14%`) and package-swap lineage are opaque in timeline queries.

### Additional Structural Risks Confirmed During Audit
- **Ledger/allocation sum integrity:** `Corrections.cs:279–288, 975–1075` does not verify `currentRev.Amount == netStockEffect + sum(associateNetById)` for `Tracked` usages before mutating, nor `returnRemaining == 0m` after reduction loops.
- **SaveChanges concurrency/unique exception mapping:** `Corrections.cs` and `BrewSessionUsageWriteRepository.cs` call `SaveChangesAsync` directly without translating `DbUpdateConcurrencyException` / PostgreSQL unique constraint violations (`23505`) into `CommandFailureKind.Conflict`.
- **Audit parser robustness:** `BrewSessionUsageAuditSnapshots.cs:127–132` calls `statusEl.GetString()` without first checking `statusEl.ValueKind == JsonValueKind.String` (throws `InvalidOperationException` on corrupt non-string JSON) and does not assert `status == BrewIngredientUsageOperationStatus.Committed`.

---

## 2. Derived Ledger & Reservation Invariants

1. **Composition-Driven Fulfillment (Active Sessions Only):**
   - For any active session (`Status` not `Completed`/`Cancelled`) and any plan ingredient line `P` of `(session.BrewPlanId, session.PlanRevisionId)` with a matching `InventoryReservation` `R` (matching `RequiredUnit`):
     - `activeConsumed(P) = SUM(currRev.Amount)` over all non-void `BrewIngredientUsage` rows of `session` linked to `P` (regardless of `StockEffect` vs `Associate` backing).
     - `targetFulfilled(R) = min(R.RequiredAmount, activeConsumed(P))`.
     - `fulfilledDelta(R) = targetFulfilled(R) - R.FulfilledAmount`.
   - Terminal sessions (`Completed`/`Cancelled`) **never** mutate or reopen reservations.
2. **Unified Pre/Post State Projection (No Two-Step Stale Calculations):**
   - Any operation (`BRE-04`, `BRE-05` increase/decrease/void/swap/reassignment, `BRE-06`) must compute **one projected post-operation state** covering:
     - All affected packages (`oldPackage` physical return only up to `netStockEffect`; `replacementPackage` or `oldPackage` physical deduction),
     - All affected own-plan lines (`oldPlanIngredientId` and `newPlanIngredientId`),
     - Sibling own-plan active reservations (protected demand in the pool, NOT excluded as in current `BrewPlanId != sessionPlanId`!),
     - Other plans' active reservations.
   - Reservation deltas, `ReservationEventRow`, `OperationPlanImpactRow`, and cross-plan confirmation gates are derived strictly from `projectedState - currentState`.
3. **Pool & Re-Reservation Bounds (Aligned with `bc7ae0a`):**
   - For a canonical pool `(ownerId, canonicalId, unit)` over non-archived packages:
     - `poolFreeAfter = max(0, SUM(pkgAmountAfter) - SUM(activePinnedAfter) - SUM(activeUnpinnedAfter))`.
   - When an active-session reversal reduces `FulfilledAmount` (`fulfilledDelta < 0`), `ReservedAmount` may increase by at most `min(-fulfilledDelta, R.RequiredAmount - newFulfilled - R.ReservedAmount, availableFreeAfterForReservation)` — never fabricating reserved stock when physical stock was not returned (e.g., `Associate` reversal) or is already committed.
   - DB CHECK invariants always hold: `0 <= FulfilledAmount`, `0 <= ReservedAmount`, `FulfilledAmount + ReservedAmount <= RequiredAmount`, `(Status = 'Active') OR (ReservedAmount = 0)`.
4. **Target-Plan Selection & Preview Binding:**
   - Candidate plans must be grouped by `BrewPlanId` **before** schedule tie detection.
   - When `RequiresTargetPlanClarification == true`, commit is **forbidden** unless a valid `TargetAffectedPlanId` in the candidate set is supplied.
   - On confirmed write under advisory locks, the server must verify that `TargetAffectedPlanId` (when supplied) is actually impacted and that the confirmed cross-plan reductions match the live recomputed plan (otherwise return a fresh `ConfirmationRequired` preview with zero writes).
5. **Ledger & Replay Integrity:**
   - For `Tracked` non-void usages, `currentRev.Amount == netStockEffect + SUM(netAssociate)` must hold before correction (otherwise `InvalidData`, zero writes).
   - `MapActualIngredient` and `DomainAuditRow` must be built from the **final** post-mutation `BrewIngredientUsageRow` state (including updated `PlanIngredientId`) and include immutable `AssociationPreview` for `BRE-06`.

---

## 3. Usage-Level Fulfillment Recoverability Analysis (Existing Schema)

- **Can usage-level fulfillment be recovered without new schema?**
  - **For usages with non-null `brew_ingredient_usage.plan_ingredient_id`: YES, exactly and deterministically.** Summing `currentRevision.Amount` across non-void usages of the session with `PlanIngredientId == P` yields `activeConsumed(P)` and `targetFulfilled(P) = min(RequiredAmount, activeConsumed(P))`. Persisting uniquely resolved `PlanIngredientId` on `BRE-04` and `BRE-06` makes all future usages exact.
  - **For already-committed legacy usages with `plan_ingredient_id IS NULL`: PARTIALLY.** Joining `brew_usage_revision (RevisionNumber = 1).operation_id` -> `reservation_event.operation_id` (where `reason = 'SessionUsageFulfillment'` and `fulfilled_delta > 0`) -> `inventory_reservation.plan_ingredient_id` recovers the linked plan line for any single-usage operation that actually produced a fulfillment event.
  - **Unrecoverable legacy case:** A legacy `plan_ingredient_id IS NULL` usage recorded after the reservation was already `Fulfilled` (`fulfilled_delta = 0`, no `reservation_event`) cannot be unambiguously attributed if multiple sibling lines share the same canonical/package.

---

## 4. Flagged Product / Contract Ambiguities Requiring Decision Before Coding

1. **Implicit `PlanIngredientId` when multiple sibling lines match (`BRE-04` / `BRE-06`):** When `command.PlanIngredientId == null` and a session has >=2 active plan lines for the same Canonical/package (e.g., 60 min + 15 min hops), should the command (a) leave `PlanIngredientId = null` (unlinked extra addition, no own-reservation fulfillment), (b) require explicit disambiguation (`InvalidRequest` / clarification), or (c) auto-select by deterministic order (`SortOrder`)? *Recommendation: (b) or (a); never nondeterministic `FirstOrDefault`.*
2. **Sibling own-plan reservation deficit on over-consumption (`#6`):** When over-consumption on Line 1 exceeds free pool and would eat into sibling Line 2 of the **same** active session (e.g., Line 2 is `40 g`, P2 is `40 g`, stock drops to `70 g`), should other plans always be reduced first while sibling Line 2 stays protected, and if other plans are insufficient, should sibling Line 2 also be reducible with confirmation or blocked?
3. **Cross-plan preview binding mechanism (`#2`):** Should `BRE-04`/`BRE-05` adopt Slice 8's `ConfirmedPreviewHash` + `IBrewSessionConfirmationContext` contract (updating command DTOs and `docs/agent-tools/sessions/usage-and-analysis.md`), or a lighter confirmation fingerprint field on commands? *Note: `domain_operation` already has `confirmed_preview_hash`, `confirmed_at`, `confirmation_source_message_id`, `confirmation_callback_digest` columns (no schema migration needed).*
4. **Timeline contract expansion (`#15`):** Exposing changed properties / `Reason` / `ReplacedByUsageId` or `ReplacedUsageId` in `BrewSessionUsageRevisionSummary` and `BrewEvent.Metadata` is a public read-contract change requiring a synchronized update to `docs/agent-tools/sessions/usage-and-analysis.md`.

---

## 5. Draft Sequence of Bounded Remediation Tasks

All tasks stay in existing schema (zero migrations), preserve advisory lock ordering (`Idempotency -> OwnerStock -> OwnerPlan -> OwnerSession`), enforce actor ownership (`UserId == ownerId`), use `RollbackCleanAsync` only on clean pre-write exits (clarified 2026-12-28: after flush preserve the original failure and let the transaction owner handle rollback once), and require **no mutating DB runs** unless explicitly requested (targeted GET check `sessions.forecast` only if read contracts change; `sessions.timeline` remains deferred pending `GRANT SELECT` on `brew_event`).

### Slice A — Unified Projected Reservation & Fulfillment Calculator + Own/Sibling Pool Accounting (`#1`, `#3`, `#4`, `#5`, `#6`)
- **Paths:**
  - `server/src/BrewBotApp.Application/BrewSessions/BrewSessionReservationImpactCalculator.cs`
  - `server/src/BrewBotApp.Infrastructure/Repositories/BrewSessionUsageWriteRepository.cs`
  - `server/src/BrewBotApp.Infrastructure/Repositories/BrewSessionUsageWriteRepository.Helpers.cs`
  - `server/src/BrewBotApp.Infrastructure/Repositories/BrewSessionUsageWriteRepository.Corrections.cs`
  - Tests: `BrewSessionReservationImpactCalculatorTests.cs`, `BrewSessionUsageWriteReplayTests.cs`
- **Independent RED Cases & Expected Values:**
  - Swap Pack A (`30 g`, own `Fulfilled=30/30`) -> Pack B (`30 g`, same Canonical): own stays `Fulfilled=30, Reserved=0, Status="Fulfilled"`, zero event drift.
  - Swap partial (`20/50 g`) A -> B: own stays `Fulfilled=20, Reserved=30`, event delta sum = `20`.
  - Swap same-pool (`A=0, B=60, P2=60`, return `25` to A, take `25` from B): `RequiresCrossPlanConfirmation=false`, P2 stays `60 g`.
  - Over-consumption (`Required=20, Used=30`): `30->25` keeps `Fulfilled=20, Reserved=0`; `25->15` -> `Fulfilled=15, Reserved=5`.
  - `Associate` (`25 g`) reduced `25->15` & voided: no stock return, `Fulfilled` drops `25->15->0`, re-reservation capped by free pool.
  - Implicit `PlanIngredientId` uniquely resolved on `BRE-04`/`BRE-06` is persisted and reversed on void; terminal sessions never reopen reservations.
  - Reassignment `A -> B` (`delta=0` and `delta<0`) and `A -> null`: updates both reservations, returns/audits/replays NEW `PlanIngredientId`.
  - Sibling own-plan line (`Pool=100, Line1=20, Line2=40, P2=40`, record `30 g` on Line 1): detects `10 g` pool shortfall instead of `0`.
  - Allocation ledger integrity: `currentRev.Amount != netStockEffect + sum(netAssociate)` returns `InvalidData` with zero writes.
- **API/Tool Impact:** None (fixes internal accounting bugs).
- **Targeted Integration:** None (no GET read path or schema change).

### Slice B — Mandatory Target-Plan Clarification, Plan-Grouped Tie Detection & Preview Confirmation Binding (`#2`)
- **Paths:**
  - `server/src/BrewBotApp.Application/BrewSessions/BrewSessionReservationImpactCalculator.cs`
  - `server/src/BrewBotApp.Application/BrewSessions/Commands/BrewSessionUsageCommands.cs` (if preview hash added per Ambiguity #3)
  - `server/src/BrewBotApp.Infrastructure/Repositories/BrewSessionUsageWriteRepository.cs`
  - `server/src/BrewBotApp.Infrastructure/Repositories/BrewSessionUsageWriteRepository.Corrections.cs`
  - `server/src/BrewBotApp.Infrastructure/Repositories/BrewSessionUsageWriteRepository.Helpers.cs`
  - `docs/agent-tools/sessions/usage-and-analysis.md` (if confirmation hash field added)
  - Tests: `BrewSessionReservationImpactCalculatorTests.cs`, `BrewSessionUsageWriteReplayTests.cs`
- **Independent RED Cases:**
  - Two rows of P1 (`2026-12-30`) + one row of P2 (`2026-12-30`) -> `RequiresTargetPlanClarification=true, ProposedAffectedPlanId=null`.
  - `ConfirmCrossPlanReservationImpact=true` with `TargetAffectedPlanId=null` while tied/unknown -> rejected / `ConfirmationRequired`, zero writes.
  - `BRE-05` with stale/non-impacted `TargetAffectedPlanId` -> `InvalidRequest("TargetAffectedPlanId")`, zero writes.
  - Concurrent change to other plan between preview and confirm -> returns updated `ConfirmationRequired` preview, zero writes.
- **Targeted Integration:** None.

### Slice C — `AssumedAvailable` Policy Provenance & Replacement Package Property Isolation (`#7`, `#8`)
- **Paths:**
  - `server/src/BrewBotApp.Infrastructure/Repositories/BrewSessionUsageWriteRepository.Helpers.cs`
  - `server/src/BrewBotApp.Infrastructure/Repositories/BrewSessionUsageWriteRepository.Corrections.cs`
  - `server/src/BrewBotApp.Infrastructure/Repositories/BrewSessionUsageWriteRepository.cs`
  - Tests: `BrewSessionUsageWriteReplayTests.cs`
- **Independent RED Cases:**
  - Salt plan line (`AssumedAvailable`) + Malt `CanonicalIngredientId` (no policy) -> `Conflict("StockMode")`, zero writes.
  - Plan line `AssumedAvailable` with null input `CanonicalIngredientId` whose plan canonical has explicit `Tracked` policy -> `Conflict("StockMode")`.
  - Non-existent `CanonicalIngredientId` -> `NotFound("CanonicalIngredientId")`, zero writes.
  - Package swap A (`AA=12%`) -> B (`AA=null`) without explicit patch -> `AlphaAcidPercent=null`, emits `UnknownHopAlphaAcid`; explicit `14%` patch -> `14%`; old revision of A untouched.
- **API/Tool Impact:** None (enforces existing contract).
- **Targeted Integration:** None.

### Slice D — `BRE-06` Replay Snapshot Fidelity, Audit Hardening & Timeline Diff/Lineage (`#14`, `#15`)
- **Paths:**
  - `server/src/BrewBotApp.Infrastructure/Repositories/BrewSessionUsageAuditSnapshots.cs`
  - `server/src/BrewBotApp.Application/BrewSessions/Models/Results/BrewSessionUsageRevisionSummary.cs`
  - `server/src/BrewBotApp.Infrastructure/Repositories/BrewSessionUsageWriteRepository.Corrections.cs`
  - `server/src/BrewBotApp.Infrastructure/Repositories/BrewSessionAnalysisReadRepository.cs`
  - `docs/agent-tools/sessions/usage-and-analysis.md`
  - Tests: `BrewSessionUsageWriteReplayTests.cs`, `BrewSessionAnalysisReadRepositoryTests.cs`
- **Independent RED Cases:**
  - `BRE-06` associate `60/100 g`, then another `20/100 g`, then replay first key -> replay preserves original `AssociationPreview` (`RemainingAllocatable=100, AlreadyAllocated=0`), zero new rows.
  - Corrupt non-string `status` or non-`Committed` status in audit JSON -> returns `InvalidData` without throwing `InvalidOperationException`.
  - Property-only correction (`AA 12% -> 14%` at `20 g` with `Reason`) -> timeline revision summary & event reflect changed property and reason.
  - Package swap (`oldUsageId -> newUsageId`) -> timeline filtered by `oldUsageId` AND by `newUsageId` both surface the swap event/lineage.
- **API/Tool Impact:** Updates `BrewSessionUsageRevisionSummary` and `brew_session_list_timeline` card in `docs/agent-tools/sessions/usage-and-analysis.md`.
- **Targeted Integration:** `sessions.timeline` remains deferred until `GRANT SELECT` on `brew_event` is provisioned for `inventory-history-v1` (document explicitly).

---

## 6. Verification, Limitations & Cleanup

- **Commands Executed (read-only discovery + hygiene checks):**
  - `git branch --show-current`, `git rev-parse HEAD`, `git status --short`, `git log --oneline ed4d309..HEAD`, `git show --stat bc7ae0a`, `git diff --stat ed4d309..HEAD`
  - `git diff --check` (verified below)
- **Limitations:** Discovery-only task per plan; no production code edited, no `dotnet build`/`dotnet test` executed, no database accessed, no external review register edited, and no commits made.
- **Cleanup:** No temporary files were created under `.artifacts/` or anywhere in the workspace. Only `docs/superpowers/reports/2026-12-23-usage-accounting-audit-antigravity.md` was written.

## Handoff Confirmation

All task commands and file writes have stopped. No background task commands remain running.
