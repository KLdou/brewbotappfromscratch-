# P2-USAGE-CLEANUP-102 — Implementer Report (Antigravity / Gemini)

- **Branch / Base:** `feat/application` (`8bf860d`)
- **Plan:** `docs/superpowers/plans/2026-12-28-usage-cleanup-failure.md`
- **Outcome:** `completed` (`tests_final: true`, `commands_stopped: true`)

## Findings Validation & Changes
Validated `ExternalReview/brewbot-review-b21bd38c4a7b.md:11` (`#102.1`) and `:19` (`#102.2`) against `b21bd38c4a7b`, `HEAD` (`8bf860d`), and `docs/superpowers/plans/2026-12-27-usage-save-conflict.md:14-26`:
- **`#102.1` (P2 — Confirmed diagnostics loss; fixed in production):**
  - `EfUnitOfWork` attaches independent rollback/dispose failures to `primaryFailure.Data["PersistenceCleanupFailure"]` (single `Exception` or `List<Exception>`) and rethrows `primaryFailure`.
  - `BrewSessionUsageWriteRepository.SaveWithExceptionMappingAsync` unconditionally caught `DbUpdateConcurrencyException` and exact `23505 uq_domain_operation_idempotency` without checking for attached cleanup failures, swallowing cleanup diagnostics into a typed `Conflict`.
  - **Fix:**
    - `server/src/BrewBotApp.Infrastructure/Persistence/EfUnitOfWork.cs`: Added `internal const string PersistenceCleanupFailureDataKey = "PersistenceCleanupFailure"` and `internal static bool HasCleanupFailure(Exception exception)`, reused inside `AttachCleanupFailure`.
    - `server/src/BrewBotApp.Infrastructure/Repositories/BrewSessionUsageWriteRepository.Helpers.cs`: Guarded both `catch` filters in `SaveWithExceptionMappingAsync` with `!EfUnitOfWork.HasCleanupFailure(ex)` so compound save+cleanup failures propagate the exact original exception and attached diagnostics unchanged while preserving normal conflict mapping, single rollback/dispose, no retry, and poisoned UoW semantics.
- **`#102.2` (P2 — Confirmed test-coverage gap only; no production defect):**
  - Production `CommitTwoPhaseUsageRevisionAsync` already limits `SaveWithExceptionMappingAsync` to explicit flushes 1–2; recalculation and `CommitAsync` (implicit flush 3 + provider commit) are outside the mapper.
  - **Tests (`server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewSessionUsageSaveConflictTests.cs`):**
    - `#102.1`: Added 10-case `[Theory]` covering early (flush 1) and late (flush 2) explicit saves, both `DbUpdateConcurrencyException` and exact `23505 uq_domain_operation_idempotency`, with independent rollback failure, dispose failure, and both together; asserts primary exception identity, attached single/list secondary failures, `FlushCount`, `Recalc=0`, `Commit=0`, `Rollback=1`, `DisposeTransaction=1`, zero suppression depth, and poisoned UoW (`BeginTransactionAsync` throws `InvalidOperationException`).
    - `#102.2`: Added boundary tests verifying explicit flush 2 maps to typed `Conflict` while implicit commit flush 3 propagates exact exception unchanged (`Flush=3, Recalc=1, Commit=0, Rollback=1, DisposeTransaction=1`), recalculation faults propagate unchanged before commit (`Flush=2, Recalc=1, Commit=0, Rollback=1, DisposeTransaction=1`), provider `CommitAsync` failure surfaces `CommitOutcomeUnknownException` (`Flush=3, Recalc=1, Commit=1, Rollback=0, DisposeTransaction=1`), and actual caller `CancellationToken` cancellation mid-flush propagates `OperationCanceledException`.

## Verification Evidence
- **Behavioral RED (before production edits):**
  - `.artifacts/usage102/red`: build failed on 1 missing `using BrewBotApp.Application.Persistence;` in test file; fixed using only.
  - `.artifacts/usage102/red-2`: `./scripts/run-task-gates.ps1 -OutDir .artifacts/usage102/red-2 -Phase red -SkipFull -FocusedProject infra -FocusedFilter 'FullyQualifiedName~BrewSessionUsageSaveConflictTests'` — build `0W/0E` (`5.69s`), focused `21/31` passed, `10` failed (all 10 `#102.1` cleanup-failure cases failed `Assert.Same` because the exception was swallowed into `Conflict`; all `#102.2` boundary tests passed on existing code).
- **Final offline gates (unchanged final inputs):**
  - Command: `./scripts/run-task-gates.ps1 -OutDir .artifacts/usage102/final -Phase final -FocusedProject infra -FocusedFilter 'FullyQualifiedName~BrewSessionUsage|FullyQualifiedName~UnitOfWorkPhaseTests'`
  - CPU/concurrency: `cpu_count=16`, `Release`, `max_cpu_count=0`, `max_parallel_threads=0`, `skip_style=true` (style runs at Codex pre-commit only).
  - `diff-check`: exit `0` (`0.1s`); `git-status`: exit `0` (`0.06s`); `build`: exit `0`, `0W/0E` (`10.16s`).
  - `focused`: `163/163` passed (`18.87s`), TRX `.artifacts/usage102/final/trx-focused/focused.trx`.
  - `app`: `1304/1304` passed (`4.33s`), TRX `.artifacts/usage102/final/trx-app/app.trx`.
  - `infra`: `3333/3333` passed (`60.41s`), TRX `.artifacts/usage102/final/trx-infra/infra.trx`.
  - Concurrent wall: `62.42s`; `all_passed=true`; `tests_final_candidate=true`; summary `.artifacts/usage102/final/summary.json`.

## Limitations, Pending Checks & Cleanup
- Offline `EfUnitOfWork` with fake `IUnitOfWorkSession`; live PostgreSQL execution was not authorized or run.
- Scoped strictly to Usage (`BrewSessionUsageWriteRepository.Helpers.cs`); P3 deduplication with `BrewSessionPostBrewWriteRepository` was explicitly out of scope.
- Style/formatting checks deferred to Codex pre-commit per plan.
- No staging, commits, pushes, schema changes, or out-of-scope edits. Evidence retained in `.artifacts/usage102/{red,red-2,final}`.
- **Confirmation:** All task writes and verification commands have stopped.
