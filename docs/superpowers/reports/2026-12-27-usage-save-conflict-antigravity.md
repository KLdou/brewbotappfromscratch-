# P2-USAGE-SAVE-CONFLICT Report (Antigravity)

- **Task:** `P2-USAGE-SAVE-CONFLICT` (follow-up §4.2, BRE-21; session `cc8ffed1-c995-4960-a96a-1085f478f736`, base `b1be918`)
- **Environment:** Windows 10 (build 26100), .NET SDK `10.0.401`, `16` logical CPUs; tests run concurrently with `RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`.
- **Evidence root:** `.artifacts/usage-save-conflict-613/` (`red/` and `final/` logs + unique TRX retained for Codex acceptance).

## Changed files (exact allowlist, 3 files + this report)
- `server/src/BrewBotApp.Infrastructure/Repositories/BrewSessionUsageWriteRepository.Helpers.cs` (+44/-3): added private `SaveWithExceptionMappingAsync` matching `BrewSessionPostBrewWriteRepository` precedent (`DbUpdateConcurrencyException` -> `Conflict/ExpectedSessionConcurrencyVersion`; `DbUpdateException` whose immediate `InnerException` is `PostgresException` with `SqlState == "23505"` and exact `ConstraintName == "uq_domain_operation_idempotency"` -> `Conflict/IdempotencyKey`; everything else propagates untouched). Routed all 3 `SaveChangesAsync` sites in `CommitTwoPhaseUsageRevisionAsync` through it (stopping immediately without calling `RollbackCleanAsync`, next flush, recalc, or commit, and preserving `SuppressConcurrencyVersionAdvance()` disposal).
- `server/src/BrewBotApp.Infrastructure/Repositories/BrewSessionUsageWriteRepository.Corrections.cs` (+40/-7): routed all 7 `SaveChangesAsync` sites (Void x2, PackageSwap x3 incl. suppressed flush, Correct x2) through `SaveWithExceptionMappingAsync`, returning typed `Failure` immediately on mapped conflict without calling `RollbackCleanAsync`, subsequent flush, recalc, or commit.
- `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewSessionUsageSaveConflictTests.cs` (new): offline suite wrapping real `EfUnitOfWork` + `BrewSessionUsageWriteRepository` with a fake `IUnitOfWorkSession` (no production test hooks, `RepositoryTestUnitOfWork.cs` untouched). Covers all 5 phases (`record`, `associate`, `void`, `swap`, `correct`), early/late/suppressed flushes (14 theory cases), assertions on `FlushCount`, `RecalcCallCount == 0`, `CommitCount == 0`, `RollbackCount == 1`, `suppressConcurrencyVersionAdvanceDepth == 0`, 6 negative propagation controls (wrong constraint, wrong SqlState, wrapped inner, text-only message, unrelated exception, cancellation), and successful flow control.

## Behavioral RED (before production edits)
- `RED_BUILD`: `dotnet build server/BrewBotApp.slnx -c Release -m` -> exit `0`, `6862 ms` (`red/build.log`)
- `RED_APP` (filter `BrewSessionUsageSaveConflictTests|BrewSessionUsageCommandsTests`, `red/app-trx`): passed, 6/0/0 (6 total), `3346 ms`, exit `0`.
- `RED_INFRA` (same filter, `red/infra-trx`): failed, 1/15/0 (16 total), `9548 ms`, exit `1` — all 14 mapped conflict cases propagated raw `DbUpdateConcurrencyException` / `DbUpdateException (23505)` (and success-control flush expectation was adjusted from `2` to `3` to include `EfUnitOfWork.CommitAsync`'s flush).

## Final style, build, and GREEN gates (`final/`)
- Site audit (`BrewSessionUsageWriteRepository*.cs`): `DIRECT_SAVE_COUNT=1` (only line 445 inside `SaveWithExceptionMappingAsync`).
- `dotnet tool restore` -> exit `0`, `348 ms` (`final/tool-restore.log`)
- `dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore` -> exit `0`, `33840 ms` (`final/format-style.log`)
- `dotnet csharpier format .` -> exit `0`, `1499 ms` (`final/csharpier.log`)
- `./scripts/check-code-style.ps1` -> exit `0`, `40224 ms` (`final/check-style.log`)
- `git diff --check` -> exit `0`, `76 ms` (`final/diff-check.log`)
- `dotnet build server/BrewBotApp.slnx -c Release -m` -> exit `0`, `11156 ms` (`final/final-build.log`)
- `Application.Tests` (Release, `--no-build`, `final/app/trx`) -> passed, 1269/0/0 (1269 executed), `3635 ms`, exit `0`
- `Infrastructure.Tests` (Release, `--no-build`, `final/infra/trx`) -> passed, 3154/0/0 (3154 executed; conflict subset 16/16), `194153 ms`, exit `0`

## Unselected checks, deferred gaps, cleanup, and stop confirmation
- **Unselected / deferred:** write-only change; no GET suites, no mutating/PostgreSQL integration suites, no provisioning, no DB/schema/migration/seed/grant/env changes, and no commits. Real Npgsql/PostgreSQL constraint-name emission (`uq_domain_operation_idempotency`), real EF Core concurrency-token flush failure, and real transaction rollback remain deferred to an authorized mutating PostgreSQL verification run.
- **Cleanup:** retained `.artifacts/usage-save-conflict-613/` for Codex acceptance; no temp files outside `.artifacts/`.
- **All task commands and writes have stopped.**

## Codex acceptance 616
Reviewed all ten direct save sites and the EfUnitOfWork.SaveCoreAsync failure path:
the UoW already rolls back and is poisoned; a second clean rollback is invalid.
Verified RED counters and independently repeated tool restore, style, format,
check-code-style, diff and Release -m (2.47s, zero warnings/errors), exit 0.
Parallel Release --no-build TRX (16 logical CPUs, both settings 0):
Application.Tests 1269/0/0 (3.90s), Infrastructure.Tests 3154/0/0 (190.54s),
both exit 0; all 16 new tests passed. No GET or write integrations. Injected
exceptions verify the mapping and rollback calls, not PostgreSQL durability.
Follow-up §4.2 is from the Dec 25 plan; original #16 still needs PG verification.
Removed scoped usage-save-conflict-613 and usage-save-conflict-616 evidence after review.
