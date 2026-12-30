# P3-BREW-DAY-READS-C1 — Antigravity Report (Correction 1)

- **Task ID:** `P3-BREW-DAY-READS-C1` (correction round 1)
- **Branch:** `feat/telegram-ai`
- **Plan:** `docs/superpowers/plans/2026-12-30-phase3-brew-day-reads.md` (Correction 1)
- **tests_final:** `true`

## Changed files

- `server/src/BrewBotApp.Application/Communication/BrewDay/BrewDayReadHandler.cs`
- `server/tests/BrewBotApp.Application.Tests/Communication/BrewDay/BrewDayReadTests.cs`
- `docs/superpowers/reports/2026-12-30-phase3-brew-day-reads-c1-antigravity.md` (this report)

First-round evidence (`.artifacts/p3brewreads/` and `2026-12-30-phase3-brew-day-reads-antigravity.md`) was not modified. No edits outside the BrewDay scope, no commits, no DB or network calls.

## Summary of changes

- Added behavioral RED tests in `BrewDayReadTests` before editing production code, then updated `BrewDayReadHandler` to reject impossible query responses as `BrewDayReadOutcome.InvalidQueryResponse` with null payload:
  - `/status`: `CompletedStepCount > TotalStepCount`.
  - `/timers`: `Items.Count > Limit`; nonempty rows past `TotalCount` using overflow-safe `long` arithmetic (`(long)page.Offset + page.Items.Count > page.TotalCount`); and empty rows when `Offset < TotalCount`.
- Preserved valid empty `Offset >= TotalCount` (including `Offset == TotalCount` and `Offset > TotalCount`), virtual items (`NotificationId == null`), and valid partial pages.
- Added `Timers_ActualReminderReadProjection_PreservesOrderVirtualItemsPartialPagesAndEmptyTail` exercising `ReminderReadProjection.Project` directly across page 1 (mixed persisted + virtual), page 2 (virtual tail), `offset == total`, and `offset > total`.

## Verification and evidence

Environment: 16 logical CPUs, `Release`, `RunConfiguration.MaxCpuCount=0`, `xUnit.MaxParallelThreads=0`.

### Behavioral RED (before editing production code)

Command:
`powershell -NoProfile -NonInteractive -File scripts/run-task-gates.ps1 -OutDir .artifacts/p3brewreadsc1/red3 -Phase baseline -SkipFull -FocusedProject app -FocusedFilter 'FullyQualifiedName~BrewDayReadTests'`

- `diff-check` / `diff-check-staged` / `git-status`: PASS, elapsed 0.24s / 0.21s / 0.22s, exit 0
- `build`: PASS (0 warnings, 0 errors), elapsed 11.84s, exit 0
- `focused` (`BrewDayReadTests`): FAIL (behavioral RED), 61 passed / 8 failed / 0 skipped (69 executed), elapsed 3.06s, exit 1 — all 8 failures were `Expected: InvalidQueryResponse, Actual: Status|Timers` across `completed > total`, `page > limit`, 4 nonempty-past-total/overflow cases, and 2 empty-with-`offset < total` cases.
- Evidence: `.artifacts/p3brewreadsc1/red3/summary.json`, `.artifacts/p3brewreadsc1/red3/focused.log`, `.artifacts/p3brewreadsc1/red3/trx-focused/focused.trx` (earlier setup-fix attempts retained under `red/` and `red2/`).

### Final GREEN (unchanged final inputs)

Command:
`powershell -NoProfile -NonInteractive -File scripts/run-task-gates.ps1 -OutDir .artifacts/p3brewreadsc1/final -Phase final -FocusedProject app -FocusedFilter 'FullyQualifiedName~BrewDayReadTests'`

- `diff-check` / `diff-check-staged` / `git-status`: PASS, elapsed 0.24s / 0.22s / 0.22s, exit 0
- `build`: PASS (0 warnings, 0 errors), elapsed 10.94s, exit 0
- `focused` (`BrewDayReadTests`): PASS, 69 passed / 0 failed / 0 skipped (69 executed), elapsed 3.26s, exit 0
- `app` (`BrewBotApp.Application.Tests`): PASS, 1757 passed / 0 failed / 0 skipped (1757 executed), elapsed 4.53s, exit 0
- `infra` (`BrewBotApp.Infrastructure.Tests`): PASS, 3753 passed / 0 failed / 0 skipped (3753 executed), elapsed 68.42s, exit 0 (concurrent wall 68.41s)
- Evidence: `.artifacts/p3brewreadsc1/final/summary.json`, `env.txt`, `git-status.txt`, `build.log`, `focused.log`, `app.log`, `infra.log`, `trx-focused/focused.trx`, `trx-app/app.trx`, `trx-infra/infra.trx`.

## Cleanup, limitations, and stop confirmation

- **Cleanup:** No temporary files or test DBs created outside `.artifacts/p3brewreadsc1/`.
- **Pending/unselected checks:** No live DB / integration suites selected (no DB read path changed); CSharpier formatting runs at pre-commit.
- **Stop confirmation:** All task file writes and verification commands stopped before publishing `RESULT`.
