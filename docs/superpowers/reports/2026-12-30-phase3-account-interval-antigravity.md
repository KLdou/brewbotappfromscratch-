# ER-ACCOUNT-INTERVAL — Antigravity Report

- Task ID: `ER-ACCOUNT-INTERVAL` (sequence claimed: `1473`, branch: `feat/telegram-ai`)
- Plan: [2026-12-30-phase3-account-interval.md](../plans/2026-12-30-phase3-account-interval.md)
- `tests_final`: `true`
- Commands/writes stopped: `true`

## Changes

- [AccountWriteRepository.cs](../../../server/src/BrewBotApp.Infrastructure/Repositories/AccountWriteRepository.cs) (`UpdateSettingsAsync`, invalid effective `RepeatSeconds` exit only, `+1/-0`): calls `await transaction.RollbackCleanAsync(cancellationToken);` before returning `CommandResult<UpdateAccountSettingsResult>.Failure(new CommandError(CommandFailureKind.InvalidData, "RepeatSeconds"))`. Locked reads, error ordering, validation, query logic, other exits, and transaction contract are unchanged.
- [ReplayUnitOfWorkNonPoisoningTests.cs](../../../server/tests/BrewBotApp.Infrastructure.Tests/Repositories/ReplayUnitOfWorkNonPoisoningTests.cs) (`+224/-4`): reused real `EfUnitOfWork`, suppressed lock provider, and `InMemorySession` (small additions: `FaultOnSettingsRead`, `RollbackFailure`, `RegisterAccountSettingsIntervalFixture`, optional `repeatSeconds` parameter on `CreatePreparedAccountSettingsUpdate`). Added 5 test cases:
  - clean retained invalid `RepeatSeconds` (`0`, `86401`) refuses with unchanged settings/version, no flush/audit/commit, 1 rollback, and allows explicit valid repair (`300`) on the same repository/UoW committing once;
  - dirty scope rejects clean rollback, preserves unrelated tracker edit, no flush/audit/commit, poisons UoW;
  - faulted session (triggered on `UserSettingsRow` read inside the open transaction) rejects clean rollback with `"The Unit of Work has failed and cannot be reused."` via `EfUnitOfWork.CheckAccess`, rolls back once, no flush/audit/commit, poisons UoW;
  - rollback failure propagates unswallowed (`Assert.Same`), rolls back once, no flush/audit/commit, poisons UoW.

## Environment and Execution

- Runner: `scripts/run-task-gates.ps1`, `Config=Release`, `CPU_COUNT=16`, `MaxCpuCount=0`, `xUnit.MaxParallelThreads=0`, `CONCURRENT_WALL=65.95s` (final-2).
- `git diff --check` / `git diff --cached --check`: exit `0` (`0.25s` / `0.21s`).
- Build (final-2): exit `0`, `25.08s`, `warnings=0`, `errors=0`.

## Test Results

- RED baseline (`.artifacts/erinterval/red`): `ReplayUnitOfWorkNonPoisoningTests`, `Failed`, `17/5/0` (total `22`), `10.19s`, exit `1` — initial `faulted_session` set `HasQueryFault` before `BeginTransactionAsync`; replaced with `FaultOnSettingsRead` in `red-2`.
- RED baseline (`.artifacts/erinterval/red-2`): `ReplayUnitOfWorkNonPoisoningTests`, `Failed`, `17/5/0` (total `22`), `10.64s`, exit `1` — all 5 new tests failed behaviorally (repair hit poisoned UoW; dirty/fault/rollback-failure threw no exception). Summary: [red-2/summary.json](../../../.artifacts/erinterval/red-2/summary.json), TRX: `.artifacts/erinterval/red-2/trx-focused/focused.trx`.
- Final attempt 1 (`.artifacts/erinterval/final`): `focused`, `Failed`, `78/1/0` (total `79`), `10.25s`, exit `1` — `faulted_session` asserted `RollbackCleanCoreAsync`'s dirty message instead of `CheckAccess`'s `"The Unit of Work has failed and cannot be reused."`. Updated only that assertion; production code unchanged.
- Final (`.artifacts/erinterval/final-2`, `ALL_PASSED=True`, `tests_final_candidate=true`):
  - `focused` (`ReplayUnitOfWorkNonPoisoningTests|AccountWrite|UnitOfWorkPhaseTests`): `Completed`, `79/0/0`, `10.07s`, exit `0`, TRX: `.artifacts/erinterval/final-2/trx-focused/focused.trx`.
  - `app` (`BrewBotApp.Application.Tests`): `Completed`, `1961/0/0`, `6.15s`, exit `0`, TRX: `.artifacts/erinterval/final-2/trx-app/app.trx`.
  - `infra` (`BrewBotApp.Infrastructure.Tests`): `Completed`, `4374/0/0`, `65.95s`, exit `0`, TRX: `.artifacts/erinterval/final-2/trx-infra/infra.trx`.
  - Summary: [final-2/summary.json](../../../.artifacts/erinterval/final-2/summary.json), env: `.artifacts/erinterval/final-2/env.txt`.

## Cleanup, Limitations, and Unselected Checks

- Only the two assigned source/test files and this report were modified/created. Pre-existing untracked files in `git status` were untouched. No commits, pushes, or staging performed.
- Ignored evidence directories retained under `.artifacts/erinterval/` (`red`, `red-2`, `final`, `final-2`).
- Unselected / deferred: style formatting runs in pre-commit (`skip_style=true` in runner); no DB, network, or GET integration checks (no DB read/query/schema change).
- All task commands and writes have stopped before publishing `RESULT`.
