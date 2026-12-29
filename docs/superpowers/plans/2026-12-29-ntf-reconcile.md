# P2-NTF-RECONCILE — deterministic generation and repeat decisions
Codex scope: pure Application algorithm feeding the owner-locked repository, read
projection and delivery worker to follow. See 41706e7 schedules, 8aee7db schema,
2026-12-23-phase2-usage-and-reminders, user decisions in ntf-events. Read AGENTS,
GEMINI, handoff/test-first/architecture/csharp/verification/review-and-cleanup.
Only server/src/BrewBotApp.Application/Notifications/ReminderReconciliation*.cs
and server/tests/BrewBotApp.Application.Tests/Notifications/ReminderReconciliation*Tests.cs
(new files), docs/superpowers/reports/2026-12-29-ntf-reconcile-antigravity.md.
Codex owns .artifacts/ntf-store-next.md and acceptance.

## Required semantics
- Pure, deterministic, typed decisions for one owner + plan + optional session scope.
  Take complete desired ReminderSchedule.Candidate list from ForSession or ForPlan,
  existing scoped managed Notification snapshots (including history or latest + active),
  and normalized now. Existing may have null repeat (no repeat), statuses per mapping.
  Model last successful send instant from delivery records for Sent, not creation or
  last edit time. Explicitly leave Custom untouched. No new IDs, I/O, ambient clock,
  facts, reserve changes or duplication of schedule calculation. No schema change.
- Output sorted minimal actions suitable for atomic application: close stale active
  Pending/Sent/Failed by ID and expected version, supersede on changed timing or
  role replacement, cancel when no longer scheduled/eligible; invalidate unsent
  deliveries of closed IDs in later store. Insert Pending per new key at generation 1
  or checked max+1 for retired/replaced history (even A->B->A). Same snapshot after
  applying decisions is idempotent. Never reopen closed history in place.
- Same logical key and kind, target IDs, planned instant, actual basis and delay
  preserve active generation, status, ID and acknowledgement. Acknowledged latest
  identical occurrence stays silent through disable/re-enable; changed schedule
  may produce a new generation. Never modify acknowledged history. Repeat setting
  alone updates active repeat in place, not a new occurrence; no stale repeat.
- Also expose deterministic next due for effective items: Pending at planned UTC;
  Sent only after last successful send + repeat, never before planned; no due for
  acknowledged/retired, Failed (transport retry separate), missing proof on Sent
  or no-repeat Sent. Include newly scheduled items via logical key + generation
  until assigned IDs. No catch-up loop, return one occurrence even far overdue.
  Distinguish future from due (inclusive boundary). Preserve microsecond precision.
- Protect ownership and target consistency; reject duplicate desired keys, mixed
  scopes, impossible duplicate generations or active histories, invalid status,
  missing IDs, invalid delay/repeat, clock arithmetic or version/generation overflow
  without partial writes. Use deterministic ordering independent of input order.
  Exercise real schedule outputs incl pH correction, one explicit gravity step
  replaced, iodine, plan->started, step completion, terminal session, toggle,
  repeats and ack independence; prove no churn, history preservation and failures.
- Behavioral RED first. scripts/run-task-gates.ps1 -Phase red -FocusedProject app
  -FocusedFilter 'FullyQualifiedName~ReminderReconciliation' -SkipFull
  -OutDir .artifacts/ntfreconcile/red. Final fresh .artifacts/ntfreconcile/final
  same focus -Phase final without -SkipFull. Record full evidence, offline only.
  No live writes, no git stage/commit. Honor STOP. Stop all writes before RESULT.

Reconciled with 69b5671. Commands only select steps and toggle the session.
Do not mutate them. Validate Candidate shapes against accepted schedule output
and NotificationConfiguration. Use separate plan and session scopes; avoid
retiring a different session or unrelated plan. Preserve historical A -> B -> A.

## C1 - persisted version width and occurrence semantics
Codex review 1115. Prior green suite missed the following. Same three existing
source/test files only plus docs/superpowers/reports/2026-12-29-ntf-reconcile-c1-antigravity.md.
- NotificationRow.ConcurrencyVersion is long. Use long throughout snapshots,
  actions and guards. int.MaxValue and higher valid versions must succeed and
  roundtrip; long.MaxValue fails before required increment. Generation remains int.
- Original plan requires Superseded for role replacement. At line 150 missing
  old key always cancels. When another target of same single-step role is
  desired (MashPh, BoilGravity, FinalWortGravity, IodineTest), supersede the
  old one. Without replacement cancel. StepDue is independent per step. Correct
  test line 439 per contract, prove distinct cases, reject multiple desired
  targets of one singleton role. Do not supersede unrelated StepDue.
- Null persisted repeat means no repeat for that occurrence. Lines 183-196
  currently manufacture a repeat for Sent with successful delivery + null
  interval; preserve null, no due or update. Keep positive interval changes.
- Validate managed keys match kind and actual target IDs for existing and
  desired per schedule formats (not arbitrary nonblank text). Preserve Custom.
- Run behavioral RED on current code before widening types (valid int.MaxValue
  regression suffices; add long cases after), then same final gates with
  fresh .artifacts/ntfreconcile/c1red and c1final. No staging, live DB or
  unrelated changes. Respect STOP, report evidence and stop before RESULT.
