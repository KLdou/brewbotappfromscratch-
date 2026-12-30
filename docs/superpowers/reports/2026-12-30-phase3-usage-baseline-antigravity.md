# ER-USAGE-BASELINE — Antigravity Worker Report

- **Task:** `ER-USAGE-BASELINE` (`S2-140.01`, review `345d91e`)
- **Branch / Base:** `feat/telegram-ai` @ `661efd2` (no commits made)
- **Changed files:**
  - `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewSessionUsageAutoRecalculationTests.cs`
  - `docs/superpowers/reports/2026-12-30-phase3-usage-baseline-antigravity.md`
- **`tests_final`:** `true` (all final gates passed on unchanged final code/test inputs; only this report and mailbox `RESULT` written afterward)

## Summary of Changes

1. **Behavioral RED first:** Added case 5 baseline, writer-entry, and post-rollback assertions to `StageAsync_failure_rolls_back_cleanly_across_all_5_usage_paths` (and added `UserId`/`Reason` to `TxSnap` and `UserId` to `OpSnap`) before fixing the baseline seed. Confirmed RED failure on `package1` remaining at `200 g` instead of `150 g`.
2. **Baseline & fake fix:** Replaced the raw ad-hoc `-50 g` transaction insert in case 5 with `InventoryBalanceRepository.CorrectPackageBalanceAsync` (`IdempotencyKey: "seed-standalone-debit-assoc"`, `Reason: "Standalone hop weigh-out"`, `package1` `200 g v1 -> 150 g v2`), producing a realistic owner-bound `CorrectInventoryPackageBalance` operation, `InventoryPackageBalanceCorrected` audit, and matching `ManualAdjustment` transaction. Updated `UsageAutoRecalcTestSession.FlushAsync` to advance `InventoryItemRow.ConcurrencyVersion` when package `CurrentAmount` or `PackageState` changes.
3. **Invariants verified:** Preserved prior calculation (`priorCalcId`), unrelated `package2` (`190 g v2`), all existing rollback assertions, and the durable success control (case 6). Confirmed at baseline, writer entry, and after durable rollback that the original `-50 g` debit, operation, quantity (`150 g`), version (`2`), `package2`, and transactions persist unchanged with no second debit; verified exactly one new positive `20 g` `Associate` allocation at writer entry linked to the new usage and original transaction, and verified no tentative association edits survive rollback.

## Verification Evidence

Environment: `CPU_COUNT=16`, `CONFIG=Release`, `RunConfiguration.MaxCpuCount=0`, `xUnit.MaxParallelThreads=0`.

- **RED baseline:** `./scripts/run-task-gates.ps1 -Phase baseline -OutDir .artifacts/erusage/red -FocusedProject infra -FocusedFilter 'FullyQualifiedName~BrewSessionUsageAutoRecalculationTests' -SkipFull`
  - `build`: PASS, 0 warnings / 0 errors, elapsed `46.6s`, exit `0`
  - `focused (infra)`: FAIL (expected RED), passed `90` / failed `1` / skipped `0` (executed `91`), elapsed `26.42s`, exit `1` — `StageAsync_failure_rolls_back_cleanly_across_all_5_usage_paths` failed at `Assert.Equal(150m, baselinePkg1.CurrentAmount)` (`Expected: 150`, `Actual: 200`); log `.artifacts/erusage/red/focused.log`
- **Final gates:** `./scripts/run-task-gates.ps1 -Phase final -OutDir .artifacts/erusage/final-2 -FocusedProject infra -FocusedFilter 'FullyQualifiedName~BrewSessionUsageAutoRecalculationTests'` (used fresh `final-2` after fixing a `TransactionId` -> `InventoryTransactionId` compile typo in the initial `final` attempt)
  - `diff-check` / `diff-check-staged` / `git-status`: PASS, exit `0` (`0.25s` / `0.21s` / `0.21s`)
  - `build`: PASS, 0 warnings / 0 errors, elapsed `23.45s`, exit `0`
  - `focused (infra)`: PASS, passed `91` / failed `0` / skipped `0` (executed `91`), elapsed `25.93s`, exit `0`
  - `app` (`Application.Tests`): PASS, passed `1805` / failed `0` / skipped `0` (executed `1805`), elapsed `5.78s`, exit `0`
  - `infra` (`Infrastructure.Tests`): PASS, passed `3784` / failed `0` / skipped `0` (executed `3784`), elapsed `61.04s`, exit `0` (`CONCURRENT_WALL=61.03s`)

## Retained Artifacts, Cleanup & Limitations

- **Retained:** `.artifacts/erusage/red/` (`summary.json`, logs, `.exit`, `trx-focused/focused.trx`) and `.artifacts/erusage/final-2/` (`summary.json`, `env.txt`, `git-status.txt`, logs, `.exit`, `trx-focused/focused.trx`, `trx-app/app.trx`, `trx-infra/infra.trx`).
- **Cleaned:** Removed obsolete compile-error directory `.artifacts/erusage/final/`.
- **Limitations / deferred:** Offline unit/fake harness (`UsageAutoRecalcTestSession` + `NoOpDbInterceptor`) — no real PostgreSQL execution claimed. No DB, migrations, production code, shared helpers, runtime wiring, or other fixtures were modified. Code style formatting runs at pre-commit (`skip_style=true` in task gates). Prior GET integration results remain referenced in `92f5ea0`.
- **Stop confirmation:** All task file writes and background commands have stopped prior to publishing `RESULT`.
