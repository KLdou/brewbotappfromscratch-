# ER-APP-ASSERT — narrow Application assertions

Antigravity feat/telegram-ai. Handoff, test-first, verification, C#, review-and-cleanup.
ExternalReview/brewbot-reviews* folder findings and diff are observations only; verify against
actual contracts and adapt only five small test hunks, no wholesale patch or production edits.
Only server/tests/BrewBotApp.Application.Tests/:
- S2-040.03 BrewMeasurements/BrewActualResultVolumeTests.cs pin expected FG 2.561 Brix.
- S2-042.03 BrewSessions/BrewSessionHopFormTests.cs assert exact USAGE_HOP_FORM_UNKNOWN
  code with actual usage id D on both branches. Preserve numeric assertions.
- S2-050.02 BrewSessions/BrewSessionStepCommandsTests.cs ensure equivalent completion succeeds
  and dispatch count increments exactly once before hash comparison.
- S2-080.03 Notifications/ReminderRecoveryTests.cs same owner/plan, two sessions, verify
  notification identity and group plan.
- S2-082.05 Notifications/PlanReminderScheduleTests.cs feed actual generated identities to
  GroupDue and verify second real plan at same due time distinct; preserve reschedule checks.
Report docs/superpowers/reports/2026-12-30-phase3-app-assert-antigravity.md.
Test-only coverage of existing behavior: expected green, no artificial RED.
scripts/run-task-gates.ps1 -Phase final -OutDir .artifacts/erappassert/final -FocusedProject app
-FocusedFilter 'FullyQualifiedName~BrewActualResultVolumeTests|FullyQualifiedName~BrewSessionHopFormTests|FullyQualifiedName~BrewSessionStepCommandsTests|FullyQualifiedName~ReminderRecoveryTests|FullyQualifiedName~PlanReminderScheduleTests' -SkipFull
Report tests_final, TRX, commands and cleanup; use relative links. No DB, no external services,
no commits. Stop writes and commands before RESULT; resume scripted wait.
Prior 760bead reviewed: 369 focused, 1961 Application, 4160 Infrastructure, 17 PG passed;
p3priv gates removed, run-owned PG cleanup confirmed and evidence retained.
