# P2-PIN-51 — physical backing for a pinned canonical plan line (Antigravity / Gemini)

- **Task ID:** `P2-PIN-51` | **Branch:** `feat/application` (`1aee953`) | **Plan:** `docs/superpowers/plans/2026-12-28-pin-51.md`
- **Outcome:** `completed` | **tests_final:** `true`

## Independent Validation (`#51.1`)

- **Confirmed (`ExternalReview/brewbot-review-bc7ae0a8cce7.md:8`):**
  - In `BrewPlanReservationReadRepository.GetPlanCoverageAsync`, pool aggregation (`lines 236-294`) correctly attributed pinned reservations only to non-archived, unit-matching owner packages (ignoring archived/missing/unit-mismatched pins and using the package's current canonical).
  - However, per-line physical backing for a canonical ingredient (`lines 418-425`) ignored `planRes.InventoryItemId` and unconditionally decremented `remainingCanonicalBacking[(ing.CanonicalIngredientId, ing.Unit)]`.
  - Consequently, for a `Planned` revision with two canonical `K` lines (60g active pinned to archived `A`, 100g active unpinned) and only live `B` (100g `K`), `PhysicalBackingShortfallAmount` was reported as `0 / 60` instead of `60 / 0`, and a live pinned line with limited stock could borrow backing from `B`.

## Changes

- `server/src/BrewBotApp.Infrastructure/Repositories/BrewPlanReservationReadRepository.cs`:
  - Projected `RequiredUnit` on `PlanRevisionReservationProjection` (`BuildPlanRevisionReservationsQueryable`).
  - Included active positive pinned `planReservations` `InventoryItemId`s alongside `unmappedPackageIds` when loading non-archived owner packages (`explicitPackageIds`), so live pinned packages (including reclassified ones) are resolved into `packageById` and their actual canonical pools while archived/foreign/missing packages remain excluded.
  - In the canonical active-reservation branch of `GetPlanCoverageAsync`: when `planRes.InventoryItemId` is set, resolved the pinned package in `packageById` matching `planRes.RequiredUnit`. If outside the active pool (archived, missing, foreign owner, or unit mismatch), attributed full `thisPlanReserved` to `backingShortfall` without decrementing `remainingCanonicalBacking`. If in the active pool, capped backed amount by `remainingPackageBacking[(pkgId, resUnit)]` (and `remainingCanonicalBacking[(pkg.CanonicalIngredientId, resUnit)]` when mapped), updating both remaining counters so no package or canonical pool is borrowed or double-counted. Preserved unpinned, fulfilled, draft, unmapped, and line-ordering semantics with zero writes or contract changes.
- `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewPlanReservationReadRepositoryTests.cs`:
  - Added `GetPlanCoverageAsync_pinned_archived_package_attributes_backing_shortfall_to_pinned_line_without_draining_canonical_pool` (Planned canonical `K`: 60g pinned to archived `A` + 100g unpinned, live `B` = 100g -> `PhysicalBackingShortfallAmount` `60 / 0`, unchanged free stock `0` and reservation amounts `60 / 100`).
  - Added `GetPlanCoverageAsync_live_pinned_canonical_line_respects_package_cap_ordering_no_double_count_and_mismatched_pins` (live pin cap `30 / 0`, reverse ordering `120 / 60` on `130` pool -> `0 / 50` without double-counting, plus missing, foreign-owner, unit-mismatched, and reclassified-canonical pins).

## Verification Evidence

Environment: `CPU_COUNT=16`, `CONFIG=Release`, `MAX_CPU_COUNT=0`, `MAX_PARALLEL_THREADS=0`.

- **RED (`scripts/run-task-gates.ps1 -OutDir .artifacts/pin51/red -Phase red -SkipFull -FocusedProject infra -FocusedFilter 'FullyQualifiedName~BrewPlanReservationReadRepositoryTests'`):**
  - `diff-check`: exit `0` (`0.1s`) | `git-status`: exit `0` (`0.07s`) | `build`: exit `0`, `0 warnings / 0 errors` (`19.96s`)
  - `focused`: exit `1`, `8/10 passed, 2 failed` (`9.66s`, behavioral failures: `Expected: 60 / Actual: 0` and `Expected: 30 / Actual: 0`) — `.artifacts/pin51/red/focused.log`, `.artifacts/pin51/red/trx-focused/focused.trx`, `.artifacts/pin51/red/summary.json`
- **FINAL (`scripts/run-task-gates.ps1 -OutDir .artifacts/pin51/final -Phase final -FocusedProject infra -FocusedFilter 'FullyQualifiedName~BrewPlanReservationReadRepositoryTests'`):**
  - `diff-check`: exit `0` (`0.08s`) | `git-status`: exit `0` (`0.06s`) | `build`: exit `0`, `0 warnings / 0 errors` (`31.4s`)
  - `focused`: exit `0`, `10/10 passed` (`9.05s`) — `.artifacts/pin51/final/trx-focused/focused.trx`
  - `Application.Tests`: exit `0`, `1350/1350 passed` (`4.69s`) — `.artifacts/pin51/final/trx-app/app.trx`
  - `Infrastructure.Tests`: exit `0`, `3596/3596 passed` (`65.23s`) — `.artifacts/pin51/final/trx-infra/infra.trx`
  - `CONCURRENT_WALL=67.32s`, `ALL_PASSED=True` — `.artifacts/pin51/final/summary.json`
- **Persistent read-only GET (`dotnet test BrewBotApp.Get.IntegrationTests -c Release --no-build --filter 'FullyQualifiedName~BrewPlanReservationReadTests.GetPlanCoverageAsync'` with `.env.get-tests.local`, no provisioning/writes):**
  - `get`: exit `0`, `1/1 passed, 0 failed, 0 skipped` (`10.66s` wall, `629 ms` test) — `.artifacts/pin51/get/get.log`, `.artifacts/pin51/get/get.exit`, `.artifacts/pin51/get/get-plan-coverage.trx`
- **Style check (read-only after final tests):** `dotnet csharpier check` on both edited `.cs` files — exit `0` (`Checked 2 files in 784ms`). `git diff --check` — exit `0`.

## Cleanup, Limitations & Status

- **Retained evidence:** `.artifacts/pin51/red/`, `.artifacts/pin51/final/`, and `.artifacts/pin51/get/` (superseded compile-error RED folder removed before clean RED capture).
- **Unselected / out-of-scope:** Mutating DB integration tests, DB provisioning/refresh, staging, commits, and P3 items (not authorized / out of scope).
- **Stopped confirmation:** All task writes and commands have stopped (`commands_stopped = true`). No files were modified after final verification.
