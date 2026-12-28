# P2-STOCK-EFFECT-56 — Implementer Report (Antigravity)

- **Task:** `P2-STOCK-EFFECT-56` (Phase 2 56.3 — physical movement validation before correction)
- **Branch / Base:** `feat/application` at `b996407`
- **Plan:** `docs/superpowers/plans/2026-12-28-stock-effect-validation.md`
- **Verdict:** **Verified** (`ExternalReview/brewbot-review-dd01b5d503dc.md:21` P2-3 confirmed at `dd01b5d503dc` and `HEAD` `b996407`). Normal writers (`RecordIngredientUsageAsync`, `CorrectIngredientUsageAsync`) create one `BrewUsage` (negative) or `Correction` (signed) `InventoryTransactionRow` per `StockEffect` allocation with matching `(UserId, InventoryItemId, OperationId)` and opposite signed delta, while DB constraints (`UsageLedgerAllocationRowConfiguration`) allow inconsistent persisted history (mismatched `AmountDelta`, duplicate `StockEffect` rows sharing one `TransactionId`, wrong `OperationId`/`Kind`). `ValidateAndComputeAllocationBalances` previously did not load or verify backing `InventoryTransactionRow`s, allowing Void/PackageSwap to over-refund stock.

## Changes

- `server/src/BrewBotApp.Infrastructure/Repositories/BrewSessionUsageWriteRepository.CorrectionImpact.cs`:
  - Extended `ValidateAndComputeAllocationBalances` to require non-empty `OperationId`, reject duplicate `StockEffect.TransactionId` within the usage, and collect `StockEffectAllocations` in `ValidatedAllocationBalances`.
  - Added `ValidateStockEffectTransactionsAsync` (chunked batch size `200`, owner-scoped `AsNoTracking`, cancellable, EF/Npgsql-translatable, no N+1): batch-loads backing `InventoryTransactionRow`s and verifies existence, owner, `InventoryItemId`, non-empty matching `OperationId`, nonzero opposite signed delta (`checked(-tx.AmountDelta) == alloc.ConsumedDelta`), valid writer `Kind` (`BrewUsage` strictly negative, or `Correction` signed), without comparing `LineNumber`; verifies no other `UsageLedgerAllocationRow` for `ownerId` references any `StockEffect` `TransactionId` (`AnyAsync` with `!batchAllocIds.Contains(a.Id)`). Zero extra queries when a usage has no `StockEffect` allocations; normal `Associate` sharing and `ReverseAssociation` unchanged.
- `server/src/BrewBotApp.Infrastructure/Repositories/BrewSessionUsageWriteRepository.Corrections.cs`:
  - Invoked `ValidateStockEffectTransactionsAsync` under existing transaction and advisory locks immediately after `ValidateAndComputeAllocationBalances` (after business preflight, before `ComputeCorrectionDeltaPlan`, projection, confirmation, and mutation) with `RollbackCleanAndFailAsync`.
- `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewSessionUsageCorrectionStockEffectValidationTests.cs`:
  - Added behavioral RED/GREEN tests for Void and PackageSwap on `+20` vs `-10` mismatch and duplicate `+10/+10` vs `-10` (verifying `InvalidData("UsageLedgerAllocation")`, zero flushes/commits, rollback, unchanged balances/versions/snapshot).
  - Added 16 negative scenarios (missing tx, same-sign pos/neg, zero delta, other owner, wrong item, wrong/empty operation, wrong kinds `ManualAdjustment`/`Receipt`/`Waste`/`Return`, positive `BrewUsage`, cross-usage duplicate `StockEffect`/`Associate`, same-usage duplicate `Associate`).
  - Added positive real `Record -> increase -> decrease -> PackageSwap -> Void -> replay` with non-equal `LineNumber`, partial shared standalone `Associate` + mixed correction + swap/void + replay, and offline Npgsql `ToQueryString()` translation check.
- `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewSessionUsage{AutoRecalculation,CorrectionEvent,CorrectionImpact,SaveConflict,WriteReplay}Tests.cs`:
  - Completed missing backing `InventoryTransactionRow` rows (and fixed `"SessionUsage"` -> `"BrewUsage"` in `SaveConflictTests`) in existing manual `StockEffect` test fixtures while preserving all existing tests and assertions.

## Verification

- **RED** (`.artifacts/stock56/red`):
  `./scripts/run-task-gates.ps1 -OutDir .artifacts/stock56/red -Phase red -SkipFull -FocusedProject infra -FocusedFilter 'FullyQualifiedName~BrewSessionUsageCorrection'`
  - Exit `1`, build 0W/0E (`40.41s`), focused `0/2` passed, `2` expected failures (`9.05s`).
- **Final retry 1** (`.artifacts/stock56/final`): build exit `1` (9 test-only compile errors in new test file: swapped `CreateCorrectCmd` args and `WasReplayed`).
- **Final retry 2** (`.artifacts/stock56/final2`): build 0W/0E (`20.08s`), focused `131/150` passed (all existing tests passed; 19 new-test harness issues: `AssertSnapshotsEqual` for array-backed snapshot records and offline `UseNpgsql` options for `ToQueryString()`).
- **Final (clean)** (`.artifacts/stock56/final3`):
  `./scripts/run-task-gates.ps1 -OutDir .artifacts/stock56/final3 -Phase final -FocusedProject infra -FocusedFilter 'FullyQualifiedName~BrewSessionUsage'`
  - Exit `0`, `ALL_PASSED=True`, `tests_final_candidate=True`, CPU `16`, `Release`, `MaxCpuCount=0`, `MaxParallelThreads=0`, `skip_style=true`.
  - `diff-check`: exit `0` (`0.11s`), `git-status`: exit `0` (`0.07s`), `build`: exit `0`, 0W/0E (`19.25s`).
  - `focused`: `150/150` passed (`21.46s`, `.artifacts/stock56/final3/trx-focused/focused.trx`).
  - `app`: `1307/1307` passed (`4.4s`, `.artifacts/stock56/final3/trx-app/app.trx`).
  - `infra`: `3416/3416` passed (`55.31s`, `.artifacts/stock56/final3/trx-infra/infra.trx`).
  - `CONCURRENT_WALL=57.36s`. Summary: `.artifacts/stock56/final3/summary.json`.

## Cleanup, Limits & Handoff

- **No stage/commit/push/schema/live DB** performed; only allowlisted files edited.
- **Pending/unselected checks:** style/formatting (deferred to Codex pre-commit per policy), live PostgreSQL execution (offline Npgsql SQL translation verified via `ToQueryString()`).
- **Handoff:** `tests_final=true`, `commands_stopped=true`. All task writes and commands stopped prior to `RESULT` publication.
