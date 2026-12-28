# P2-PROJECTION-41-48 — storage precision and historical association (Antigravity / Gemini)

- **Task ID:** `P2-PROJECTION-41-48` | **Branch:** `feat/application` (`7658251`) | **Plan:** `docs/superpowers/plans/2026-12-28-projection-41-48.md`
- **Outcome:** `completed` | **tests_final:** `true`

## Independent Validation & Changes

1. **`#41.2` (`ExternalReview/brewbot-review-4f05b70e47c8.md:13`) — Confirmed & Fixed:**
   - **Root cause:** `ValidateProjectionRequestShape` (`BrewSessionUsageWriteRepository.Projection.cs`) and `ValidateSequentialTransitions` (`BrewSessionUsageWriteRepository.ApplyProjection.cs`) enforced range/sign/integer-`each` checks, but did not enforce `NUMERIC(18,6)` representability on `ProposedAmount`, signed `PackageDeltas`, or staged reservation deltas/totals. Sub-micro amounts like `0.0000004 g` / `0.0000005 g` passed `Build -> Apply` and would silently round in PostgreSQL `numeric(18,6)`.
   - **Fix:** Added `IsRepresentableNumeric18Scale6(decimal)` reusing `InventoryAuditJson.MaxNumeric18Scale6` (`[-999999999999.999999, 999999999999.999999]` and `decimal.Round(value, 6, MidpointRounding.AwayFromZero) == value` — preserves `0m`, representable trailing zeros, and never throws on extreme negative values like `decimal.MinValue`). Enforced independently on `request.ProposedAmount` (`InvalidData("ProposedAmount")` after operation sign/zero checks so `ProjectionRequest` contracts stay intact), each signed `PackageDeltas` entry (`InvalidData("PackageDeltas")`), and in `ApplyProjection` (`FulfilledDelta`, `ReservedDelta`, `newFul`, `newRes`, `totalReduction`, `expectedDeficit` -> `InvalidData("ProjectionResult")`).
   - **Tests:** Added `Build_and_apply_rejects_sub_micro_numeric_18_6_deltas_and_stores_exact_0_000001g` in `BrewSessionUsageProjectionApplyTests.cs` covering `0.0000004 g`, `0.0000005 g`, bad signed delta, extreme negative/overflow values, direct `Apply` rejection with zero writes, representable trailing zeros (`0.000001000 g`), and exact `0.000001 g` `Build -> Apply` persistence.

2. **`#48.1` (`ExternalReview/brewbot-review-a8e5118fc202.md:6`) — Confirmed & Fixed:**
   - **Root cause:** `AssociateStandaloneTransactionAsync` allows preview on an archived empty package (`ArchivedAt != null, CurrentAmount == 0`), but on confirmation `BuildUsageProjectionAsync` placed the `Associate` source package ID into `requireAllIds` of `LoadNonArchivedPackagesIntoAsync` (`p.ArchivedAt == null`), failing with `InvalidData("InventoryItemId")` even for off-plan `Associate` with zero stock delta.
   - **Fix:** In `BrewSessionUsageWriteRepository.Projection.cs`, kept the `Associate` request contract (`PackageDeltas` with one zero delta) unchanged, separated `associateSourcePackageId` from `requiredNonArchivedSeedPackageIds` (preserving active pin rejection whenever an own reservation is pinned to the package, and preserving non-archived requirements for all non-`Associate` operations and live `Associate`). When `associateSourcePackageId` is not in non-archived `loadedPackages`, a single scalar `AsNoTracking()` EF query verifies `(UserId == ownerId && Id == assocPkgId && ArchivedAt != null && InitialUnit == unit)` and `CurrentAmount == 0m` (otherwise `InvalidData("InventoryItemId")`), keeping the archived package out of `loadedPackages` and `relevantCanonicals` (out of live supply even for the same canonical) without bypassing reservation impact checks or reinterpreting terminal pins (`#54.1`).
   - **Docs:** Clarified historical archived-package `Associate` behavior in `docs/agent-tools/sessions/usage-and-analysis.md`.
   - **Tests:** Added `Projection_input_allows_historical_associate_on_archived_empty_package_while_excluding_it_from_live_supply_and_preserving_pins` (`BrewSessionUsageProjectionInputTests.cs`) and `Association_off_plan_succeeds_for_archived_empty_package_with_preview_confirm_and_replay_without_stock_changes` (`BrewSessionUsageAssociationImpactTests.cs`).

## Verification Evidence

Environment: `CPU_COUNT=16`, `CONFIG=Release`, `MAX_CPU_COUNT=0`, `MAX_PARALLEL_THREADS=0`.

- **RED (`scripts/run-task-gates.ps1 -OutDir .artifacts/projection4148/red -Phase red -SkipFull -FocusedProject infra -FocusedFilter 'FullyQualifiedName~BrewSessionUsage'`):**
  - `diff-check`: exit `0` (`0.1s`) | `git-status`: exit `0` (`0.07s`) | `build`: exit `0`, `0 warnings / 0 errors` (`21.6s`)
  - `focused`: exit `1`, `153/156 passed, 3 failed` (`25.29s`, all 3 new tests failed behaviorally on `#41.2` sub-micro precision and `#48.1` archived `Associate`) — `.artifacts/projection4148/red/focused.log`, `.artifacts/projection4148/red/trx-focused/focused.trx`, `.artifacts/projection4148/red/summary.json`
- **FINAL (`scripts/run-task-gates.ps1 -OutDir .artifacts/projection4148/final -Phase final -FocusedProject infra -FocusedFilter 'FullyQualifiedName~BrewSessionUsage'`):**
  - `diff-check`: exit `0` (`0.1s`) | `git-status`: exit `0` (`0.07s`) | `build`: exit `0`, `0 warnings / 0 errors` (`22.22s`)
  - `focused`: exit `0`, `156/156 passed` (`22.45s`) — `.artifacts/projection4148/final/trx-focused/focused.trx`
  - `Application.Tests`: exit `0`, `1350/1350 passed` (`4.44s`) — `.artifacts/projection4148/final/trx-app/app.trx`
  - `Infrastructure.Tests`: exit `0`, `3594/3594 passed` (`64.24s`) — `.artifacts/projection4148/final/trx-infra/infra.trx`
  - `CONCURRENT_WALL=66.3s`, `ALL_PASSED=True` — `.artifacts/projection4148/final/summary.json`
- **Style check (read-only after final tests):** `dotnet csharpier check` on all 5 edited `.cs` files — exit `0` (`Checked 5 files in 1138ms`). `git diff --check` — exit `0`.

## Cleanup, Limitations & Status

- **Retained evidence:** `.artifacts/projection4148/red/` and `.artifacts/projection4148/final/` (superseded intermediate folders removed).
- **Unselected / out-of-scope:** Live PostgreSQL/DB migrations and integration tests, staging, commits, and P3 items (not authorized / out of scope).
- **Stopped confirmation:** All task writes and commands have stopped (`commands_stopped = true`). No files were modified after final verification.
