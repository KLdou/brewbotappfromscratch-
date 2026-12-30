# ER-ROLLBACK-INSPECTION — Antigravity Report

- **Task:** `ER-ROLLBACK-INSPECTION` (S2-018.01) on `feat/telegram-ai`
- **Plan:** `docs/superpowers/plans/2026-12-30-phase3-rollback-inspection.md`
- **Outcome:** `completed`
- **tests_final:** `true` (all final offline gates passed on unchanged final inputs)

## Changes

- `server/src/BrewBotApp.Infrastructure/Persistence/EfUnitOfWork.cs`: Wrapped only the locked dirtiness inspection block in `RollbackCleanCoreAsync` in `try`/`catch (Exception failure)`, running `await RollbackTransactionPreservingAsync(transaction, failure, poison: true)` outside `this.gate` and rethrowing the identical primary exception (`throw;`). Access/ownership checks (`CheckAccess`, `EnsureActive`), cancellation, dirty, successful clean rollback, and commit paths remain unchanged.
- `server/tests/BrewBotApp.Infrastructure.Tests/Persistence/UnitOfWorkPhaseTests.cs`: Extended `RecordingSession` with `HasPendingChangesFailure` and added two behavioral tests (`Rollback_clean_inspection_failure_cleans_up_immediately_poisons_and_skips_disposal_retry` and `Rollback_clean_inspection_failure_preserves_primary_exception_identity_on_secondary_cleanup_failures`) verifying immediate cleanup before caller disposal, no retry on transaction or unit-of-work disposal, forbidden reuse, and primary exception identity with attached secondary cleanup failures.

## Verification

Environment: logical CPUs `16`, configuration `Release`, `RunConfiguration.MaxCpuCount=0`, `xUnit.MaxParallelThreads=0`, PowerShell `5.1.26100.9168`.

### Behavioral RED
Command: `powershell -NoProfile -NonInteractive -File scripts/run-task-gates.ps1 -Phase baseline -OutDir .artifacts/erinspect/red -FocusedProject infra -FocusedFilter 'FullyQualifiedName~UnitOfWorkPhaseTests|FullyQualifiedName~CommitCleanupTests' -SkipFull`
- `build` (Release, `-m`): passed, 0 warnings, 0 errors, 46.31s, exit 0
- `focused` (`UnitOfWorkPhaseTests|CommitCleanupTests`): failed (expected behavioral RED), 58 passed / 2 failed / 0 skipped (60 executed), 9.83s, exit 1; first failure: `Rollback_clean_inspection_failure_preserves_primary_exception_identity_on_secondary_cleanup_failures` (`Assert.IsType` expected `List<Exception>`, actual `null` because cleanup did not run) and `Rollback_clean_inspection_failure_cleans_up_immediately_poisons_and_skips_disposal_retry` (actual events `["begin"]` vs expected `["begin", "rollback", "transaction-dispose"]`); log `.artifacts/erinspect/red/focused.log`, TRX `.artifacts/erinspect/red/trx-focused/focused.trx`, summary `.artifacts/erinspect/red/summary.json`.

### Final GREEN
Command: `powershell -NoProfile -NonInteractive -File scripts/run-task-gates.ps1 -Phase final -OutDir .artifacts/erinspect/final -FocusedProject infra -FocusedFilter 'FullyQualifiedName~UnitOfWorkPhaseTests|FullyQualifiedName~CommitCleanupTests'`
- `diff-check` / `diff-check-staged` / `git-status`: passed, 0.25s / 0.21s / 0.22s, exit 0
- `build` (Release, `-m`): passed, 0 warnings, 0 errors, 37s, exit 0
- `focused` (`UnitOfWorkPhaseTests|CommitCleanupTests`): passed, 60 passed / 0 failed / 0 skipped (60 executed), 9.41s, exit 0
- `app` (`BrewBotApp.Application.Tests`, concurrent): passed, 1877 passed / 0 failed / 0 skipped (1877 executed), 6.82s, exit 0
- `infra` (`BrewBotApp.Infrastructure.Tests`, concurrent): passed, 3824 passed / 0 failed / 0 skipped (3824 executed), 65.72s (concurrent wall 65.71s), exit 0
- Retained evidence: `.artifacts/erinspect/final/summary.json`, `.artifacts/erinspect/final/env.txt`, `.artifacts/erinspect/final/git-status.txt`, per-step `.log`/`.exit`/`.elapsed`, and TRXs under `.artifacts/erinspect/final/trx-focused/focused.trx`, `trx-app/app.trx`, `trx-infra/infra.trx`.

## Cleanup, Limitations, and Handoff

- **Cleanup:** No temporary source files, commits, external calls, or databases created. Evidence under `.artifacts/erinspect/{red,final}` retained for Codex review. Pre-existing untracked files in workspace left untouched.
- **Unselected / pending checks:** Offline only per plan; no PostgreSQL/integration tests or formatting (`csharpier` runs at pre-commit) were executed.
- **Stop confirmation:** All task file writes and verification commands have stopped prior to publishing `RESULT`.
