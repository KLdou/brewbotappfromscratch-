# P2-FG-HISTORY-282 — Historical Set OG Replay Unavailable FG Brix Check (Antigravity)

- **Task ID:** `P2-FG-HISTORY-282` (session `84eb78fe-8fae-4c6a-a9f1-f0de146f2c16`, base `feat/application` at `6ecb6e5`)
- **Outcome:** `completed`
- **`tests_final`:** `true` (no code, test, build-input, config, or fixture edits after `.artifacts/fg282/final`)
- **Commands/writes stopped:** `true`

## Finding Validation (ExternalReview P2 #28.2)

Confirmed against `BrewMeasurementCorrectionService.cs` (lines 289-305, 324-334, 407-435), `BrewMeasurementWriteRepository.Selections.cs` (lines 366-396), and `BrewMeasurementWriteRepository.SelectionHistory.cs` (lines 764-795):
- On `Set OG` with a dependent refractometer FG (`AlcoholPresent`), `BrewMeasurementCorrectionService.ComputeCorrection` computes `ogOutcome` first and carries `ogOutcome.DerivedExtractBrix` (exact `CorrectedValue` when `CorrectedUnit == "Brix"`) into late `Unavailable` FG outcomes (overflow, calculator failure, numeric range).
- Previously, `ValidateSelectionDependentCorrections` checked `ogCorr.State == "Calculated"` and `dep.OriginalExtractBrix == ogCorr.CorrectedValue` (for `Brix` OG) only when `dep.State == "Calculated"`, allowing tampered `Unavailable` FG rows+audits with mismatched `OriginalExtractBrix` or an `Unavailable` OG to replay.

## Changed Files

- `server/src/BrewBotApp.Infrastructure/Repositories/BrewMeasurementWriteRepository.SelectionHistory.cs`: in `ValidateSelectionDependentCorrections`, separated the `Calculated`-only requirement (`OriginalExtractRevisionId` and `OriginalExtractBrix` required) from the `dep.OriginalExtractBrix.HasValue` consistency guard (requires `ogCorr.State == "Calculated"`, `dep.OriginalExtractRevisionId == command.ExpectedCurrentRevisionId`, and `dep.OriginalExtractBrix == ogCorr.CorrectedValue` when `ogCorr.CorrectedUnit == "Brix"`). No reverse conversion from `SG`, no recalculation during replay, early `Unavailable` without Brix and `Clear` unchanged.
- `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewMeasurementWriteSelectionHistoryTests.cs`: added two `[Fact]` tests covering v2 and v1 audits for late-failure `Unavailable` FG (matching Brix positive control, tampered row+audit Brix mismatch rejection, `Unavailable` OG + saved FG Brix rejection), early-failure `Unavailable` FG without Brix (both `Unavailable` OG and non-Brix FG raw unit), and Hydrometer `SG` OG + late-failure `Unavailable` FG.

## Verification & Evidence

Environment: `CPU_COUNT=16`, `CONFIG=Release`, `MAX_CPU_COUNT=0`, `MAX_PARALLEL_THREADS=0`, `PS_VERSION=5.1.26100.9168`.

- **RED command:** `./scripts/run-task-gates.ps1 -OutDir .artifacts/fg282/red-v2 -Phase red -SkipFull -FocusedProject infra -FocusedFilter 'FullyQualifiedName~BrewMeasurementWriteSelectionHistoryTests|FullyQualifiedName~BrewMeasurementWriteHistoryTests'`
  - `build` (Release, `-m`): passed, 0 warnings / 0 errors, 6.17s, exit 0
  - `focused` (infra): failed (expected behavioral RED), 20 passed / 1 failed / 0 skipped (21 executed), 11.71s, exit 1 — first failure: `ChangeSelectionAsync_Set_OG_replay_enforces_dependent_FG_Brix_consistency_when_FG_is_Unavailable_for_v2_and_v1_audits` (`Assert.False() Failure`, Expected `False`, Actual `True` on tampered `13.5m` Brix), log `.artifacts/fg282/red-v2/focused.log`
- **Final command:** `./scripts/run-task-gates.ps1 -OutDir .artifacts/fg282/final -Phase final -FocusedProject infra -FocusedFilter 'FullyQualifiedName~BrewMeasurementWriteSelectionHistoryTests|FullyQualifiedName~BrewMeasurementWriteHistoryTests'`
  - `diff-check`: passed, 0.1s, exit 0; `git-status`: passed, 0.06s, exit 0
  - `build` (Release, `-m`): passed, 0 warnings / 0 errors, 4.93s, exit 0
  - `focused` (infra): passed, 21 passed / 0 failed / 0 skipped (21 executed), 11.66s, exit 0
  - `app` (`Application.Tests`, concurrent): passed, 1345 passed / 0 failed / 0 skipped (1345 executed), 4.68s, exit 0
  - `infra` (`Infrastructure.Tests`, concurrent): passed, 3580 passed / 0 failed / 0 skipped (3580 executed), 71.32s, exit 0 (`CONCURRENT_WALL=73.4s`)
- **Retained evidence:**
  - RED: `.artifacts/fg282/red-v2/{summary.json,env.txt,git-status.txt,build.log,focused.log,trx-focused/focused.trx}`
  - Final: `.artifacts/fg282/final/{summary.json,env.txt,git-status.txt,diff-check.log,build.log,focused.log,app.log,infra.log,trx-focused/focused.trx,trx-app/app.trx,trx-infra/infra.trx}`

## Cleanup, Limitations & Unselected Checks

- Removed superseded compile-error attempt `.artifacts/fg282/red/` (`SampleTemperatureC` -> `TemperatureC` typo in test); retained `.artifacts/fg282/red-v2/` and `.artifacts/fg282/final/` for Codex review.
- No live PostgreSQL/DB integration tests run (not authorized, no schema/SQL changes). Formatting runs at pre-commit. No P3 changes. No staging or commit performed.
- All task commands and file writes have stopped before publishing `RESULT`.
