# External review S2-097.02 — keep uncertain persistence failures visible

ER-REMINDER-CLEANUP, Antigravity file mode. Independent check on 2705b0d:
six unguarded concurrency mappings plus four unique mappings. The review groups
reconciliation, settings, ACK and dispatch (also S2-089.03, 100.02, 107.03).
Send prepare/finalize have the same defect beyond the original four.
EfUnitOfWork attaches cleanup failures to the primary exception. An ordinary
Conflict would hide a failed rollback/dispose. This is not a change in retry policy.

## Scope

Only server/src/BrewBotApp.Infrastructure/Repositories/ files:
ReminderReconciliationRepository.cs, SessionReminderWriteRepository.cs,
ReminderAcknowledgementWriteRepository.cs, ReminderDispatchRepository.cs and
ReminderSendRepository.cs. Only their matching *Tests.cs under
server/tests/BrewBotApp.Infrastructure.Tests/Repositories/ plus the same folder's
ReminderReconciliationRepositoryTestSession.cs, BrewSessionBoilStepTestSession.cs,
ReminderAcknowledgementTestSession.cs and ReminderDispatchRepositoryTestSession.cs
for opt-in failure injection if needed. Report:
docs/superpowers/reports/2026-12-30-phase3-reminder-cleanup-antigravity.md.
No other edits, tracking/occupancy work, public contracts, schema, DB, remote
services or patch application. Follow test-first, verification, csharp, database.

## Acceptance

- At all six concurrency and four unique exception conversions use the existing
  !EfUnitOfWork.HasCleanupFailure(originalException) filter. Preserve unique
  constraint/SQLSTATE checks, unrelated exception behavior and existing cleanup
  in fallback catch/rethrow. Do not wrap, swallow, broaden or retry.
- Exercise actual public paths with repository fakes, real EfUnitOfWork where
  supported. Inject flush failure plus failing rollback or disposal (not a new
  process or database). Assert same original exception and attached cleanup cause
  survive, including send after transport. Test each affected conversion, including
  recognized unique errors, not just one repository. Keep clean typed conflict
  controls, no false success or additional sends. Test hooks inert by default.
- RED: scripts/run-task-gates.ps1 -Phase baseline -OutDir .artifacts/ercleanup/red
  -FocusedProject infra -FocusedFilter 'FullyQualifiedName~Reminder' -SkipFull
  with actual failing assertions, then final same filter -Phase final without
  -SkipFull under .artifacts/ercleanup/final. Record tests_final evidence, report
  limits, no commit. Keep gate artifacts for review.
