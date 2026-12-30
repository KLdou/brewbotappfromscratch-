# P3-INVENTORY-PORT-C1 Report (Antigravity)

- **Task**: `P3-INVENTORY-PORT-C1` (correction round 1 on `feat/telegram-ai`)
- **Outcome**: `completed`
- **tests_final**: `true`
- **commands_stopped**: `true`

## Changes

1. **Scoped `.gitattributes` & migration EOL normalization**:
   - Added 3 exact repo-relative `text eol=crlf` entries in `.gitattributes` for `20261229113734_SessionReminderSteps.cs`, `20261229113734_SessionReminderSteps.Designer.cs`, and `BrewBotDbContextModelSnapshot.cs` with rationale.
   - Verified all 3 paths clean vs `HEAD`, converted only their local worktree bytes to CRLF via byte-preserving LF→CRLF conversion, and verified `git ls-files --eol` (`w/crlf`, `attr/text eol=crlf`) and `git diff -- server/src/BrewBotApp.Infrastructure/Persistence/Migrations/` (0 lines).
2. **Invalid idempotency key validation (TDD RED → GREEN)**:
   - Added tests in `InventoryToolAdapterTests.cs` for embedded NUL and `>256` UTF-8 bytes after trim (ASCII + multibyte + padded multibyte) asserting `CommandFailureKind.InvalidRequest`, field `IdempotencyKey`, and zero command calls, plus boundary `256` UTF-8 bytes after trim (ASCII, multibyte, padded multibyte) forwarded unchanged.
   - Updated `InventoryToolAdapter.RecordReceiptAsync` to reject whitespace-only, embedded NUL, and `>256` UTF-8 bytes after trim with field `nameof(RecordInventoryReceiptCommand.IdempotencyKey)`, while forwarding valid keys unchanged.
3. **Negative control**:
   - Temporarily omitted the receipt `CanMutateDomain` permission guard and substituted `Guid.Empty` for `PackageId` in `ListPackageHistoryAsync`, confirmed 3 real assertion failures in `InventoryToolAdapterTests`, then restored both guards before the final gate.

## Verification Evidence

Environment: `CPU_COUNT=16`, `CONFIG=Release`, `RunConfiguration.MaxCpuCount=0`, `xUnit.MaxParallelThreads=0`.

- **Genuine RED (key validation)**: `./scripts/run-task-gates.ps1 -OutDir .artifacts/p3inventoryportc1/red-key -Phase baseline -SkipFull -FocusedProject app -FocusedFilter 'FullyQualifiedName~InventoryToolAdapterTests'`
  - `focused`: Failed, 11/15 passed, 4 failed, 0 skipped, 3.46s, exit 1 (log: `.artifacts/p3inventoryportc1/red-key/focused.log`, TRX: `.artifacts/p3inventoryportc1/red-key/trx-focused/focused.trx`).
- **Negative control (omitted permission guard + wrong package ID)**: `./scripts/run-task-gates.ps1 -OutDir .artifacts/p3inventoryportc1/neg-control -Phase baseline -SkipFull -FocusedProject app -FocusedFilter 'FullyQualifiedName~InventoryToolAdapterTests'`
  - `focused`: Failed, 12/15 passed, 3 failed, 0 skipped, 2.87s, exit 1 (log: `.artifacts/p3inventoryportc1/neg-control/focused.log`, TRX: `.artifacts/p3inventoryportc1/neg-control/trx-focused/focused.trx`).
- **Final full Release gate**: `./scripts/run-task-gates.ps1 -OutDir .artifacts/p3inventoryportc1/final -Phase final -FocusedProject app -FocusedFilter 'FullyQualifiedName~InventoryToolAdapterTests'` (`summary.json`: `ALL_PASSED=True`, concurrent wall `68.65s`):
  - `build`: Passed, 0 warnings, 0 errors, 10.89s, exit 0.
  - `focused` (`InventoryToolAdapterTests`): Passed, 15/15 passed, 0 failed, 0 skipped, 2.88s, exit 0 (TRX: `.artifacts/p3inventoryportc1/final/trx-focused/focused.trx`).
  - `app` (`BrewBotApp.Application.Tests`): Passed, 1433/1433 passed, 0 failed, 0 skipped, 3.92s, exit 0 (TRX: `.artifacts/p3inventoryportc1/final/trx-app/app.trx`).
  - `infra` (`BrewBotApp.Infrastructure.Tests`): Passed, 3753/3753 passed, 0 failed, 0 skipped, 68.66s, exit 0 (TRX: `.artifacts/p3inventoryportc1/final/trx-infra/infra.trx`).

## Cleanup, Limitations & Stop Confirmation

- No temporary files left outside `.artifacts/p3inventoryportc1/`. No commits, no live PG/DB operations, no external calls.
- Offline verification only; live PostgreSQL integration tests not selected/authorized for this slice.
- All task file writes and commands have stopped prior to publishing `RESULT`.
