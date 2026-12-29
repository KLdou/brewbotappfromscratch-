# P2-NTF-READ-C2 — Antigravity Report

- **Task**: `P2-NTF-READ-C2` (`feat/application`, correction round 2)
- **Plan**: `docs/superpowers/plans/2026-12-29-ntf-read.md` (`## C2 — preserve loader failures`)
- **Outcome**: `completed`
- **tests_final**: `true`

## Changes
- `server/src/BrewBotApp.Infrastructure/Repositories/ReminderReadRepository.cs`: Removed the broad `catch (Exception ex) when (ex is ArgumentException or OverflowException)` from around `await ReminderStore.LoadReconciliationInputAsync(...)`. Kept only `catch (InvalidOperationException ex) when (TryGetMissingScopeField(ex, out var field))` on the loader `await`, while preserving the C1 `ArgumentException`/`OverflowException` mapping strictly around pure `ReminderReadProjection.Project(...)`.
- `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/ReminderReadRepositoryTests.cs`: Added `UserSettingsTableFault` injection hook to `InMemoryReadUnitOfWork.GetTable<UserSettingsRow>()` and two behavioral tests (`GetSessionRemindersAsync_WhenLoaderThrowsOverflowException_DoesNotSwallowAndDisposesSnapshot`, `GetSessionRemindersAsync_WhenLoaderThrowsArgumentException_DoesNotSwallowAndDisposesSnapshot`) asserting exact sentinel exception propagation (`Assert.Same`), snapshot disposal (`BeginCount == 1`, `DisposeCount == 1`), and zero writes (`SaveChangesCalls == 0`, `!dbContext.ChangeTracker.HasChanges()`).
- Preserved prior reports and uncommitted implementation; no staging, commit, or live DB usage.

## Verification

### Behavioral RED (before production edit)
- Command: `./scripts/run-task-gates.ps1 -Phase red -FocusedProject infra -FocusedFilter 'FullyQualifiedName~ReminderRead' -OutDir .artifacts/ntfread/c2red -SkipFull`
- Result: `EXIT=1` (`build` EXIT=0 in 6.42s, 0 warnings/0 errors; `focused` EXIT=1 in 9.49s)
- TRX: `.artifacts/ntfread/c2red/trx-focused/focused.trx` — `total=8, executed=8, passed=6, failed=2, skipped=0` (both new sentinel tests failed as expected because loader exceptions were swallowed).
- Summary: `.artifacts/ntfread/c2red/summary.json`

### Formatting
- Command: `dotnet csharpier format server/src/BrewBotApp.Infrastructure/Repositories/ReminderReadRepository.cs server/tests/BrewBotApp.Infrastructure.Tests/Repositories/ReminderReadRepositoryTests.cs`
- Result: `EXIT=0` (2 files formatted in 791ms).

### Final Gates (on unchanged final inputs)
- Command: `./scripts/run-task-gates.ps1 -Phase final -FocusedProject both -FocusedFilter 'FullyQualifiedName~ReminderRead' -OutDir .artifacts/ntfread/c2final`
- Result: `EXIT=0`, `ALL_PASSED=True`, `CONCURRENT_WALL=55.72s`
- Steps:
  - `diff-check` EXIT=0 (0.25s), `diff-check-staged` EXIT=0 (0.22s), `git-status` EXIT=0 (0.22s)
  - `build` EXIT=0 (5.17s, warnings=0, errors=0)
  - `focused-app` EXIT=0 (2.9s) — `.artifacts/ntfread/c2final/trx-focused-app/focused-app.trx` (`5/5` passed)
  - `focused-infra` EXIT=0 (8.88s) — `.artifacts/ntfread/c2final/trx-focused-infra/focused-infra.trx` (`8/8` passed)
  - `app` EXIT=0 (3.94s) — `.artifacts/ntfread/c2final/trx-app/app.trx` (`1408/1408` passed)
  - `infra` EXIT=0 (55.72s) — `.artifacts/ntfread/c2final/trx-infra/infra.trx` (`3662/3662` passed)
- Summary: `.artifacts/ntfread/c2final/summary.json` (workerCpu not recorded by runner).

## Limitations, Cleanup & Stop Confirmation
- Live PostgreSQL / Persistent GET integration suites were not run (out of scope per assignment; no live DB claims).
- No temporary files left in tracked paths; raw evidence retained under ignored `.artifacts/ntfread/c2red` and `.artifacts/ntfread/c2final`.
- All task file writes and background commands have stopped.
