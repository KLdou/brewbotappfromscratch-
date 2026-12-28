# P2-REPLAY-GUARD-50 — Implementer Report (Antigravity/Gemini)

- **Branch / Base:** `feat/application` (`9ab0c07`), primary checkout `D:\Projects\brewbotappfromscratch`
- **Plan:** `docs/superpowers/plans/2026-12-28-replay-tracker.md`
- **Scope:** Independent validation of `5.4`, `2.1`, `50.1` (no P3, no session repository edits, no staging/commit, no schema/live DB)

## Separate Verdicts

1. **`5.4` (`ExternalReview/brewbotapp_code_review.md:49`, MAJOR-04 — dated audit, no SHA invented):** **Already fixed at `HEAD` (verified + characterized).**
   - Before `1b01f23` (`1b01f23~1`), `AccountWriteRepository` returned `WasReplayed: true` without closing the transaction, triggering `RollbackTransactionBestEffortAsync` and poisoning `EfUnitOfWork`. At `1b01f23`, replay exits switched to `CommitAsync`. Since `b8bf587` and at `HEAD` (`9ab0c07`), both replay exits (`AccountWriteRepository.cs:108,278`) call `RollbackCleanAsync(cancellationToken)` without an empty commit.
   - Added `Account_profile_replay_clean_scope_allows_subsequent_repository_command_in_same_scope` proving a real second `AccountWriteRepository.UpdateProfileAsync` write/commit (`WasReplayed: false`, version `2 -> 3`, 1 flush, 1 commit) succeeds in the same clean scope after Account profile replay.
2. **`2.1` (`ExternalReview/brewbot-review-d306c3c6a929.md:22`, P1):** **Already fixed at `HEAD` (not vulnerable; no session repository edits).**
   - All four cited `CommitAsync` exits at `d306c3c6a929` (`BrewSessionWriteRepository.cs:166,319-323,679` and `Steps.cs:652`) now call `RollbackCleanAsync` at `HEAD` (`BrewSessionWriteRepository.cs:175,330,690`, `Steps.cs:694`), and all six write entry points (`BrewSessionWriteRepository.cs:90,632`, `Steps.cs:35,150,282,464`) enforce `BrewSessionTransactionGuard.BeginCleanTransactionAsync` (explicit `DetectChanges()`, rejects dirty tracker before opening a transaction, and requires `AutoDetectChangesEnabled == true`).
   - Existing verified coverage: `BrewSessionStepsAutoRecalculationTests` (`Dirty_DbContext_tracker_with_AutoDetectChanges_disabled_rejects_all_entry_points_without_saving_or_clearing_tracker`, `StartSessionAsync_shortfall_preview_rolls_back_cleanly_without_flush_or_commit`, `CorrectStepTimingAsync_with_disabled_AutoDetectChanges_rejects_clean_tracker_before_transaction_and_succeeds_after_reenable`, `StartStepAsync_skips_non_boil_step_and_atomically_recalculates_selected_boil_step_with_replay`) and `BrewSessionWriteReplayTests.Real_EfUnitOfWork_is_not_poisoned_by_early_business_errors_in_BrewSessionWriteRepository`.
   - Concrete coverage gaps (non-blocking): shortfall preview test does not execute a second command in the same scope, and tests use in-memory `IUnitOfWorkSession` doubles rather than live PostgreSQL.
3. **`50.1` (`ExternalReview/brewbot-review-b8bf5871f224.md:5`, P2):** **Verified by inspection at `b8bf5871f224` and reproduced by test at `9ab0c07`, then fixed.**
   - `EfUnitOfWorkSession.HasPendingChanges` (`EfUnitOfWorkSession.cs:11`) called `context.ChangeTracker.HasChanges()` directly, missing CLR mutations on attached `Unchanged` entities when `AutoDetectChangesEnabled == false`.
   - Fixed in `EfUnitOfWorkSession.cs` by calling `context.ChangeTracker.DetectChanges()` only when `!context.ChangeTracker.AutoDetectChangesEnabled` before `HasChanges()` (no extra scan in normal mode, no tracker clearing, setting preserved).

## Edited Files (Allowlist Only)

- `server/src/BrewBotApp.Infrastructure/Persistence/EfUnitOfWorkSession.cs`: Explicit `DetectChanges()` before `HasChanges()` in `HasPendingChanges` only when `!context.ChangeTracker.AutoDetectChangesEnabled`.
- `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/ReplayUnitOfWorkNonPoisoningTests.cs`: Delegated `InMemorySession.HasPendingChanges` to production `EfUnitOfWorkSession.HasPendingChanges`; added `5.4` real follow-up command test and `50.1` dirty/clean disabled-`AutoDetectChangesEnabled` tests.

## Verification Evidence

- **RED (`50.1` before production edit):**
  `./scripts/run-task-gates.ps1 -OutDir .artifacts/replay50/red -Phase red -SkipFull -FocusedProject infra -FocusedFilter 'FullyQualifiedName~ReplayUnitOfWorkNonPoisoningTests'`
  - Exit `1` (`build`: 0W/0E, `39.19s`; `focused`: `16/17` passed, `1` failed, `9.55s`).
  - Exact failure: `Account_profile_replay_dirty_scope_with_disabled_AutoDetectChanges_rejects_without_flush_preserves_setting_and_poisons_uow` — `Assert.Throws() Failure: No exception was thrown` (`Expected: typeof(System.InvalidOperationException)`).
  - Retained: `.artifacts/replay50/red/summary.json`, `focused.log`, `trx-focused/focused.trx`.
- **FINAL (offline gates, no subsequent edits):**
  `./scripts/run-task-gates.ps1 -OutDir .artifacts/replay50/final -Phase final -FocusedProject infra -FocusedFilter 'FullyQualifiedName~ReplayUnitOfWorkNonPoisoningTests|FullyQualifiedName~BrewSessionStepsAutoRecalculationTests|FullyQualifiedName~EfUnitOfWorkTests'`
  - `ALL_PASSED=True`, `tests_final_candidate=True`, `tests_final=true`
  - Environment: CPU=16, `Configuration=Release`, `MaxCpuCount=0`, `MaxParallelThreads=0`, `skip_style=true` (style at Codex pre-commit only)
  - Steps: `diff-check` `0.1s` (exit 0), `git-status` `0.09s` (exit 0), `build` `14.88s` (0W/0E, exit 0), `focused` `10.78s` (`29/29` passed, exit 0), `app` `4.46s` (`1304/1304` passed, exit 0), `infra` `55.1s` (`3346/3346` passed, exit 0), `CONCURRENT_WALL=57.12s`.
  - Retained: `.artifacts/replay50/final/summary.json`, logs, and TRX files under `.artifacts/replay50/final/trx-{focused,app,infra}/`.

## Cleanup & Limitations

- **Limitations:** Offline unit/repository tests use real EF `ChangeTracker`, real `EfUnitOfWork`, and production `EfUnitOfWorkSession.HasPendingChanges` over an in-memory observed session (`InMemorySession`) without live PostgreSQL execution. Style/formatting deferred to Codex pre-commit.
- **Cleanup & stop confirmation:** No stray files outside `.artifacts/replay50/`; no staging or commits performed. All task writes and commands stopped prior to `RESULT` publication.
