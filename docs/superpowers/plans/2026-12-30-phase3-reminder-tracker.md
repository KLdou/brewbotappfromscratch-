# ER-REMINDER-TRACKER — S2-104.02

Antigravity, feat/telegram-ai. Handoff, test-first, architecture, C#, database, verification,
review-and-cleanup. Only server/src/BrewBotApp.Infrastructure/Repositories/ReminderReadRepository.cs,
server/tests/BrewBotApp.Infrastructure.Tests/Repositories/ReminderReadRepositoryTests.cs and
docs/superpowers/reports/2026-12-30-phase3-reminder-tracker-antigravity.md.

Behavioral RED first: attach populated unchanged UserSettingsRow, disable AutoDetectChanges,
edit scalar and request session reminders. Expect pending unsaved changes InvalidOperationException,
SnapshotTracker.BeginCount zero and unchanged disabled flag. Use offline existing doubles.
Then explicitly detect changes when auto detection is disabled immediately before HasChanges.
No other edits, query changes, patch application or DB access. Codex handles integration selection.
Use scripts/run-task-gates.ps1 -FocusedProject infra -FocusedFilter 'FullyQualifiedName~ReminderReadRepositoryTests'
-Phase baseline -OutDir .artifacts/ertracker/red -SkipFull then -Phase final
-OutDir .artifacts/ertracker/final without -SkipFull. Report tests_final, RED and TRX evidence.
Stop all commands and writes before RESULT, no commit, resume scripted file wait.

Prior c2c6146 passed 127 focused, 1945 Application, 3951 Infrastructure and 10 PG after
correcting a duplicate test identity. Removed reviewed p3bind gates; retained p3bindpg evidence.
