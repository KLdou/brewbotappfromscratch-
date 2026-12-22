# Report: ER-R1-COMMIT — владение незавершённым COMMIT после таймаута

- **Task ID**: `ER-R1-COMMIT` (claimed READY `#409` → RUNNING `#410`)
- **Executor**: Antigravity/Gemini
- **Session ID**: `dc5e0e3a-e749-439e-b5f1-af69f6d96139`
- **Branch / Base**: `feat/application` @ `375fbcfa829dfff6eefae17df90f087a7d561991`
- **Plan**: `D:\Projects\brewbotappfromscratch\docs\superpowers\plans\2026-12-23-commit-timeout.md`
- **Date**: 2026-12-23

---

## 1. Resource Ownership & Concurrency Design

When `EfUnitOfWork.CommitCoreAsync` enforces the 20s commit deadline via `commitTask.WaitAsync(commitTimeout.Token)` and the provider's `COMMIT` task is still in flight (`commitTask is not null && !commitTask.IsCompleted`):

1. **Immediate error & poisoning**: `EfUnitOfWork` marks `poisoned = true`, clears `activeTransaction`, marks `transaction.MarkCompleted()`, transfers ownership to a single `CommitCleanup` instance, and throws `CommitOutcomeUnknownException(failure)` immediately without waiting for the slow provider, without retrying `COMMIT`, and without issuing a compensating `RollbackAsync`.
2. **Boundary race safety**: If `commitTask` completed right as `WaitAsync` timed out and `commitTask.IsFaulted` with an exception distinct from `failure`, `commitTask.Exception` is observed and reported via `PersistenceDiagnostics.ReportCleanupFailure("deferred commit completion", ...)` before synchronous transaction disposal — preventing lost late failures or `UnobservedTaskException`.
3. **Single-owner continuation (`CommitCleanup`)**:
   - Started immediately by `CommitCoreAsync` (does not depend on `EfUnitOfWork.DisposeAsync()` being called).
   - Attaches itself to the session via `IUnitOfWorkSession.AttachDeferredCommitCleanup(cleanup)` → `EfUnitOfWorkSession` → `BrewBotDbContext.AttachDeferredCommitCleanup(cleanup)` before returning to the caller.
   - Awaits `providerCommitTask` to real completion (observing any late fault or cancellation through `PersistenceDiagnostics`, which logs only static operation names and exception type names — never provider messages or secrets).
   - After `providerCommitTask` actually finishes, runs cleanup strictly serialized in order under a single drain state machine (never holding `gate` across `await`, never blocking threads):
     1. `session.DisposeTransactionAsync(token)` (5s diagnostic timeout; if still running past 5s, reports timeout via `PersistenceDiagnostics` and **continues awaiting actual completion** before releasing subsequent resources so the 5s boundary never permits concurrent disposal of an in-use resource).
     2. `session.DisposeAsync()` if requested by `EfUnitOfWork.DisposeAsync()` or `ExecuteAsync` failure cleanup (idempotent; deferred if requested before release, executed immediately if requested after release).
     3. `BrewBotDbContext` base `DisposeAsync()` if `Dispose()` or `DisposeAsync()` was called (including DI `AsyncServiceScope` exit). Normal `BrewBotDbContext` disposal without a deferred commit has zero lock/allocation overhead (`Volatile.Read` fast path). Repeated `Dispose`/`DisposeAsync` calls are idempotent.
4. **Forever-hung provider limitation**: Documented in `CommitCleanup.cs` — if a provider `COMMIT` or cleanup operation hangs forever and never completes, the associated transaction, session, and `DbContext` cannot be safely disposed until the provider operation stops.

---

## 2. Changed and Created Files

### Production (4 modified, 1 created — all inside `server/src/BrewBotApp.Infrastructure/Persistence/`)
- `server/src/BrewBotApp.Infrastructure/Persistence/CommitCleanup.cs` (created: internal single-owner deferred commit cleanup coordinator)
- `server/src/BrewBotApp.Infrastructure/Persistence/EfUnitOfWork.cs` (preserve provider commit task, hand off in-flight commit to `CommitCleanup`, observe boundary-race late faults, defer session disposal via `CommitCleanup`)
- `server/src/BrewBotApp.Infrastructure/Persistence/IUnitOfWorkSession.cs` (internal default interface method `AttachDeferredCommitCleanup`)
- `server/src/BrewBotApp.Infrastructure/Persistence/EfUnitOfWorkSession.cs` (wires `AttachDeferredCommitCleanup` to `BrewBotDbContext`)
- `server/src/BrewBotApp.Infrastructure/Persistence/BrewBotDbContext.cs` (fast-path normal `Dispose`/`DisposeAsync`; deferred idempotent disposal when attached to active `CommitCleanup`)

### Tests (1 modified, 1 created — all inside `server/tests/BrewBotApp.Infrastructure.Tests/Persistence/`)
- `server/tests/BrewBotApp.Infrastructure.Tests/Persistence/UnitOfWorkPhaseTests.cs` (extended `CommitAsync_enforces_20s_timeout_when_session_ignores_cancellation_token` for pre-deadline non-completion, no premature `DisposeTransactionAsync`, no rollback/retry, and handle/UoW non-reusability)
- `server/tests/BrewBotApp.Infrastructure.Tests/Persistence/CommitCleanupTests.cs` (created: controllable clock + `TaskCompletionSource` signals with zero sleep; covers late success/fault/cancel, secret-free diagnostics, throwing `TraceListener`, cleanup without `UoW.DisposeAsync()`, 5s tx-dispose timeout non-concurrency, `ExecuteAsync` commit timeout, near-deadline completion, and real `BrewBotDbContext` + `EfUnitOfWorkSession` + DI `AsyncServiceScope` exit both before and after late commit completion without a live DB)

---

## 3. Verification Evidence (RED → GREEN)

- **Environment**: Windows, 16 logical processors (`Environment.ProcessorCount = 16`)
- **Concurrency settings**: `dotnet build -m`; VSTest/xUnit `-- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`

### 3.1 Behavioral RED (on base `375fbcf`, before production edits)
- **Command**:
  `dotnet test server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj -c Release --filter "FullyQualifiedName~UnitOfWorkPhaseTests|FullyQualifiedName~CommitCleanupTests|FullyQualifiedName~UnitOfWorkDependencyInjectionTests" --logger trx --results-directory .artifacts/er-r1-commit/red-behavioral -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`
- **Result**: `FAIL` | total=48, passed=39, failed=9, skipped=0 | elapsed=26.92s | exit=1
- **Failure reasons**:
  - Premature `DisposeTransactionAsync` on timeout while provider `COMMIT` was still running (`Expected: 0, Actual: 1`, including on real DI + `BrewBotDbContext`).
  - `CommitAsync` blocked on hanging `DisposeTransactionAsync` inside catch block instead of returning `CommitOutcomeUnknownException` immediately (`TimeoutException`).
  - Late commit failure/cancellation was not observed through `PersistenceDiagnostics` and throwing sink test failed (`Expected: True, Actual: False`).
- **Evidence**: `.artifacts/er-r1-commit/red-behavioral/red-run.log` and `.artifacts/er-r1-commit/red-behavioral/Kanstantsin_DESKTOP-GC5CBVH_2026-12-23_00_33_07_net10.0.trx`

### 3.2 Style, Formatting & Diff Gates (after implementation)
- `dotnet tool restore`: exit=0, elapsed=0.52s (`.artifacts/er-r1-commit/style/tool-restore.log`)
- `dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore`: exit=0, elapsed=31.76s (`.artifacts/er-r1-commit/style/format-style.log`)
- `dotnet csharpier format .`: exit=0, elapsed=1.33s (`.artifacts/er-r1-commit/style/csharpier.log`)
- `./scripts/check-code-style.ps1`: exit=0, elapsed=38.31s (`.artifacts/er-r1-commit/style/check-code-style.log`)
- `git diff --check`: exit=0 (`.artifacts/er-r1-commit/style/git-diff-check.log`)

### 3.3 Single Solution Build
- **Command**: `dotnet build server/BrewBotApp.slnx -c Release -m`
- **Result**: `PASS` | 0 Warning(s), 0 Error(s) | elapsed=31.73s | exit=0
- **Log**: `.artifacts/er-r1-commit/build/build.log`

### 3.4 GREEN Test Runs (`--no-build`)
- **Targeted (`UnitOfWorkPhaseTests | CommitCleanupTests | UnitOfWorkDependencyInjectionTests`)**:
  `dotnet test server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj -c Release --no-build --filter "FullyQualifiedName~UnitOfWorkPhaseTests|FullyQualifiedName~CommitCleanupTests|FullyQualifiedName~UnitOfWorkDependencyInjectionTests" --logger trx --results-directory .artifacts/er-r1-commit/green-targeted -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`
  - **Result**: `PASS` | passed=50, failed=0, skipped=0, total=50 | elapsed=8.66s | exit=0
  - **Evidence**: `.artifacts/er-r1-commit/green-targeted/test.log` + TRX in `.artifacts/er-r1-commit/green-targeted/`
- **Full (`BrewBotApp.Infrastructure.Tests`)**:
  `dotnet test server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj -c Release --no-build --logger trx --results-directory .artifacts/er-r1-commit/green-full -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`
  - **Result**: `PASS` | passed=2952, failed=0, skipped=0, total=2952 | elapsed=158.25s | exit=0
  - **Evidence**: `.artifacts/er-r1-commit/green-full/test.log` + TRX in `.artifacts/er-r1-commit/green-full/`

### 3.5 Integration Tests
- Per targeted integration policy and plan: no database reads or schema were changed, so no integration tests were selected and no database server was accessed.

---

## 4. Limitations, Cleanup & Stop Confirmation

- **Limitations**:
  - If a provider `COMMIT` or transaction/session disposal operation hangs forever and never finishes, the underlying transaction, session, and `BrewBotDbContext` remain retained until the provider operation terminates (cannot be safely disposed concurrently).
  - Real `BrewBotDbContext` + DI verification uses an in-process controllable `DbConnection`/`DbTransaction` (no live PostgreSQL server, per plan).
- **Cleanup**:
  - Removed obsolete initial compile-error directory `.artifacts/er-r1-commit/red`.
  - Retained `.artifacts/er-r1-commit/red-behavioral`, `.artifacts/er-r1-commit/style`, `.artifacts/er-r1-commit/build`, `.artifacts/er-r1-commit/green-targeted`, and `.artifacts/er-r1-commit/green-full` until Codex acceptance as required by the plan.
  - No git index modifications, commits, merges, or pushes were made.
- **Stop confirmation**: All task commands and file writes have completely stopped prior to publishing `RESULT`.

---

## 5. Correction Round 1 — `ER-R1-COMMIT-C1` (claimed READY `#413` → RUNNING `#414`)

### 5.1 Root Cause & Fix
- **Root cause**: In `#411`, `CommitCleanup.RunBoundedStepAsync` passed the 5 s `timeout.Token` into `EfUnitOfWorkSession.DisposeTransactionAsync(cancellationToken)`, which wraps `transaction.DisposeAsync().AsTask().WaitAsync(cancellationToken)`. When the 5 s timer fired while a real provider `DbTransaction.DisposeAsync()` was still in flight, the session wrapper itself cancelled and completed early (`stepTask.IsCompleted == true`), allowing `DrainPendingDisposalsAsync()` to start `session.DisposeAsync()` and `BrewBotDbContext.DisposeAsync()` prematurely.
- **Fix in `server/src/BrewBotApp.Infrastructure/Persistence/CommitCleanup.cs`**:
  - `RunInitialCleanupAsync` now calls `this.session.DisposeTransactionAsync(CancellationToken.None)` so the tracked `Task` represents the real provider `transaction.DisposeAsync()` operation rather than a cancelled inner `WaitAsync` wrapper. `RunBoundedStepAsync(string operation, Func<Task> action)` still enforces the 5 s diagnostic timeout externally via `stepTask.WaitAsync(timeout.Token)`, logs the timeout via `PersistenceDiagnostics`, and continues awaiting `stepTask` to real completion (observing any eventual late fault) before releasing session/context. Normal non-deferred `EfUnitOfWorkSession.DisposeTransactionAsync(cancellationToken)` is unchanged.
  - Simplified `TryDeferContextDisposal` by removing the unreachable `startBackgroundDrain` / `RunBackgroundDrainAsync` branch: by drain-loop invariant, `this.isReleased && !this.drainLoopRunning` guarantees no pending transaction or session disposal remains.

### 5.2 C1 Behavioral RED (on `#411`, before C1 fix)
- **Added test**: `CommitCleanupTests.Real_di_session_delayed_tx_dispose_past_5s_timeout_does_not_dispose_dbcontext_early` — real DI `AsyncServiceScope` + real `BrewBotDbContext` + real `EfUnitOfWorkSession` + gated `ControllableDbTransaction.DisposeAsync()`, deterministic `TraceListener` timeout diagnostic signal, and `ControllableTimeProvider.TimerCount` verification.
- **Command**:
  `dotnet test server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj -c Release --filter "FullyQualifiedName~UnitOfWorkPhaseTests|FullyQualifiedName~CommitCleanupTests|FullyQualifiedName~UnitOfWorkDependencyInjectionTests" --logger trx --results-directory .artifacts/er-r1-commit/c1-red -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`
- **Result**: `FAIL` | total=51, passed=50, failed=1, skipped=0 | elapsed=15.41s | exit=1
- **Failure reason**: `Assert.Equal() Failure: Values differ Expected: 2 Actual: 4` (`clock.TimerCount` jumped from 2 to 4 while `txDisposeGate` was still held because `DrainPendingDisposalsAsync()` prematurely started `deferred session disposal` and `deferred context disposal` after `EfUnitOfWorkSession`'s inner `WaitAsync` cancelled at 5 s).
- **Evidence**: `.artifacts/er-r1-commit/c1-red/red-run.log` and `.artifacts/er-r1-commit/c1-red/Kanstantsin_DESKTOP-GC5CBVH_2026-12-23_00_48_15_net10.0.trx`

### 5.3 C1 Style, Build & GREEN Gates (CPU=16)
- **Style & diff**: `dotnet tool restore` (0, 0.48s), `dotnet format style` (0, 31.18s), `dotnet csharpier format .` (0, 1.39s), `./scripts/check-code-style.ps1` (0, 38.34s), `git diff --check` (0) — logs in `.artifacts/er-r1-commit/c1-style/`.
- **Single Release build (`-m`)**: `PASS` | 0 Warning(s), 0 Error(s) | elapsed=10.79s | exit=0 (`.artifacts/er-r1-commit/c1-build/build.log`).
- **C1 GREEN targeted (`--no-build`)**: `PASS` | passed=51, failed=0, skipped=0, total=51 | elapsed=8.68s | exit=0 (`.artifacts/er-r1-commit/c1-green-targeted/`).
- **C1 GREEN full (`BrewBotApp.Infrastructure.Tests`, `--no-build`)**: `PASS` | passed=2953, failed=0, skipped=0, total=2953 | elapsed=149.16s | exit=0 (`.artifacts/er-r1-commit/c1-green-full/`).
- **DB / Integration / Git**: No DB server access, no integration runs, no git index/commit changes.
- **Retention & Stop confirmation**: Original `#411` and separate C1 `.artifacts/er-r1-commit/c1-*` evidence retained until Codex acceptance. All task commands and file writes have completely stopped prior to publishing `RESULT`.
