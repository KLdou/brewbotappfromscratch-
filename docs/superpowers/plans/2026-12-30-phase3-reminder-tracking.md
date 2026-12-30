# S2-110.01 — reminder writers under EF NoTracking

ER-REMINDER-TRACKING / Antigravity file mode, based on e55efa7. Previous
S2-097.02 evidence accepted: 10 assertion failures then 116 focused, 1757 app,
3768 infra passed; reviewed temporary gates removed. Read test-first, verification,
database, csharp, review-and-cleanup and 2026-12-29-ntf-pg.md evidence section.

## Scope

- server/src/BrewBotApp.Infrastructure/Repositories/: only
  ReminderAcknowledgementWriteRepository.cs, ReminderDispatchRepository.cs,
  ReminderReconciliationRepository.cs, ReminderSendRepository.cs,
  SessionReminderWriteRepository.cs and SessionReminderWriteRepository.Projections.cs.
- server/tests/BrewBotApp.Infrastructure.Tests/Repositories/: corresponding
  *RepositoryTests.cs and optional ReminderTrackingTests.cs.
- server/tests/BrewBotApp.Postgres.IntegrationTests/Commands/:
  ReminderWorkerDatabaseTests.cs and ReminderWorkerTestHarness.cs only.
- docs/superpowers/reports/2026-12-30-phase3-reminder-tracking-antigravity.md.
  No schema, DI production changes, packages, writes outside authorized cases,
  tracker-wide changes, commits, external services or patch application.

## Invariant and proof

Use explicit AsTracking at query roots returning rows actually mutated. Include
delivery reclaim as well as ACK, reconcile closures/repeats, send prepare/finalize
and session settings/checkpoint. Preserve owner filters, locks, concurrency checks,
read-only projections and existing tracked instances. Do not attach stale graphs.
Verify actual use sites, including nested query helpers.

1. Add focused offline coverage against EF/Npgsql query shapes for mutable rows,
   including session settings shared load. No live DB for settings. Verify
   tracking semantics with default NoTracking, not just object mutation in fake
   sessions. Check existing TrackAll behavior remains. RED before production
   edits via scripts/run-task-gates.ps1 -OutDir .artifacts/ertracking/red
   -Phase baseline -SkipFull -FocusedProject infra -FocusedFilter 'FullyQualifiedName~Reminder'.
2. Parameterize existing simultaneous-worker/repeat and acknowledgement scenarios
   to also run under NoTracking on worker scopes, retaining default controls.
   Fresh reads prove actual stored versions/statuses; where possible verify
   reservation before transport and no double send. Keep same scenario scope.
   No new independent write scenarios. Obtain behavioral RED with unmodified
   production before fixing. Do not weaken expectations on provider failure.
3. Final offline gates same focus under .artifacts/ertracking/final -Phase final
   without -SkipFull. At end of each relevant step with successful Release build,
   run only the authorized simultaneous/repeat and acknowledgement PG methods
   (FullyQualifiedName~ReminderWorkerDatabaseTests.Simultaneous_workers OR
   FullyQualifiedName~ReminderWorkerDatabaseTests.Acknowledge_one_grouped_member,
   use | in filter). User authorization per 2026-12-29-ntf-commands.md applies
   **only** on disposable owned DBs. Follow ntf-pg.md ownership, cleanup in finally
   and evidence protocol under .artifacts/ertracking/pg-red and pg-final. No
   persistent GET, other scenarios, app or legacy DB. If PG is unavailable
   finish offline evidence and report the exact gap. Record tests_final,
   TRX, logs, per-step exits, cleanup reports and limitations. Stop all commands.
