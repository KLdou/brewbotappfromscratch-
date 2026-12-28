# P2-COMMIT-CLEANUP-47 — Implementer Report (Antigravity)

- **Task / Branch / Base:** `P2-COMMIT-CLEANUP-47` on `feat/application` (`088c35e`), plan `docs/superpowers/plans/2026-12-28-commit-cleanup-order.md`.
- **Scope validated:** `ExternalReview/brewbot-review-7cb835dc141e.md:15,25,33` (`#47.1`, `#47.2`, `#47.3` only; no P3 work) against `7cb835dc141e`, `HEAD` (`088c35e`), and `docs/superpowers/plans/2026-12-23-commit-timeout.md` (including C1). `CommitCleanup.cs`, `BrewBotDbContext.cs`, `EfUnitOfWorkSession.cs`, and `CommitCleanupTests.cs` were unchanged since `7cb835dc141e`; `EfUnitOfWork.cs` had only `fb32895` and `088c35e`.

## Per-ID Validation & Changes

- **#47.1 (Confirmed production defect):** In `EfUnitOfWork.CommitCoreAsync`, selecting deferred cleanup solely via `!commitTask.IsCompleted` bypassed `CommitCleanup` when the 20 s `WaitAsync` deadline won but `commitTask` completed (success or fault) before `catch` resumed, causing synchronous 5 s-bounded `RunCleanupPreservingAsync` and premature `BrewBotDbContext` disposal.
  - **Fix:** Retained `commitWaitTask = commitTask.WaitAsync(commitTimeout.Token)` in `server/src/BrewBotApp.Infrastructure/Persistence/EfUnitOfWork.cs` and entered `CommitCleanup.Start` whenever `!commitTask.IsCompleted` OR `(commitWaitTask is { IsCanceled: true } && commitTimeout.IsCancellationRequested && failure is OperationCanceledException canceled && canceled.CancellationToken == commitTimeout.Token)`. Preserved ordinary pre-deadline faults, provider own-token cancellation, synchronous throws, expiry guard, and redacted diagnostics. Added `.ConfigureAwait(false)` in `server/src/BrewBotApp.Infrastructure/Persistence/EfUnitOfWorkSession.cs` (`DisposeTransactionAsync` / `DisposeAsync`) so deferred cleanup never captures a caller's `SynchronizationContext`.
- **#47.2 (Confirmed production defect):** When `BrewBotDbContext.Dispose()` / `DisposeAsync()` ran after `CommitCleanup` had already drained (`isReleased && !drainLoopRunning`), `TryDeferContextDisposal` returned `false` and invoked `base.Dispose()` / `base.DisposeAsync()` unguarded, allowing a base disposal exception to replace the escaping `CommitOutcomeUnknownException`.
  - **Fix:** Replaced `TryDeferContextDisposal` in `server/src/BrewBotApp.Infrastructure/Persistence/CommitCleanup.cs` with `DisposeContextOrDeferAsync` (async drain through `RunBoundedStepAsync`) and `DisposeContextOrDefer` (sync `disposeBase()` outside lock under safe `PersistenceDiagnostics.ReportCleanupFailure` with no sync-over-async deadlock, draining any concurrent session request in `finally`), and wired `server/src/BrewBotApp.Infrastructure/Persistence/BrewBotDbContext.cs` to call them whenever a coordinator is attached. Non-coordinated `BrewBotDbContext` disposal remains unchanged.
- **#47.3 (Confirmed test-coverage gap, no production defect):** C1 previously signaled inside `ReportCleanupFailure` before the post-diagnostic branch decision and relied on 16x `Task.Yield()`.
  - **Fix:** Added internal-only observability tasks on `CommitCleanup` (`StepWaitingAfterTimeoutTask`, `DrainIdleTask`) and internal `BrewBotDbContext.DeferredCommitCleanup` (no public API changes). Replaced yield loops in `CommitCleanupTests.cs` with deterministic `Task.WhenAny(cleanup.StepWaitingAfterTimeoutTask, drainIdleBeforeRelease)` and verified real connection close/dispose events strictly after `dbtx:dispose-end`. Verified deterministic RED against the old cancellable inner wait via a temporary local mutation in `CommitCleanup.cs` (restored before final).

## Modified Files

- `server/src/BrewBotApp.Infrastructure/Persistence/EfUnitOfWork.cs`
- `server/src/BrewBotApp.Infrastructure/Persistence/CommitCleanup.cs`
- `server/src/BrewBotApp.Infrastructure/Persistence/BrewBotDbContext.cs`
- `server/src/BrewBotApp.Infrastructure/Persistence/EfUnitOfWorkSession.cs`
- `server/tests/BrewBotApp.Infrastructure.Tests/Persistence/CommitCleanupTests.cs`

## Verification Evidence

- **Behavioral RED (`red-2`, unfixed production code):** `./scripts/run-task-gates.ps1 -OutDir .artifacts/cleanup47/red-2 -Phase red -SkipFull -FocusedProject infra -FocusedFilter 'FullyQualifiedName~CommitCleanupTests|FullyQualifiedName~UnitOfWorkPhaseTests'` -> exit 1 (`build` 0W/0E 19.67s; `focused` 52/56 passed, 4 expected RED failures: `#47.1` late success & fault blocked before returning `CommitOutcomeUnknownException`, `#47.2` post-drain async & sync `IOException` replaced `CommitOutcomeUnknownException`; `.artifacts/cleanup47/red-2/trx-focused/focused.trx`).
- **C1 regression sensitivity (`c1-regression`, temporary local mutation passing `timeout.Token` to `DisposeTransactionAsync`, restored before final):** `./scripts/run-task-gates.ps1 -OutDir .artifacts/cleanup47/c1-regression -Phase red -SkipFull -FocusedProject infra -FocusedFilter 'FullyQualifiedName~Real_di_session_delayed_tx_dispose_past_5s_timeout_does_not_dispose_dbcontext_early'` -> exit 1 (`0/1`, `Assert.Same` failed deterministically: `drainIdleBeforeRelease` ran to completion while `StepWaitingAfterTimeoutTask` stayed `WaitingForActivation`; `.artifacts/cleanup47/c1-regression/trx-focused/focused.trx`).
- **Final offline gates (`final`, unchanged inputs, `tests_final=true`):** `./scripts/run-task-gates.ps1 -OutDir .artifacts/cleanup47/final -Phase final -FocusedProject infra -FocusedFilter 'FullyQualifiedName~CommitCleanupTests|FullyQualifiedName~UnitOfWorkPhaseTests|FullyQualifiedName~UnitOfWorkDependencyInjectionTests'` -> exit 0 (`ALL_PASSED=True`, `tests_final_candidate=True`, CPU=16, `MaxCpuCount=0`, `MaxParallelThreads=0`, `Release`, `CONCURRENT_WALL=61.27s`):
  - `diff-check`: exit 0 (`0.09s`), `git-status`: exit 0 (`0.09s`), `build`: exit 0 (`30.42s`, 0W/0E)
  - `focused`: exit 0 (`8.79s`, `64/64`, `.artifacts/cleanup47/final/trx-focused/focused.trx`)
  - `app`: exit 0 (`5.2s`, `1304/1304`, `.artifacts/cleanup47/final/trx-app/app.trx`)
  - `infra`: exit 0 (`59.23s`, `3343/3343`, `.artifacts/cleanup47/final/trx-infra/infra.trx`)
  - Summary: `.artifacts/cleanup47/final/summary.json`.

## Limits, Cleanup & Stop Confirmation

- Style/formatting (`dotnet format style`, `csharpier`, `check-code-style.ps1`) skipped per plan (`skip_style=true`; Codex pre-commit only). No live PostgreSQL/integration tests, no schema changes, no staging/commits, no Context7 lookup needed (standard .NET/EF Core primitives only).
- Temporary C1 mutation restored cleanly; all evidence retained under `.artifacts/cleanup47/` (`red`, `red-2`, `green-focused`, `green-focused-2`, `c1-regression`, `final`).
- All task writes and commands have stopped prior to publishing `RESULT`.
