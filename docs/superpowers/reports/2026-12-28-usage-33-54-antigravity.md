# P2-USAGE-33-54 — Plan-Link Evidence and Terminal Pins (Antigravity)

- **Task ID:** `P2-USAGE-33-54` (session `84eb78fe-8fae-4c6a-a9f1-f0de146f2c16`, base `feat/application` at `6f70f03`)
- **Outcome:** `completed`
- **`tests_final`:** `true` (no code, test, build-input, config, or fixture edits after `.artifacts/usage3354/final-v3`)
- **Commands/writes stopped:** `true`

## Per-ID Findings Validation

- **33.1 (`ExternalReview/brewbot-review-1b9858c009cd.md:7`) — Confirmed:** `BrewSessionUsageCommands` allows explicit `planIngredientId: null` on `Void`, passes it in `PreparedCorrectBrewIngredientUsage` (with request hash intact), and `BrewSessionAnalysisReadRepository.Timeline` already accepts `explicitPlanLineDetach: true` when `after == null`. However, `BrewSessionUsageWriteRepository.Corrections.cs` hardcoded `explicitPlanLineDetach: false` on `Void` while computing `command.PlanIngredientId.IsSpecified && !command.PlanIngredientId.Value.HasValue` on `Correct` and `PackageSwap`.
- **54.1 (`ExternalReview/brewbot-review-cb5b724527de.md:6`) — Confirmed:** `BrewSessionUsageWriteRepository.Projection.cs` required live non-archived packages for all own `Active` or `Fulfilled` reservations even on terminal sessions (`SessionIsActive == false`), rejecting valid terminal usage from live package B (`PackageDeltas={B:-5}`) with `InvalidData("InventoryItemId")` when an immutable own `Fulfilled` historical pin (`ReservedAmount == 0`) pointed to an empty archived package A.
- **54.2 (`ExternalReview/brewbot-review-cb5b724527de.md:14`) — Confirmed:** `BrewSessionUsageWriteRepository.ProjectionHistory.cs` dropped `ReservationEventRow` identity and deltas (`FulfilledDelta`, `ReservedDelta`) and collapsed duplicates via `.Distinct()` on `(ReservationId, PlanIngredientId)` without checking `rev1.Amount`/`rev1.Unit`, allowing impossible `+6g` or duplicate `+4g` events on a `5g` usage rev1.

## Changed Files

- `server/src/BrewBotApp.Infrastructure/Repositories/BrewSessionUsageWriteRepository.Corrections.cs`:
  - **33.1:** Computed `explicitPlanLineDetach: command.PlanIngredientId.IsSpecified && !command.PlanIngredientId.Value.HasValue` on `Void` using the same criterion as `Correct` and `PackageSwap`; preserved `after = null`, `changes = {}`, void revision, stock restoration, history, and request hash.
- `server/src/BrewBotApp.Infrastructure/Repositories/BrewSessionUsageWriteRepository.Projection.cs`:
  - **54.1:** Skipped terminal immutable own `Fulfilled` rows (`!request.SessionIsActive && Status == "Fulfilled" && ReservedAmount == 0m`) in both `ownTouchedReservations` seed discovery and `ownResRows` validation/collection, so archived A is neither required nor provides supply. Preserved fail-closed rejection for active positive reservations on terminal sessions, corrupted `Fulfilled` rows with `ReservedAmount != 0m`, and all active-session pin protections.
- `server/src/BrewBotApp.Infrastructure/Repositories/BrewSessionUsageWriteRepository.ProjectionHistory.cs`:
  - **54.2:** Loaded `rev1.Amount` and `rev1.Unit`, projected `e.Id`, `e.FulfilledDelta`, `e.ReservedDelta` without collapsing duplicate events via `.Distinct()`, and failed closed (`InvalidData("PlanIngredientId")`) on duplicate events (`matches.Count > 1`), unit mismatch, non-positive rev1 amount, `FulfilledDelta > rev1.Amount`, `ReservedDelta > 0m`, or `ReservedDelta < -FulfilledDelta`, while preserving valid partial fulfillment (`+3g` on `5g`) and zero-delta ignore behavior.
- `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewSessionUsageCorrectionEventTests.cs`: added regression test for #33.1 comparing omitted vs explicit `null` `PlanIngredientId` on `Void` for two equivalent linked usages.
- `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewSessionUsageProjectionInputTests.cs`: added regression test for #54.1 (20/20 fulfilled on archived A, live B=15 with other plan reserving 15, extra 5g from B -> `Valid`, 0 own updates, `-5` other plan; plus terminal active-positive rejection and active-session archived pin rejection controls).
- `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewSessionUsageProjectionHistoryTests.cs`: added regression test for #54.2 (`5g` usage rev1: rejects `+6g`, two `+4g` on same reservation, and contradictory `ReservedDelta`; accepts `+3g`).
- `docs/agent-tools/sessions/usage-and-analysis.md`: clarified `explicitPlanLineDetach` contract across `Correct`/`Void`/`PackageSwap`.

## Verification & Evidence

Environment: `CPU_COUNT=16`, `CONFIG=Release`, `MAX_CPU_COUNT=0`, `MAX_PARALLEL_THREADS=0`, `PS_VERSION=5.1.26100.9168`.

- **RED (#54.1, #54.2):** `./scripts/run-task-gates.ps1 -OutDir .artifacts/usage3354/red-v4 -Phase red -SkipFull -FocusedProject infra -FocusedFilter 'FullyQualifiedName~BrewSessionUsage'`
  - `build` (Release, `-m`): passed, 0 warnings / 0 errors, 21.88s, exit 0
  - `focused` (infra): failed (behavioral RED), 150 passed / 3 failed / 0 skipped (153 executed), 24.51s, exit 1 — #54.1 (`InvalidData("InventoryItemId")`), #54.2 (`Expected: False, Actual: True` on `+6g`), log `.artifacts/usage3354/red-v4/focused.log`
- **RED (#33.1):** `./scripts/run-task-gates.ps1 -OutDir .artifacts/usage3354/red-33-1 -Phase red -SkipFull -FocusedProject infra -FocusedFilter 'FullyQualifiedName~Correction_event_metadata_distinguishes_explicit_null_plan_line_patch_from_omitted_patch_on_Void'`
  - `build` (Release, `-m`): passed, 0 warnings / 0 errors, 31.91s, exit 0
  - `focused` (infra): failed (behavioral RED), 0 passed / 1 failed / 0 skipped (1 executed), 9.56s, exit 1 — `Expected: True, Actual: False` on `explicitPlanLineDetach`, log `.artifacts/usage3354/red-33-1/focused.log`
- **Final command:** `./scripts/run-task-gates.ps1 -OutDir .artifacts/usage3354/final-v3 -Phase final -FocusedProject infra -FocusedFilter 'FullyQualifiedName~BrewSessionUsage'`
  - `diff-check`: passed, 0.10s, exit 0; `git-status`: passed, 0.07s, exit 0
  - `build` (Release, `-m`): passed, 0 warnings / 0 errors, 20.00s, exit 0
  - `focused` (infra): passed, 153 passed / 0 failed / 0 skipped (153 executed), 21.95s, exit 0
  - `app` (`Application.Tests`, concurrent): passed, 1350 passed / 0 failed / 0 skipped (1350 executed), 4.37s, exit 0
  - `infra` (`Infrastructure.Tests`, concurrent): passed, 3589 passed / 0 failed / 0 skipped (3589 executed), 54.84s, exit 0 (`CONCURRENT_WALL=56.91s`)
- **Retained evidence:** `.artifacts/usage3354/{red-v4,red-33-1,final-v3}/{summary.json,env.txt,git-status.txt,build.log,focused.log,trx-focused/focused.trx}` (+ `diff-check.log,app.log,infra.log,trx-app/app.trx,trx-infra/infra.trx` in `final-v3`).

## Cleanup, Limitations & Unselected Checks

- Removed superseded intermediate directories `.artifacts/usage3354/{red,red-v2,red-v3,final,final-v2}`; retained `.artifacts/usage3354/{red-v4,red-33-1,final-v3}/` for Codex review.
- No live DB, schema, migration, config, P3, or 33.2/33.3 rework changes. Formatting runs at pre-commit. No staging or commit performed.
- All task commands and file writes have stopped before publishing `RESULT`.
