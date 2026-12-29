# P2-USAGE-PROOF-C1 — Usage Rollback and Event Lineage (C1 Addendum)

- **Task ID:** `P2-USAGE-PROOF-C1` (correction round 1)
- **Plan:** `docs/superpowers/plans/2026-12-30-usage-proof.md` (C1 addendum)
- **Scope:** `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewSessionUsageCorrectionEventTests.cs` only; all prior files preserved unchanged.
- **Outcome:** `completed`
- **tests_final:** `true`

## Changes Made

In `Correction_event_metadata_late_recalculation_failure_rolls_back_flushed_metadata_for_Correct_Void_and_PackageSwap_while_success_persists_it`:
1. **Original recorded event checks restored in both paths:** after `RecordIngredientUsageAsync` in both `AssertLateStageFailureRollsBackCorrectionEventAsync` and the committed control block, asserted `Assert.Single(afterRecord.Events)` with `Kind == "IngredientUsageRecorded"`, `OperationId == rec.Value.OperationId`, and `MetadataJson == null`.
2. **Rollback baseline preservation:** asserted `originalRecordEvent` is contained in `baseline.Events` (count 2) alongside `preexistingCorrEvent` before triggering late-stage failure, and preserved by `AssertSnapshotsEqual(baseline, durableAfter)` after rollback.
3. **Committed Correct / PackageSwap / Void exact counts and immutable history:** asserted `durableAfterCorr.Events.Length == 2` (preserving `originalRecordEvent`), `durableAfterSwap.Events.Length == 3` (preserving `originalRecordEvent` and `durableCorrEvent`), and `durableAfterVoid.Events.Length == 4` (preserving `originalRecordEvent`, `durableCorrEvent`, and `durableSwapEvent`).
4. **Tentative-to-committed event equality for all three spies:** asserted `CallCount == 1`, expected `CommitCount` (2/3/4), `RollbackCount == 0`, `TentativeSnapshot == null`, and full `EventSnap` equality between the tentative event at writer entry and the committed durable event for `corrSpy`, `swapSpy`, and `voidSpy`.

## Verification

- **Style check:**
  - `dotnet csharpier check server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewSessionUsageCorrectionEventTests.cs` -> exit `0` (`Checked 1 files in 594ms`).
- **Final gates (`-SkipFull`, Release, offline, no live DB):**
  - `.\scripts\run-task-gates.ps1 -OutDir .artifacts\p2usageproofc1\final-1 -Phase final -SkipFull -FocusedFilter "FullyQualifiedName~BrewSessionUsageAutoRecalculationTests" -FocusedProject infra -Configuration Release` -> exit `0`, `ALL_PASSED=True`.
  - Concurrency: `MaxCpuCount=0`, `MaxParallelThreads=0` (script defaults).
  - `diff-check`: exit `0`, `0.25s`; `diff-check-staged`: exit `0`, `0.21s`; `git-status`: exit `0`, `0.22s`.
  - `build` (Release solution `-m`): exit `0`, `14.06s`, `warnings=0`, `errors=0`.
  - `focused` (`FullyQualifiedName~BrewSessionUsageAutoRecalculationTests`): exit `0`, `23.82s`, `total=91`, `executed=91`, `passed=91`, `failed=0`, `skipped=0`.
  - Retained evidence: `.artifacts/p2usageproofc1/final-1/summary.json`, `.artifacts/p2usageproofc1/final-1/trx-focused/focused.trx`, and per-step `.log`/`.exit`/`.elapsed` files.

## Cleanup, Limitations & Handoff

- No production files, database, or prior proof/test files were modified. No git staging or commit was performed.
- Full test suite was intentionally skipped per C1 addendum (`-SkipFull`, test-only assertions).
- All task writes and commands have stopped.
