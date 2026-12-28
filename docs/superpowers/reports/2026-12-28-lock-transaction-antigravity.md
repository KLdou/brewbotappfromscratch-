# P2-LOCK-TRANSACTION-6 — Implementer Report (Antigravity/Gemini)

- **Branch / Base:** `feat/application` (`c68daa1`), primary checkout `D:\Projects\brewbotappfromscratch`
- **Plan:** `docs/superpowers/plans/2026-12-28-lock-transaction.md`
- **Finding validated:** `SEC-02` (`ExternalReview/brewbotapp_feat_application.md:45`, dated 2026-12-12, no SHA invented) across all 6 cited `*WriteLocks.cs` helpers plus `BrewSessionWriteLocks.cs` (no SEC-03, lock order, or key changes; no P3, staging/commit, schema, or live DB)

## Validation & Trace

- **Verdict:** **Missing defensive invariant (confirmed and fixed); no reachable production autocommit call found.**
- **Production DI & EF session trace:** `DependencyInjection.cs:171,177` registers `BrewBotDbContext` and `IUnitOfWork` (`EfUnitOfWork`) as scoped. `EfUnitOfWork`'s public DI constructor (`EfUnitOfWork.cs:24-43`) wraps that exact scoped `BrewBotDbContext` in `EfUnitOfWorkSession`, whose `BeginAsync` (`EfUnitOfWorkSession.cs:31-34`) calls `context.Database.BeginTransactionAsync(cancellationToken)`, populating `Database.CurrentTransaction` on the same scoped context.
- **Call-path audit:** All 94 `*WriteLocks.Acquire*` call sites across 20 production repository files execute inside an active `BeginTransactionAsync` / `BeginCleanTransactionAsync` transaction (or private helpers invoked exclusively within one). No demonstrated race or double-spend was observed; the gap was that none of the 8 acquisition methods enforced `dbContext.Database.CurrentTransaction is not null` before issuing `pg_catalog.pg_advisory_xact_lock`.

## Changes

- **Production (`server/src/BrewBotApp.Infrastructure/Repositories/`):**
  - Added `AdvisoryTransactionLock.cs`: centralizes `ArgumentNullException.ThrowIfNull(dbContext)`, `dbContext.Database.CurrentTransaction is null` guard (`InvalidOperationException` before command execution/connection open), and parameterized `ExecuteSqlInterpolatedAsync($"SELECT pg_catalog.pg_advisory_xact_lock({lockKey})", cancellationToken)`. No implicit begin/commit, key changes, provider switches, or test exemptions.
  - Updated all seven `*WriteLocks.cs` (`AccountWriteLocks`, `BrewPlanWriteLocks`, `BrewSessionWriteLocks`, `EquipmentWriteLocks`, `InventoryWriteLocks`, `RecipeWriteLocks`, `WaterWriteLocks`) to delegate SQL execution to `AdvisoryTransactionLock.AcquireAsync` while preserving existing input validation and lock keys.
- **Tests (`server/tests/BrewBotApp.Infrastructure.Tests/Repositories/`):**
  - Added `OfflineAdvisoryLockTestFixture.cs` and `AdvisoryTransactionLockTests.cs`: covers all 8 acquisition methods for no-transaction rejection before open/execution, transaction-on-another-context rejection, same-context active EF transaction SQL/key/token/caller-ownership verification, cancellation propagation, null-context, and empty-owner validation.
  - Adapted `ReplayUnitOfWorkNonPoisoningTests.cs` (`InMemorySession` now drives real EF `BeginTransactionAsync`/`CommitAsync`/`RollbackAsync`/`DisposeAsync` on `RecordingDbConnection`) and the 19 existing fake-EF lock fixtures to attach a test `DbTransaction` via `OfflineAdvisoryLockTestFixture.AttachOfflineTransaction` without weakening assertions or changing lock capture/counts.

## Verification Evidence

- **RED (before production edits):**
  `./scripts/run-task-gates.ps1 -OutDir .artifacts/lock6/red -Phase red -SkipFull -FocusedProject infra -FocusedFilter 'FullyQualifiedName~AdvisoryTransactionLockTests'`
  - Exit `1` (`build`: 0W/0E, `37.14s`; `focused`: `28/46` passed, `18` failed, `8.96s` — all 8 no-transaction, all 8 other-context-transaction, and 2 `InventoryWriteLocks` null-context tests failed as expected).
  - Retained: `.artifacts/lock6/red/summary.json`, `focused.log`, `trx-focused/focused.trx`.
- **FINAL (offline gates, no subsequent edits):**
  `./scripts/run-task-gates.ps1 -OutDir .artifacts/lock6/final -Phase final -FocusedProject infra -FocusedFilter 'FullyQualifiedName~AdvisoryTransactionLockTests|FullyQualifiedName~WriteLockTests|FullyQualifiedName~ReplayUnitOfWorkNonPoisoningTests'`
  - `ALL_PASSED=True`, `tests_final_candidate=True`, `tests_final=true`
  - Environment: CPU=16, `Configuration=Release`, `MaxCpuCount=0`, `MaxParallelThreads=0`, `skip_style=true` (style at Codex pre-commit only)
  - Steps: `diff-check` `0.25s` (exit 0), `git-status` `0.06s` (exit 0), `build` `18.76s` (0W/0E, exit 0), `focused` `9.39s` (`66/66` passed, exit 0), `app` `4.73s` (`1304/1304` passed, exit 0), `infra` `54.51s` (`3392/3392` passed, exit 0), `CONCURRENT_WALL=56.66s`.
  - Retained: `.artifacts/lock6/final/summary.json`, logs, and TRX files under `.artifacts/lock6/final/trx-{focused,app,infra}/`.

## Cleanup & Offline Limits

- **Offline limits:** Tests verify real EF Core `Database.CurrentTransaction` and command interception against offline test `DbConnection`/`DbTransaction` doubles without live PostgreSQL execution. Code style/formatting deferred to Codex pre-commit.
- **Cleanup & stop confirmation:** No stray files outside `.artifacts/lock6/`; no staging or commits performed. All task writes and commands stopped prior to `RESULT` publication.
