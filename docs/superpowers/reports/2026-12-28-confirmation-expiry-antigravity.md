# P2-CONFIRM-EXPIRY-35-56 — Antigravity Report

- **Task:** `P2-CONFIRM-EXPIRY-35-56` (`feat/application` @ `e3c4a45`; `#35.2` record, `#56.2` corrections, cancellation at `e3c4a45`; `#56.4` deferred)
- **Outcome:** `completed` | **`tests_final`:** `true` | **`commands_stopped`:** `true`

## Independent Verification & Findings

- Verified `#35.2` (`24c5858c6159`), `#56.2` (`dd01b5d503dc`), and `CancelSessionAsync` (`e3c4a45`) against `HEAD`: callers checked `commitNow >= expiresAt` before calling `transaction.CommitAsync`, but `EfUnitOfWork.CommitCoreAsync` performs an implicit final awaited `SaveCoreAsync` flush immediately before dispatching `this.session.CommitAsync`. Advancing the clock to `>= expiresAt` during that implicit final flush allowed provider commit to proceed despite confirmation expiry.
- **Fix:**
  - Added `Task<bool> TryCommitBeforeAsync(DateTimeOffset expiresAtUtc, TimeProvider timeProvider, CancellationToken cancellationToken = default)` to `IUnitOfWorkTransaction` (with a lightweight-double default that checks synchronously before `CommitAsync` and disposes on expiry).
  - Overrode `TryCommitBeforeAsync` on `EfUnitOfWork.TransactionHandle` and parameterized `CommitCoreAsync` to check truncated UTC microseconds `nowMicros >= deadline.ToUniversalTime()` immediately after the final awaited `SaveCoreAsync` and immediately before dispatching `this.session.CommitAsync` (no intervening async work). On expiry, rolls back once via `RollbackTransactionBestEffortAsync` (disposing transaction, marking handle completed, poisoning UoW, zero provider commits, no `CommitOutcomeUnknownException`) and returns `false`.
  - Wired `BrewSessionUsageWriteRepository.CommitWithConfirmationExpiryGuardAsync` (covering confirmed usage record and all correction/void/swap paths) and `BrewSessionPostBrewWriteRepository.CancelSessionAsync` to call `TryCommitBeforeAsync`, preserving existing prechecks, conflict mapping (`Conflict("ConfirmedPreviewHash")`), retries, and unconfirmed paths.

## Changed Files

- `server/src/BrewBotApp.Application/Persistence/IUnitOfWorkTransaction.cs`
- `server/src/BrewBotApp.Infrastructure/Persistence/EfUnitOfWork.cs`
- `server/src/BrewBotApp.Infrastructure/Repositories/BrewSessionUsageWriteRepository.CorrectionImpact.cs`
- `server/src/BrewBotApp.Infrastructure/Repositories/BrewSessionPostBrewWriteRepository.Terminal.cs`
- `server/tests/BrewBotApp.Infrastructure.Tests/Persistence/UnitOfWorkPhaseTests.cs`
- `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewSessionUsageAutoRecalculationTests.cs`
- `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewSessionUsageRecordImpactTests.cs`
- `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewSessionUsageCorrectionImpactTests.cs`
- `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewSessionPostBrewCancellationConfirmationTests.cs`

## Verification Evidence

Environment: `CPU_COUNT=16`, `CONFIG=Release`, `MaxCpuCount=0`, `MaxParallelThreads=0`, `CONCURRENT_WALL=61.94s`.

- **RED (initial, `.artifacts/expiry3556/red`):** test double `IUnitOfWorkSession` signature fix (`IReadOnlyCollection<T>`).
- **RED (clean behavioral, unchanged production):** `./scripts/run-task-gates.ps1 -OutDir .artifacts/expiry3556/red-2 -Phase red -SkipStyle -SkipFull -FocusedProject infra -FocusedFilter 'FullyQualifiedName~UnitOfWorkPhaseTests|FullyQualifiedName~BrewSessionUsage|FullyQualifiedName~BrewSessionPostBrew'` -> build exit 0 (22.2s, 0W/0E); focused exit 1 (20.05s, 216 passed / 1 failed / 0 skipped — real `EfUnitOfWork` implicit final flush expiry reached provider commit; TRX: `.artifacts/expiry3556/red-2/trx-focused/focused.trx`).
- **Final retry:** `.artifacts/expiry3556/final` (fixed `ControllableTimeProvider(startUtc)` constructor argument in `UnitOfWorkPhaseTests`).
- **Final (passing):** `./scripts/run-task-gates.ps1 -OutDir .artifacts/expiry3556/final-2 -Phase final -Format -FocusedProject infra -FocusedFilter 'FullyQualifiedName~UnitOfWorkPhaseTests|FullyQualifiedName~BrewSessionUsage|FullyQualifiedName~BrewSessionPostBrew'` -> exit 0, `ALL_PASSED=True`, `tests_final_candidate=True` (summary: `.artifacts/expiry3556/final-2/summary.json`, env: `.artifacts/expiry3556/final-2/env.txt`).
  - Style & build: `tool-restore` 0 (0.38s), `dotnet-format` 0 (35.5s), `csharpier` 0 (1.54s), `check-style` 0 (43.51s), `diff-check` 0 (0.19s), `build` 0 (21.36s, 0W/0E).
  - `focused`: Completed, 221/221 passed, 0 failed, 0 skipped, 20.34s, exit 0 (`.artifacts/expiry3556/final-2/trx-focused/focused.trx`).
  - `app` (`Application.Tests`): Completed, 1304/1304 passed, 0 failed, 0 skipped, 4.64s, exit 0 (`.artifacts/expiry3556/final-2/trx-app/app.trx`).
  - `infra` (`Infrastructure.Tests`): Completed, 3313/3313 passed, 0 failed, 0 skipped, 59.86s, exit 0 (`.artifacts/expiry3556/final-2/trx-infra/infra.trx`).

## Cleanup, Limitations & Stop Confirmation

- Retained `.artifacts/expiry3556/{red,red-2,final,final-2}` for Codex review. No staging, commit, push, schema, or live DB operations performed; unrelated files preserved.
- Offline verification only; `#56.4` deferred per plan; no GET endpoints changed.
- Confirmed: all task writes and commands have stopped prior to publishing `RESULT`.
