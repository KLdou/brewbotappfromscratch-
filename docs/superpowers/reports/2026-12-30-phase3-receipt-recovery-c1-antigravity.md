# P3-RECEIPT-RECOVERY-C1 — Correction 1 Report (Antigravity)

- **Task ID:** `P3-RECEIPT-RECOVERY-C1` (correction round 1)
- **Branch:** `feat/telegram-ai`
- **Plan:** `docs/superpowers/plans/2026-12-30-phase3-receipt-recovery.md` (Correction 1)
- **tests_final:** `true` (all final Release gates ran on unchanged final code/tests/inputs after last edit)

## Changed Files

- `server/src/BrewBotApp.Application/Communication/Recovery/IInventoryReceiptRecoveryStore.cs`
- `server/src/BrewBotApp.Application/Communication/Recovery/InventoryReceiptRecoveryCoordinator.cs`
- `server/tests/BrewBotApp.Application.Tests/Communication/Recovery/InMemoryInventoryReceiptRecoveryStore.cs`
- `server/tests/BrewBotApp.Application.Tests/Communication/Recovery/InventoryReceiptRecoveryTests.cs`

## Implemented Corrections

- **Fail-closed journal saves:** Required `ReceiptMutationStatus.Updated` on all journal saves while keeping `StaleFencingToken` mapped to `StaleClaim`. Rejected (`NotFound`/`InvalidState`) or throwing `SaveExecutionSuccessAsync`, `SaveExecutionFailureAsync`, `SaveDeliverySucceededAsync`, and `SaveDeliveryFailedAsync` now fail closed with `ResultPersistenceFailed` and no `Receipt`/`CommandError`/success flags. `SaveCommitOutcomeUnknownAsync` preserves `CommitOutcomeUnknown` (no receipt/delivery) on non-`StaleFencingToken` rejection or store exception.
- **Claim validation before side effects:** Execution and delivery claims now require positive `FencingToken > 0`, non-null `Claimed` `Entry` matching `EntryId` (no fallback to unclaimed entry), non-null `ReceiptResult` on delivery claims, and current owner/route authorization before invoking `IInventoryToolAdapter` or `IInventoryReceiptDeliveryPort`.
- **Safe delivery failure code & canonical routes:** Replaced verbatim persistence of arbitrary `DeliveryAttempt.FailureCode` with fixed safe codes (`delivery_failed`, `delivery_exception`). Replaced route `.Trim()` normalization with strict canonical validation rejecting leading/trailing whitespace in `BotKey`, `ChatKey`, or `ThreadKey` as `InvalidRequest` on both `ExecutePreparedAsync` and `RecoverAsync`.
- **Atomic unknown-retry boundary:** Added `ReceiptExecutionClaimMode` (`InitialOnly` vs `AllowRecovery`) and `ReceiptClaimStatus.RecoveryRequired` to `IInventoryReceiptRecoveryStore.TryClaimExecutionAsync`. Duplicate `ExecutePreparedAsync` is atomically prevented from retrying `CommitOutcomeUnknown` or expired `Executing` leases (including under concurrency races); only explicit `RecoverAsync` in a fresh scope may retry with the original winning key/arguments, while successful duplicates and safe delivery retries are preserved.

## Verification

- **Environment:** 16 logical CPUs, `Configuration=Release`, `RunConfiguration.MaxCpuCount=0`, `xUnit.MaxParallelThreads=0`, `StepTimeoutSeconds=900`.
- **Behavioral RED (`scripts/run-task-gates.ps1 -OutDir .artifacts/p3recoveryc1/red -Phase baseline -SkipFull -FocusedProject app -FocusedFilter 'FullyQualifiedName~InventoryReceiptRecoveryTests'`):**
  - `build`: PASS (0 warnings, 0 errors), elapsed 3.92s, exit 0
  - `focused` (`InventoryReceiptRecoveryTests`): FAIL (18 passed / 18 failed / 0 skipped, executed 36), elapsed 2.88s, exit 1 — expected behavioral RED on non-`Updated` saves, arbitrary failure code persistence, noncanonical padded routes, malformed claims, and duplicate unknown/lost-lease retries (`TRX`: `.artifacts/p3recoveryc1/red/trx-focused/focused.trx`, `log`: `.artifacts/p3recoveryc1/red/focused.log`).
- **Final Release (`scripts/run-task-gates.ps1 -OutDir .artifacts/p3recoveryc1/final-r2 -Phase final -FocusedProject app -FocusedFilter 'FullyQualifiedName~InventoryReceiptRecoveryTests'`):**
  - `diff-check` / `diff-check-staged` / `git-status`: PASS, elapsed 0.25s / 0.22s / 0.21s, exit 0
  - `build`: PASS (0 warnings, 0 errors), elapsed 3.71s, exit 0
  - `focused` (`InventoryReceiptRecoveryTests`): PASS (40 passed / 0 failed / 0 skipped, executed 40), elapsed 3.10s, exit 0 (`TRX`: `.artifacts/p3recoveryc1/final-r2/trx-focused/focused.trx`)
  - `app` (`BrewBotApp.Application.Tests`): PASS (1632 passed / 0 failed / 0 skipped, executed 1632), elapsed 4.32s, exit 0 (`TRX`: `.artifacts/p3recoveryc1/final-r2/trx-app/app.trx`)
  - `infra` (`BrewBotApp.Infrastructure.Tests`): PASS (3753 passed / 0 failed / 0 skipped, executed 3753), elapsed 66.19s, exit 0 (`TRX`: `.artifacts/p3recoveryc1/final-r2/trx-infra/infra.trx`)
  - Concurrent wall time: 66.18s; summary: `.artifacts/p3recoveryc1/final-r2/summary.json` (`all_passed=true`, `tests_final_candidate=true`).

## Cleanup, Limitations & Stop Confirmation

- **Retained evidence:** `.artifacts/p3recoveryc1/red/` and `.artifacts/p3recoveryc1/final-r2/` (logs, `.exit`, `.elapsed`, TRX, `summary.json`).
- **Cleanup:** Removed aborted first-attempt build-error folder `.artifacts/p3recoveryc1/final/`; no DB or external resources created.
- **Limitations / unselected checks:** Offline in-memory contract/coordinator proof only; no PostgreSQL/integration tests, DI registration, or CSharpier pre-commit run in scope.
- **Commands/writes stopped:** Confirmed all task writes and build/test commands have stopped prior to publishing `RESULT`.
