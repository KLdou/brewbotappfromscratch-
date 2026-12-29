# P2-NTF-EVENTS — explicit brew checkpoints and plan overdue times
Codex approval: extend only the pure calculation from NTF-SCHEDULE.
## User decisions 2026-12-29 (authoritative)
- С началом варки всегда проверить добавление солей в воду, независимо от
  запланированных добавок. Не советовать дозировку.
- В начале кипячения проверить плотность. После окончания охлаждения чиллером
  или перелива в ферментер проверить плотность ещё раз: пользователь явно
  выбирает один шаг, не два отдельных напоминания.
- Йодная проба за 10 минут до начала паузы мешаута 78 °C. Шаг мешаута явно
  выбирает пользователь. Не угадывать назначения по именам или температуре.
- Просроченный неначатый план: для точного времени — по наступлении срока,
  для даты — со следующего местного дня. Предложить перенос или отмену;
  резервы не меняются. Проверку pH через 15 минут от засыпи сохранить.

## Ownership
Gemini alone edits server/src/BrewBotApp.Application/Notifications/ReminderSchedule.cs
and optional PlanReminderSchedule.cs, server/tests/BrewBotApp.Application.Tests/Notifications/
ReminderScheduleTests.cs and new ReminderCheckpointTests.cs, PlanReminderScheduleTests.cs,
docs/superpowers/reports/2026-12-29-ntf-events-antigravity.md. Codex owns
.artifacts/ntf-schema-next.md. No DB/config, tools, commands, packages or other files.
Read AGENTS/GEMINI, handoff/test-first/architecture/csharp/verification/review-and-cleanup.

## Scenarios
- Extend SessionInput with required actual session StartedAt and nullable BoilStepId
  (existing designation), GravityCheckStepId and MashOutStepId. Candidate session
  and step IDs nullable for plan/session events, delay and basis nullable. Keep stable
  keys per owner-scoped kind + object + step where applicable; no time in logical key.
  All enabled active sessions yield WaterSalts at actual UTC StartedAt even with no
  steps. BoilGravity at selected active/completed boil actual start, FinalWortGravity
  at selected completed gravity-check actual end. No fabricated timestamps. IodineTest
  at explicitly selected pending mash-out EstimatedStartAt minus 600 s, even across
  midnight. No negative delay stored. Recompute on corrections with stable key; no
  iodine prompt after mash-out actually started. Omit unavailable/overflow instants.
  Empty selected IDs invalid. Unknown selection, skipped, cancelled, wrong steps
  produce no such checkpoint. Validate independent prompts when events coincide.
  No generic pending-step prompts. Preserve StepDue/Example D and MashPh behavior.
  Adjust existing counts/assertions only to include WaterSalts; retain all guarantees.
- PlanReminderSchedule.ForPlan or ReminderSchedule.ForPlan: deterministic candidate
  PlanOverdue for owned unarchived Planned, unstarted only (not Draft, frozen,
  started or cancelled), global enabled. Instant uses ScheduledAt UTC; Date uses
  ScheduledOn and recorded ScheduleTimeZone, first valid instant of next local day
  (not +24h; earliest UTC if ambiguous). No guessing missing/invalid zone, unknown
  precision, missing date/instant or overflow. Ensure no fake session or step. Use
  input repeat and UTC microsecond precision. Tests: Minsk midnight 21:00Z prior day,
  DST offset change, exact deadline with ReminderRecovery.GroupDue, reschedule
  changes due and keeps key. This is pure calculation, not notification sending.
- RED before implementing via behavioral assertions (not NotImplementedException);
  powershell -NoProfile -NonInteractive -File scripts/run-task-gates.ps1 -Phase red
  -OutDir .artifacts/ntfevents/<fresh> -SkipFull -FocusedProject app
  -FocusedFilter 'FullyQualifiedName~Notifications'. Final -Phase final without
  -SkipFull, both full offline suites. Capture evidence, report cleanup. Respect STOP.
  No stage/commit; stop all commands and writes before RESULT.

Reconciled with 4129a6d and user answers. No dosage, no guesses about names. Always schedule the salts check at session start when reminders are enabled.
