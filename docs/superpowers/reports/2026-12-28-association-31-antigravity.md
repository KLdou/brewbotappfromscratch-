# P2-ASSOCIATION-31 — Antigravity Report

- **Task:** `P2-ASSOCIATION-31` (`feat/application` @ `b6a9dc0`, reviewed SHA `01b8c0bf807d`)
- **Outcome:** `completed` | **`tests_final`:** `true` | **`commands_stopped`:** `true`

## Independent Verification & Findings (`31.2` P2)

- Compared `01b8c0bf807d` with `HEAD` (`b6a9dc0`) across `BrewSessionUsageWriteRepository.Corrections.cs`, `BrewSessionUsageWriteRepository.Helpers.cs`, `BrewSessionUsageAuditSnapshots.cs`, and `docs/agent-tools/sessions/usage-and-analysis.md`.
- Confirmed `31.2`: `TryBeginIdempotentOperationAsync` parses v2 `associationPreview` via `BrewSessionUsageAuditSnapshots.TryParse` (which validates internal consistency and package/unit/bounds, but receives neither `command.InventoryTransactionId` nor `command.Amount`) and returns the parsed result after clean rollback. `AssociateStandaloneTransactionAsync` returned `replayResult` directly, allowing a mutated v2 audit with a different non-empty `inventoryTransactionId` or a different `usage.amount` (within `remainingAllocatableAmount`) to replay under the original key/hash.
- **Fix:** In `AssociateStandaloneTransactionAsync` only, when `replayResult.IsSuccess` and `replayResult.Value?.AssociationPreview is { } replayPreview`, verify `replayPreview.InventoryTransactionId == command.InventoryTransactionId` and `replayResult.Value.Usage is not null && replayResult.Value.Usage.Amount == command.Amount`; otherwise return `InvalidData` / `"IdempotencyKey"` without duplicate rollback (already rolled back cleanly by `TryBeginIdempotentOperationAsync`), current-state reads, or writes. Legacy v1 audits (`AssociationPreview == null`), hash conflicts (`Conflict` / `"IdempotencyKey"`), and other commands remain unchanged.
- Synced `docs/agent-tools/sessions/usage-and-analysis.md` under `brew_session_associate_transaction` for v2 replay checks (`inventoryTransactionId` and `usage.amount`).

## Changed Files

- `server/src/BrewBotApp.Infrastructure/Repositories/BrewSessionUsageWriteRepository.Corrections.cs`
- `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewSessionUsageWriteReplayTests.cs`
- `docs/agent-tools/sessions/usage-and-analysis.md`

## Verification Evidence

Environment: `CPU_COUNT=16`, `CONFIG=Release`, `MaxCpuCount=0`, `MaxParallelThreads=0`, `CONCURRENT_WALL=70.52s`.

- **RED (unchanged production):** `./scripts/run-task-gates.ps1 -OutDir .artifacts/association31/red -Phase red -SkipStyle -SkipFull -FocusedProject infra -FocusedFilter 'FullyQualifiedName~BrewSessionUsageWriteReplayTests'` -> build exit 0 (41.38s, 0W/0E); focused exit 1 (10.37s, 8 passed / 2 failed / 0 skipped — both `transactionId` and `amount` mutations failed as expected; TRX: `.artifacts/association31/red/trx-focused/focused.trx`).
- **Final gates:** `./scripts/run-task-gates.ps1 -OutDir .artifacts/association31/final -Phase final -Format -FocusedProject infra -FocusedFilter 'FullyQualifiedName~BrewSessionUsageWriteReplayTests'` -> exit 0, `ALL_PASSED=True`, `tests_final_candidate=True` (summary: `.artifacts/association31/final/summary.json`, env: `.artifacts/association31/final/env.txt`).
  - Style & build: `tool-restore` 0 (0.37s), `dotnet-format` 0 (34.95s), `csharpier` 0 (1.44s), `check-style` 0 (43.06s), `diff-check` 0 (0.06s), `build` 0 (16.88s, 0W/0E).
  - `focused` (`BrewSessionUsageWriteReplayTests`): Completed, 10/10 passed, 0 failed, 0 skipped, 9.6s, exit 0 (`.artifacts/association31/final/trx-focused/focused.trx`).
  - `app` (`Application.Tests`): Completed, 1304/1304 passed, 0 failed, 0 skipped, 5.1s, exit 0 (`.artifacts/association31/final/trx-app/app.trx`).
  - `infra` (`Infrastructure.Tests`): Completed, 3285/3285 passed, 0 failed, 0 skipped, 68.49s, exit 0 (`.artifacts/association31/final/trx-infra/infra.trx`).

## Cleanup, Limitations & Stop Confirmation

- Retained `.artifacts/association31/{red,final}` (logs, exit codes, TRX, `summary.json`, `env.txt`) for Codex review. No staging, commit, push, schema, or DB operations performed; unrelated files preserved.
- Offline verification only; no live PostgreSQL / GET integration checks run per plan and targeted integration policy (no GET endpoint changed).
- Confirmed: all task writes and commands have stopped prior to publishing `RESULT`.

## Codex acceptance
Confirmed isolated transaction ID and amount RED failures, v1 null-preview compatibility,
shared clean rollback before comparison, final build, individual exits and TRX. No duplicate runs.
