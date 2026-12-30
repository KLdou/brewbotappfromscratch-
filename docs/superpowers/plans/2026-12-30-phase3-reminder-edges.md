# ER-REMINDER-EDGES — S2-079.02 / S2-080.01 / S2-107.02

Antigravity, feat/telegram-ai. Apply handoff, architecture, test-first, C#, verification,
review-and-cleanup. Only PlanReminderSchedule, ReminderSchedule, ReminderDispatchMessageBuilder
(.cs under server/src/BrewBotApp.Application/Notifications) and matching *Tests.cs in
server/tests/BrewBotApp.Application.Tests/Notifications, plus
docs/superpowers/reports/2026-12-30-phase3-reminder-edges-antigravity.md.

Keep three small independent edits. No diff application, key formatting refactors, changes
to storage, scheduling policy, public tools or migrations. Verify against 345d91ead17d.

- Enabled plan and session schedules must validate RepeatSeconds in 1..86400 inclusive
  per AccountWriteRepository (same failure path as zero). Preserve disabled precedence
  including session override behavior; no clamping/rewrites. Test 0,1,86400,86401, disabled.
- Only when planned duration absent, emit StepDue from EstimatedEndAt only if normalized
  end >= normalized actual start. Assert before/equal/after and same-microsecond boundary;
  check independent candidate kinds on the selected active step. Preserve explicit duration.
- BoilGravity at designated boil start: change the private Russian label to
  «Измерить плотность в начале кипячения». Pin exact label and timing, preserve other kinds.

Compact behavioral RED tests first, reuse builders. Run scripts/run-task-gates.ps1
-Phase baseline -OutDir .artifacts/erremedges/red -FocusedProject app
-FocusedFilter 'FullyQualifiedName~ReminderScheduleTests|FullyQualifiedName~ReminderDispatchMessageBuilderTests'
-SkipFull; final same focus -Phase final -OutDir .artifacts/erremedges/final without -SkipFull.
No DB or external calls. Report RED for all three, final tests_final evidence, cleanup.
Stop all writes/commands before RESULT; resume file wait.

Previous acceptance a501bcc: 68 focused, 1935 Application and 3892 Infrastructure passed;
reviewed p3lease outputs removed, report retained. No DB execution.
