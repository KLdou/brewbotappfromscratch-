# P2-NTF-SCHEDULE — deterministic brew reminders and recovery grouping
Codex design for the first NTF slice. Authority: roadmap:84-110, decisions
2026-12-23-phase2-usage-and-reminders:57+, product-clarifications:320,426,
requirements sections 42–43 and Example D. Reuse BrewSessionStepScheduler.StepScheduleNode
as the trusted projection of one owned session (pending estimates already recalculated).
This is an Application calculation, not a new tool/command, worker or delivery guarantee.
Read AGENTS/GEMINI, handoff, test-first, architecture, csharp, verification, review-and-cleanup.
Only Gemini edits new server/src/BrewBotApp.Application/Notifications/{ReminderSchedule,ReminderRecovery}.cs
(nested immutable input/output records like BrewSessionStepScheduler), new
server/tests/BrewBotApp.Application.Tests/Notifications/{ReminderScheduleTests,ReminderRecoveryTests}.cs,
docs/superpowers/reports/2026-12-29-ntf-schedule-antigravity.md. Codex owns disjoint
.artifacts/ntf-schema-next.md. No editing existing contracts, config, DI, DB, other files.

## Contract and independent examples
- Pure public static ReminderSchedule.ForSession with typed input (owner, plan and
  session IDs, status, archived, global/session enables, positive repeat seconds,
  optional explicitly selected mash-in step ID, steps). Return stable ordered typed
  candidates (owner, plan, session, step, kind, logical key, UTC planned instant,
  optional actual basis, delay and repeat seconds). Distinct stable culture-independent
  keys by kind + session + step, not by mutable time. Consistent tie break by logical
  key ordinal. No local clock, mutable global state, EF references or durable mutation.
- Disabled either way, archived, completed/cancelled or unknown session: empty.
  Active session states Brewing/Fermenting/Packaging. Skip cancelled/skipped steps.
  Reject duplicate step IDs, empty required identities and invalid repeat for enabled
  inputs as caller errors. Never create phantom events from an absent selection.
- MashPh only on selected step with actual start (Active or Completed, since completing
  grain addition does not cancel the pH check), UTC actual + 900 s. No estimates,
  names or session start substitutes. With 09:59+03 actual expect 07:14Z. Correcting
  by +2 min shifts due by exactly 2 min with same key. Independently keep a StepDue
  if applicable. Missing/overflow time gives no invented event. Reuse safe arithmetic.
- Active StepDue at actual start + planned duration when known (not stale estimate);
  use estimated end only when duration unavailable. No active timer without actual
  start. No StepDue for actual ended/closed steps. Test Example D with heating 5 min
  then actual target reached one minute earlier, subsequent active 20 min rest ends
  19 min after report. Input facts unchanged. Zero and overflow are distinct.
- Pure ReminderRecovery.GroupDue(now, items) takes authoritative already-eligible
  notifications (owner, plan, nullable session, notification id, due instant). Include
  exactly due, exclude future. Group per owner AND session or standalone plan (never
  merge a session and its plan); include all due ids with exact lateness, in stable
  due + id order. Identical duplicates collapse; conflicting same owner/id rejected.
  Stable deterministic group order. Exercise shuffled input, multiple owners, two
  sessions and a standalone plan, equality at deadline, offsets and zero items.
  No auto-completion, no reservations, no transport, retries or acknowledgement here.
  Two-worker atomicity belongs in the later persistence slice, not an in-memory lock.

## Evidence
RED scaffold then behavioral RED and GREEN via scripts/run-task-gates.ps1
-OutDir .artifacts/ntfschedule/<fresh> -FocusedProject app
-FocusedFilter 'FullyQualifiedName~Notifications' (RED -Phase red -SkipFull,
final -Phase final incl build and both offline suites). No DB read or schema change.
Capture commands, timings, exits, TRX counters and clean-up per verification. Never
stage/commit; stop writes/commands before RESULT.

Reconciled with 3d87c31. Only active timers, explicit mash pH and grouping in this slice. Pending start prompts and plan overdue cutoff are separate decisions; defer them. No measurement inference, durable writes or new packages.
