# P2-NTF-APPLY-C1 Report (Antigravity)

- **Task:** `P2-NTF-APPLY-C1` (correction round 1 for `P2-NTF-APPLY`)
- **Plan:** `docs/superpowers/plans/2026-12-29-ntf-apply.md`
- **Status:** Completed (`tests_final: true`)

## Changes
- `server/src/BrewBotApp.Infrastructure/Repositories/ReminderReconciliationRepository.cs`
  - Removed `SaveChangesAsync` from `ReconcileInActiveTransactionAsync`; active core now stages only and validates all closures, repeat updates, and affected deliveries before mutating or adding rows.
  - `ReconcileScopeAsync` now owns `CommitAsync` (single flush on mutation), maps `DbUpdateConcurrencyException` and PostgreSQL unique-violation `DbUpdateException` to typed `Conflict` without calling `RollbackCleanAsync` after a commit attempt or provider fault, and uses `RollbackCleanAsync` only on clean active exits (`!IsSuccess` or no-op, zero flushes).
  - Narrowed missing-scope mapping (`TryGetMissingScopeField`) to the exact three `ReminderStore` `InvalidOperationException` messages (`UserSettings`, `BrewPlanId`, `BrewSessionId`).
  - Introduced `OwnerLockPrimitives` (defaulting to `AccountWriteLocks`, `BrewPlanWriteLocks`, `BrewSessionWriteLocks`) so production `AcquireOwnerLocksAsync` orchestration is exercised directly in tests.
- `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/ReminderReconciliationRepositoryTestSession.cs`
  - Added offline `IUnitOfWorkSession` implementation with snapshot/restore on rollback and flush/commit/rollback counters for real `EfUnitOfWork` testing.
- `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/ReminderReconciliationRepositoryTests.cs`
  - Migrated tests to real `EfUnitOfWork` + `ReminderReconciliationRepositoryTestSession`, added production lock orchestration test, repeat-update (`Sent` + stale queued repeat cancelled) test, exact missing-scope & non-masked arbitrary `InvalidOperationException` test, and `EfUnitOfWork` flush/conflict/failure/cancellation regression tests. Replaced connection strings with non-secret dummy placeholders.

## Verification
- **C1 RED:** `powershell -NoProfile -NonInteractive -File scripts/run-task-gates.ps1 -Phase red -FocusedProject infra -FocusedFilter 'FullyQualifiedName~ReminderReconciliationRepository' -SkipFull -OutDir .artifacts/ntfapply/c1red`
  - Exit: `1`; `build` exit `0` (6.42s, 0 warnings/0 errors); `focused` exit `1` (9.67s, 12 executed, 3 passed, 9 failed — real behavioral RED on `EfUnitOfWork` double-flush, no-op flush, masked conflict/failure/cancellation, and broad missing-scope catch).
  - Evidence: `.artifacts/ntfapply/c1red/summary.json`, `.artifacts/ntfapply/c1red/trx-focused/focused.trx`
- **Format:** `dotnet tool run csharpier format` on the 3 C# files — exit `0` (1083ms).
- **C1 Final:** `powershell -NoProfile -NonInteractive -File scripts/run-task-gates.ps1 -Phase final -FocusedProject infra -FocusedFilter 'FullyQualifiedName~ReminderReconciliationRepository' -OutDir .artifacts/ntfapply/c1final`
  - Exit: `0` (`ALL_PASSED=True`); `diff-check` 0.25s, `diff-check-staged` 0.21s, `git-status` 0.22s, `build` 10.9s (0 warnings/0 errors).
  - `focused`: exit `0`, 9.29s, 13/13 passed (`.artifacts/ntfapply/c1final/trx-focused/focused.trx`).
  - `app`: exit `0`, 4.98s, 1398/1398 passed (`.artifacts/ntfapply/c1final/trx-app/app.trx`).
  - `infra`: exit `0`, 55.26s, 3639/3639 passed (`.artifacts/ntfapply/c1final/trx-infra/infra.trx`).
  - Concurrent wall: `55.25s`; worker CPU: not recorded by TRX.
  - Summary: `.artifacts/ntfapply/c1final/summary.json`

## Limitations & Cleanup
- Offline verification only; no live PostgreSQL DB was touched, and no files were staged or committed.
- Initial report (`docs/superpowers/reports/2026-12-29-ntf-apply-antigravity.md`) and `.artifacts/ntfapply/red|final` preserved untouched.
- All task writes and commands have stopped.

## Codex acceptance
C1 supersedes initial report. Verified actual EfUnitOfWork implementation,
independent lock delegates, no-op rollback and single commit flush. C1 RED
9/12 failures; final Release exits and TRX checked (zero failed/skipped).
Offline session simulates storage; live locks and EF updates remain for the
PostgreSQL worker test. Removed reviewed .artifacts/ntfapply/{red,final,c1red,c1final}
including logs, exit files, summaries and TRX, and .artifacts/ntf-apply-next.md.
