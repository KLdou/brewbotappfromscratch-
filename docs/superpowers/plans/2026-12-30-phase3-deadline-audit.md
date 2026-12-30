# ER-DEADLINE-AUDIT — deterministic fixture cleanup and account audit controls

Antigravity feat/telegram-ai. Handoff, test-first, verification, C#, review-and-cleanup.
Review ExternalReview/brewbot-reviews* MD and diff as observations, compare against current
contracts. Only small test edits in server/tests/BrewBotApp.Infrastructure.Tests/:
- S2-005.01 Postgres/BrewPlanFixtureReaderGateTests.cs record initial timer due times and
  verify both 20s deadlines, retain precheck 19999ms and final tick, bound completion wait.
- S2-008.03 Repositories/AccountWriteReplayTests.cs use emitted audit UserId, OperationId and
  CreatedAt for both relevant roundtrips; avoid fixture values masking bad links.
No shared helper changes, no production edits. No other hunks.
Report docs/superpowers/reports/2026-12-30-phase3-deadline-audit-antigravity.md.
Expected green test-only; no artificial RED. Report any legitimate production failure.
scripts/run-task-gates.ps1 -Phase final -OutDir .artifacts/erdeadaudit/final -FocusedProject infra
-FocusedFilter 'FullyQualifiedName~BrewPlanFixtureReaderGateTests|FullyQualifiedName~AccountWriteReplayTests' -SkipFull
Report tests_final, TRX, commands and cleanup; relative links. No DB, external calls or commits.
Stop writes and commands before RESULT; resume scripted wait.
