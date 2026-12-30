# P3-STAGING-STORE-C1 — Antigravity Report

- Task: `P3-STAGING-STORE-C1` (correction round `1`, `feat/telegram-ai`)
- Session: `29b5821d-9313-4875-adf2-2350d67b964f` (claimed seq `1515` -> `RUNNING` seq `1516`)
- `tests_final`: `true` (assigned C1 offline gate passed on unchanged final inputs; live PostgreSQL tests compiled only and deferred pending authorization)
- `commands_stopped`: `true` (no running tasks, writes, or background processes)

## Summary of Changes

Test-only correction. No production files or `Infrastructure.Tests` files were modified; original `P3-STAGING-STORE` offline evidence stands untouched.

- `server/tests/BrewBotApp.Postgres.IntegrationTests/Commands/TelegramSlashReplyStagingDatabaseTests.cs`:
  - Replaced `Task.Delay(150)` in `Revocation_while_waiting_on_access_lock_and_forged_swapped_duplicate_receipts_are_denied_without_deadlock` with deterministic contention helper `ExecuteWhileBlockedOnAccessLockAsync`.
  - Helper captures backend PIDs from both held connections via `SELECT pg_backend_pid()` (`ReadBackendPidAsync`), intercepts the exact `FROM brew.telegram_access ... FOR SHARE` command (`SignalOnAccessLockQueryInterceptor`) and checks `NpgsqlConnection.ProcessID` matches the worker PID, then polls `SELECT @blocker_pid = ANY(pg_blocking_pids(@blocked_pid))` on a fresh connection from `fixture.Lease.RuntimeDataSource` (`WaitUntilBlockedByAsync`) with bounded timeout (`TelegramConversationPrivateTestSupport.SyncTimeout`), failing fast if the worker completes early.
  - All waits are bounded (per-operation `CancellationTokenSource` = `SyncTimeout * 3`, per-wait `SyncTimeout`). On failure, `finally` clears the interceptor, rolls back any unreleased blocker transaction with `CancellationToken.None`, cancels the worker CTS, and drains the worker task with bounded wait while preserving the primary failure.
  - Added `TryStageAsync_waiting_on_access_lock_across_expiry_rolls_back_without_mutations`: holds `SELECT id AS "Value" FROM brew.telegram_access WHERE id = ... FOR UPDATE` (leaving `allowed` unchanged), observes staging blocked via `pg_blocking_pids`, advances synchronized clock to exact `bindReceipt.Fence.LeaseUntil`, rolls back lock, asserts `false`, empty tracker, empty outbox, unchanged inbox fields from a fresh scope (`AssertInboxUnchanged`), and `allowed == true`.
  - Made `AdjustableTimeProvider` thread-safe across tasks using `Interlocked.Read` / `Interlocked.Exchange` on `utcTicks`.
  - Preserved exact-before-save cutoff test (`TryStageAsync_rolls_back_on_exact_expiry_cutoff_and_on_cancellation_and_preserves_headroom_once`) and expanded revocation assertions to check all tracked lease/binding/version/timestamp fields remain unchanged for both `inboxA` and `inboxB`.

## Verification & Evidence

### Original P3-STAGING-STORE Offline Evidence (preserved, not rerun)

- Behavioral RED: `.artifacts/p3staging/red2` — `build` pass (warnings=0, errors=0, 24.76s, exit 0); `focused` (`infra`, `FullyQualifiedName~TelegramInboxLeaseTransitions|FullyQualifiedName~TelegramSlashReplyStaging`) fail as expected (93 passed / 14 failed / 0 skipped, 4.5s, exit 1; `.artifacts/p3staging/red2/trx-focused/focused.trx`).
- Prior final: `.artifacts/p3staging/final2` — `build` pass (warnings=0, errors=0, 24.11s, exit 0); `focused` (`infra`, `FullyQualifiedName~Telegram`) 786/786 passed (10.82s); `app` 1965/1965 passed (5.73s); `infra` 4595/4595 passed (69.85s); `.artifacts/p3staging/final2/summary.json`.

### Fresh C1 Focused Gate

Environment: `CPU_COUNT=16`, `CONFIG=Release`, `MAX_CPU_COUNT=0`, `MAX_PARALLEL_THREADS=0`, `PS_VERSION=5.1.26100.9168`.

- Command: `./scripts/run-task-gates.ps1 -Phase final -OutDir .artifacts/p3stagingc1/final -FocusedProject infra -FocusedFilter 'FullyQualifiedName~TelegramSlashReplyStagingStore' -SkipFull`
- `diff-check`: pass, 0.25s, exit 0 (`.artifacts/p3stagingc1/final/diff-check.log`)
- `diff-check-staged`: pass, 0.21s, exit 0 (`.artifacts/p3stagingc1/final/diff-check-staged.log`)
- `git-status`: pass, 0.22s, exit 0 (`.artifacts/p3stagingc1/final/git-status.log`)
- `build`: pass, warnings=0, errors=0, 11.28s, exit 0 (compiles `BrewBotApp.Postgres.IntegrationTests`; `.artifacts/p3stagingc1/final/build.log`)
- `focused` (`infra`, `FullyQualifiedName~TelegramSlashReplyStagingStore`): pass, 20/20 passed, 0 failed, 0 skipped, 8.77s, exit 0 (`.artifacts/p3stagingc1/final/trx-focused/focused.trx`, `.artifacts/p3stagingc1/final/focused.log`)
- Summary: `.artifacts/p3stagingc1/final/summary.json` (`all_passed: true`, `tests_final_candidate: false` due to `-SkipFull` per C1 instruction).

## Deferred Checks, Limitations & Cleanup

- Live PostgreSQL execution of `TelegramSlashReplyStagingDatabaseTests` (including the updated revocation contention test and new waiting-across-expiry test) is **compiled only and deferred** — no live PG authorization yet.
- No new RED run was invented because C1 is test-only; prior offline full batches were not rerun.
- No production code, migrations, external calls, host activation, or Git commits performed.
- CSharpier formatting not run in task gates (runs at pre-commit).
- `.artifacts/p3staging/` and `.artifacts/p3stagingc1/` retained. All commands and task-file writes are stopped.
