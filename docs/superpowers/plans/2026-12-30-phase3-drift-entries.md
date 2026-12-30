# ER-DRIFT-ENTRIES — S2-003.02

Previous worker accepted 0bab702 (576 Telegram, 1961 Application, 4369 Infrastructure;
reviewed p3deliver outputs removed). Antigravity feat/telegram-ai; handoff, C#, verification,
test-first, review-and-cleanup. Only server/tests/BrewBotApp.Infrastructure.Tests/Postgres/ReadFixtureSourceDriftTests.cs
(Baseline_generator_refuses_canonical_and_windows_normalized_protected_targets method)
and docs/superpowers/reports/2026-12-30-phase3-drift-entries-antigravity.md.

External review suggests replacing the rejection-only file assertion: verify entire relative
filesystem topology recursively (files and directories, sorted ordinally) for both expected
outcomes. Exactly canonical filename on rejection or canonical + requested names on allowed
non-Windows distinct target. Derive expectations from platform and input, not actual exit.
Preserve exit code, manifest and marker assertions. No other edits. No bulk patch.
Existing behavior test only: no artificial RED. Run scripts/run-task-gates.ps1 -Phase final
-OutDir .artifacts/erdrift/final -FocusedProject infra -FocusedFilter
'FullyQualifiedName~ReadFixtureSourceDriftTests' -SkipFull. No PG, no external calls.
Report platform limitation, evidence, cleanup and tests_final. No commit. Stop commands
and writes before RESULT; resume scripted file wait.
