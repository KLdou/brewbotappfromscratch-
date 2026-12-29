# P2-USAGE-PROOF — Antigravity Worker Report

- **Task ID:** `P2-USAGE-PROOF` (`sequence=1227`)
- **Branch:** `feat/application` (no staging, no commit, no production or DB changes)
- **tests_final:** `true`
- **commands_stopped:** `true`

## Changes Implemented

1. **103.1 (Event metadata snapshot fidelity, behavioral RED -> GREEN):**
   - Added `UsageAutoRecalcTestSession_event_metadata_snapshots_track_baseline_replacements_clear_and_disposed_identity` in `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewSessionUsageProofTests.cs`; recorded behavioral RED before changing the fake (`.artifacts/p2usageproof/red-103-1/focused.log`).
   - Updated `UsageAutoRecalcTestSession` in `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewSessionUsageAutoRecalculationTests.cs` to capture `BrewEventRow.Metadata` on every `CaptureSnapshot()` keyed by `(eventId, JsonDocument reference identity)` (`capturedEventMetadataById`), reusing cached text for the same event + document identity (including disposed unchanged documents), updating on document replacement or `null` clear, and throwing `ObjectDisposedException` on uncaptured disposed documents instead of silently mapping to `null`.
2. **103.2 (Correction event lineage & negative controls):**
   - Added `AssertCorrectionEventLineage` and `AssertCorrectionEventLineage_rejects_malformed_lineage_for_Correct_Void_and_PackageSwap` in `BrewSessionUsageProofTests.cs` asserting snapshot scalar keys (`UserId`, `OperationId`, `UsageId`, `before`/`after` usage & revision links, `voidRevisionId`, `IsVoid`, active pointer) and proving malformed `Correct`, `Void`, and `PackageSwap` payloads are rejected.
   - Updated `BrewSessionUsageCorrectionEventTests.cs` to seed a prior committed correction with non-empty `MetadataJson` before late-stage rollback, verify its non-empty payload survives rollback, and run `AssertCorrectionEventLineage` on tentative rollback snapshots and committed success snapshots for `Correct`, `PackageSwap`, and `Void`.
3. **83.1–83.3 (All 5 rollback paths, consistent stock ledger, prior calculation survival):**
   - Extended `UsageDurableSnapshot` and `AssertSnapshotsEqual` with `UsageSnap.UserId`, `EventSnap.UserId`, `TxSnap.CorrectionOfId`, `CalculationMeasurementInputs`, and `MeasurementCorrections`.
   - Updated all 5 rollback paths in `StageAsync_failure_rolls_back_cleanly_across_all_5_usage_paths` (`Record`, `Correct`, `Void`, `PackageSwap`, `Associate`) to seed a real prior calculation via `RecordIngredientUsageAsync`, assert tentative persisted `CurrentRevisionId` / `UsageId` / `IsVoid` / `OperationId` at writer entry, assert consistent stock balances (200->170->160 / 200 / 200&170) and `CorrectionOfId == origTxId`, and prove the prior `CurrentCalculationId`, `Calculations`, `CalculationUsageInputs`, `CalculationMeasurementInputs`, and `MeasurementCorrections` survive rollback.

## Verification Evidence

- **Environment:** `CPU_COUNT=16`, `CONFIG=Release`, `MAX_CPU_COUNT=0`, `MAX_PARALLEL_THREADS=0` (`.artifacts/p2usageproof/final-1/env.txt`).
- **RED (103.1 before fake edit):** `scripts/run-task-gates.ps1 -OutDir .artifacts/p2usageproof/red-103-1 -Phase baseline -SkipFull -FocusedFilter 'FullyQualifiedName~UsageAutoRecalcTestSession_event_metadata_snapshots_track_baseline_replacements_clear_and_disposed_identity' -FocusedProject infra` -> build exit 0 (13.9s), focused exit 1 (3.72s, `0/1` passed, `1` failed as expected; TRX: `.artifacts/p2usageproof/red-103-1/trx-focused/focused.trx`).
- **Style:** `dotnet csharpier format` + `dotnet csharpier check` on the 3 test files -> exit 0 (934ms check).
- **Final gate:** `scripts/run-task-gates.ps1 -OutDir .artifacts/p2usageproof/final-1 -Phase final -FocusedFilter 'FullyQualifiedName~BrewSessionUsageAutoRecalculationTests' -FocusedProject infra` -> `ALL_PASSED=True` (`.artifacts/p2usageproof/final-1/summary.json`):
  - `diff-check` / `diff-check-staged` / `git-status`: exit 0 (0.25s / 0.22s / 0.22s)
  - `build` (Release `-m`): exit 0, 6.76s, 0 warnings, 0 errors (`.artifacts/p2usageproof/final-1/build.log`)
  - `focused` (`BrewSessionUsageAutoRecalculationTests`, `net10.0` Release `--no-build --no-restore`): PASS, 91/0/0 (91 executed), 23.27s, exit 0 (`.artifacts/p2usageproof/final-1/trx-focused/focused.trx`)
  - `app` (`Application.Tests`, `net10.0` Release `--no-build --no-restore`): PASS, 1418/0/0 (1418 executed), 5.33s, exit 0 (`.artifacts/p2usageproof/final-1/trx-app/app.trx`)
  - `infra` (`Infrastructure.Tests`, `net10.0` Release `--no-build --no-restore`): PASS, 3753/0/0 (3753 executed), 59.72s, exit 0 (`.artifacts/p2usageproof/final-1/trx-infra/infra.trx`)
  - Concurrent wall time: `59.72s`.

## Limitations & Pending Checks

- Offline in-memory UoW/snapshot verification only; no live PostgreSQL, physical transaction rollback, or integration suites were run (not authorized / out of scope).
- All task writes and background commands have stopped prior to publishing `RESULT`.
