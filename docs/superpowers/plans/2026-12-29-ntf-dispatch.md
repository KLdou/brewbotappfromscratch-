# P2-NTF-DISPATCH — claim one due group under owner locks
Reconciled with af8c523. Based on 2aa27ee, 2941aab, ReminderRecovery, 2026-12-29-ntf-events,
2026-12-23-phase2-usage-and-reminders, product clarifications lines 320-325, 420-437.
AGENTS/GEMINI + handoff, test-first, architecture, csharp, database, verification,
review-and-cleanup. Background worker port only, no tool or client API.
Codex owns .artifacts/ntf-send-next.md, acceptance and downstream integration.

## Allowlist for Antigravity
New server/src/BrewBotApp.Application/Notifications/*ReminderDispatch*.cs,
server/src/BrewBotApp.Infrastructure/Repositories/ReminderDispatch*.cs,
server/src/BrewBotApp.Infrastructure/DependencyInjection.cs (scoped DI only),
new server/tests/BrewBotApp.Application.Tests/Notifications/ReminderDispatch*.cs,
server/tests/BrewBotApp.Infrastructure.Tests/Repositories/ReminderDispatch*.cs,
docs/superpowers/reports/2026-12-29-ntf-dispatch-antigravity.md. No schema,
transport, actual I/O, account, settings, plan, session, step or stock writes.

## Contract
1. Trusted one-scope TryClaimAsync(ReminderReconciliationScope, workerId,
   leaseDuration, cancellationToken). Reject empty IDs/nonpositive or overflowing
   leases. Typed result: claimed (scope, delivery ID, lease owner/expiry and
   long version fencing token), none, unavailable recipient, conflict, invalid
   data or missing scope. No user-supplied message/identity, no PII in errors.
2. Use accepted ReminderReconciliationRepository internal core under canonical
   owner locks, trusted TimeProvider UTC microseconds after locks. One clean
   transaction: reconcile, select due, claim together, commit flush once.
   No nested transaction, no explicit SaveChanges, no clean rollback after
   faults. Persist schedule/retirements even if no claim. No-op clean rollback.
   Take proper account of locally staged inserts and cancelled deliveries not
   yet reflected by SQL. EF increments versions once; no stale tracked reuse.
3. Resolve active AppUser and matching active Telegram UserIdentity with usable
   private chat; allowlist by exact numeric ExternalUserId and Allowed, never
   ChangedByUserId. Absent/invalid/archived/denied: no claim. Reusable internal
   projection for next sender to recheck. No Telegram/network here.
4. ReminderRecovery.GroupDue on all effective due members of this scope only.
   One ordered CatchUp summary when late or multiple, Single when one on time.
   Stable invariant Russian message with actual actions, scope identifier,
   per-item lateness and prompt for actual progress; overdue plan asks to
   reschedule/cancel only. No auto-completion, dosage or fabricated facts.
   Persist ordered NotificationDeliveryItem rows (zero-based position).
5. Owner lock serializes workers. Never overlap an active InFlight lease or
   bypass Retry.NotBefore. Reclaim expired/eligible work with same delivery ID,
   DeliveryKey, membership and body; fence via new version even if worker ID
   reused. New members can wait for active group; avoid starvation. Never reuse
   cancelled envelope or deliver terminal/foreign items. One attempt per claim,
   no Sent yet. New group gets unique stable logical key (persisted opaque ID
   acceptable under lock); repeats after successful send are distinct. Detect
   malformed cross-scope work, no partial claim. Owner-filtered, bounded query
   count, no unbounded client-side table loads. Next sender will revalidate.
6. Real behavioral RED before implementation, then GREEN: clock, ordering,
   recipient guards, summary, late plan, disabled/terminal, inserts and staged
   cancellations, second claimant, lease expiry and retry, rollback/conflict,
   DI + Npgsql translation. Use real EfUnitOfWork with offline session for
   transaction semantics. No claims of live concurrency. scripts/run-task-gates.ps1
   -Phase red -FocusedProject both -FocusedFilter 'FullyQualifiedName~ReminderDispatch'
   -OutDir .artifacts/ntfdispatch/red -SkipFull; final same focus -Phase final
   -OutDir .artifacts/ntfdispatch/final without -SkipFull. Keep TRX, exits and
   timings, report limits and complete stop. No DB, staging, commit. Respect STOP.

## Shared reconciliation safety
Also allow server/src/BrewBotApp.Infrastructure/Repositories/ReminderReconciliationRepository.cs
for minimal worker error handling. In its shared core separate existing
ReminderStore.LoadReconciliationInputAsync from pure ReminderReconciliation.Reconcile;
translate only pure ArgumentException and OverflowException into InvalidData Notifications,
not storage/cancellation errors. No writes on invalid data. Include real failing worker
regression in ReminderDispatch tests (e.g. stale cancellation at long.MaxValue).
Treat overflow of attempts/version as invalid; never reuse a lease for another identity.

## C1 — recipient and reclaim boundaries
Same allowlist; docs/superpowers/reports/2026-12-29-ntf-dispatch-c1-antigravity.md.
- A positive chat alone could point at another person. In absence of independent
  binding proof require private destination equals exact allowed numeric ExternalUserId.
  Test mismatched positive chat, denied/archived and invalid external id; no claim.
- A lease of 1–9 ticks truncates to now. Reject sub-microsecond lease before
  opening transaction, verify 10 ticks reaches next microsecond.
- Reclaim currently checks member status but not effective due membership: a
  mixed envelope can include a Sent not due yet or unrelated Custom. Never issue
  a claim including any member outside dueIds. Reject malformed duplicate IDs,
  noncontiguous positions, or overlapping candidate envelopes for same member
  (duplicate send hazard), no partial writes. Include realistic multi-member
  session claim test, re-claim at expiry and staged cancellation keeping
  another due member eligible. Reuse real EfUnitOfWork offline session; note
  limitations of list tracking. Tests for malformed membership before mutation.
- Behavioral infra RED FIRST -FocusedProject infra .artifacts/ntfdispatch/c1red,
  then original full final gates both projects .artifacts/ntfdispatch/c1final.
