# P2-NTF-READ-C1 — Antigravity Report

- **Task ID:** `P2-NTF-READ-C1` (correction round 1)
- **Branch:** `feat/application`
- **Plan:** `docs/superpowers/plans/2026-12-29-ntf-read.md` (C1 addendum)
- **Prior report preserved:** `docs/superpowers/reports/2026-12-29-ntf-read-antigravity.md` (untouched)
- **`tests_final`:** `true`
- **`commands_stopped`:** `true`

## Changes Implemented

1. **Projection scope validation (`server/src/BrewBotApp.Application/Notifications/ReminderReadProjection.cs`):**
   - Rejected `input.Scope is null`, `input.Scope.BrewSessionId != brewSessionId`, and `input.Scope.BrewPlanId != brewPlanId` with `ArgumentException` before reconciliation or returning any data.
2. **Narrow overflow mapping at read boundary (`server/src/BrewBotApp.Infrastructure/Repositories/ReminderReadRepository.cs`):**
   - Mapped `OverflowException` alongside `ArgumentException` (`catch (Exception ex) when (ex is ArgumentException or OverflowException)`) to `QueryResult<SessionRemindersPage>.Failure(new QueryError(QueryFailureKind.InvalidData, "Notifications"))` at the loader/projection boundary without masking provider errors or cancellation.
3. **Tests added (RED before production):**
   - `server/tests/BrewBotApp.Application.Tests/Notifications/ReminderReadTests.cs`: `Project_RejectsMismatchedInputScopeBeforeReturningData` (verifies both `BrewSessionId` and `BrewPlanId` mismatches throw `ArgumentException`).
   - `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/ReminderReadRepositoryTests.cs`: `GetSessionRemindersAsync_ReconciliationOverflow_MapsToInvalidDataDisposesSnapshotWithoutWrites` (exercises actual `ReminderStore.LoadReconciliationInputAsync` + `ReminderReadProjection.Project` through `ReminderReadRepository` with a stale active `NotificationRow` at `ConcurrencyVersion = long.MaxValue` on a cancelled session; verifies typed `InvalidData`/`Notifications`, snapshot begin/dispose = 1/1, `SaveChangesCalls = 0`, and no `ChangeTracker` mutations).

## Verification Evidence

### Behavioral RED (`.artifacts/ntfread/c1red/`)
- Command: `powershell -NoProfile -NonInteractive -File scripts/run-task-gates.ps1 -Phase red -FocusedProject both -FocusedFilter 'FullyQualifiedName~ReminderRead' -OutDir .artifacts/ntfread/c1red -SkipFull`
- `build`: EXIT=0, elapsed=6.75s, warnings=0, errors=0
- `focused-app`: EXIT=1, elapsed=2.88s, total=5, executed=5, passed=4, failed=1, skipped=0 (`Project_RejectsMismatchedInputScopeBeforeReturningData` failed before fix)
- Summary/TRX: `.artifacts/ntfread/c1red/summary.json`, `.artifacts/ntfread/c1red/trx-focused-app/focused-app.trx`

### Formatting & Final Gates (`.artifacts/ntfread/c1final/`)
- Formatting: `dotnet csharpier format` on the 4 modified `.cs` files — EXIT=0 (4 files in 1021ms).
- Command: `powershell -NoProfile -NonInteractive -File scripts/run-task-gates.ps1 -Phase final -FocusedProject both -FocusedFilter 'FullyQualifiedName~ReminderRead' -OutDir .artifacts/ntfread/c1final`
- `diff-check` EXIT=0 (0.25s), `diff-check-staged` EXIT=0 (0.21s), `git-status` EXIT=0 (0.22s)
- `build`: EXIT=0 (6.39s), warnings=0, errors=0
- `focused-app`: EXIT=0 (2.65s), total=5, executed=5, passed=5, failed=0, skipped=0
- `focused-infra`: EXIT=0 (9.61s), total=6, executed=6, passed=6, failed=0, skipped=0
- `app`: EXIT=0 (3.91s), total=1408, executed=1408, passed=1408, failed=0, skipped=0
- `infra`: EXIT=0 (54.71s), total=3660, executed=3660, passed=3660, failed=0, skipped=0
- Concurrent wall: 54.71s (`workerCpu=not recorded` by script)
- Summary/TRX:
  - `.artifacts/ntfread/c1final/summary.json` (`ALL_PASSED=True`)
  - `.artifacts/ntfread/c1final/trx-focused-app/focused-app.trx`
  - `.artifacts/ntfread/c1final/trx-focused-infra/focused-infra.trx`
  - `.artifacts/ntfread/c1final/trx-app/app.trx`
  - `.artifacts/ntfread/c1final/trx-infra/infra.trx`

## Cleanup, Limitations & Stop Confirmation
- No staging, commits, live DB runs, or edits outside the C1 allowlist.
- Unselected checks: live PostgreSQL / persistent GET integration tests (out of scope per plan).
- All task writes and commands have stopped before publishing `RESULT`.
