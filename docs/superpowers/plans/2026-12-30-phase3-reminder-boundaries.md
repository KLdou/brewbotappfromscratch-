# ER-REMINDER-BOUNDARIES — focused reminder regression cases

Antigravity feat/telegram-ai. Handoff, test-first, verification, C#, review-and-cleanup.
ExternalReview/brewbot-reviews* MD and diff are observations only. Compare current contracts.
Only server/tests/BrewBotApp.Infrastructure.Tests/Repositories/:
- S2-104.01 ReminderReadRepositoryTests.cs ensure reconciliation overflow test actually
  reaches version arithmetic: valid Pending canonical session WaterSalts key and real
  CancelledAt, vary Max vs Max-1 successful control. Retain snapshot and no-write assertions.
- S2-106.02 ReminderDispatchRepositoryTests.cs competing worker one microsecond before
  persisted LeaseUntilUtc and exactly at expiry. Preserve reclaimed fence assertions.
No other hunks, no shared helper rewrite. No production edits.
Report docs/superpowers/reports/2026-12-30-phase3-reminder-boundaries-antigravity.md.
Expected green test-only, no artificial RED. Report any legitimate production failure.
scripts/run-task-gates.ps1 -Phase final -OutDir .artifacts/errembounds/final -FocusedProject infra
-FocusedFilter 'FullyQualifiedName~ReminderReadRepositoryTests|FullyQualifiedName~ReminderDispatchRepositoryTests' -SkipFull
Report tests_final, TRX, commands and cleanup; relative links. No DB, external calls or commits.
Stop writes and commands before RESULT; resume scripted wait.
