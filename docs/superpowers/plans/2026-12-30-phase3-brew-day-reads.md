# Phase 3 — deterministic brew-day reads without a model

P3-BREW-DAY-READS, Antigravity file mode. Roadmap §3 operational safeguards.
The inventory pilot ended at 6d113ca (8 cases, 56 focused passed, temporary
gates reviewed and removed). This is a separate provider-independent read path.
The December 25 drafts are not decisions. Implement the **already targeted**
session operation only: selection/default scope across sessions, argument syntax,
buttons, profile formatting, persistence and real transport are separate.

## Ownership and contract

Only add files under server/src/BrewBotApp.Application/Communication/BrewDay/
and server/tests/BrewBotApp.Application.Tests/Communication/BrewDay/ and write
docs/superpowers/reports/2026-12-30-phase3-brew-day-reads-antigravity.md.
No edits to existing inventory code or contracts, DI, EF, config or packages.
Follow architecture, test-first, csharp and verification rules.

- BrewDayReadHandler.HandleAsync(InventoryVerifiedTurnEnvelope envelope,
  BrewDayReadTarget? target, CancellationToken cancellationToken = default)
  returns Task<BrewDayReadResult>. Use the existing verified envelope, not
  model-supplied arguments. Target binds the trusted owner, full conversation
  scope and session ID. Return typed outcome and correlation ID on every branch.
  Accept exact trimmed /status and /timers (ordinal case insensitive); leave
  other input unhandled. Never fall through to a model, write, send or log text.
- Require nonempty correlation and IApplicationActorContext.UserId, active allowed
  matching resolved user and a text message. Read-only actor works. Missing target
  needs selection, never auto-select. Reject empty IDs, missing/blank scope keys,
  wrong owner or bot/chat/thread (ordinal). No query on rejected inputs.
- /status → IBrewSessionProgressQueries.GetSessionProgressAsync, no archives.
  Project typed session ID, status, completed/total and current/next step IDs,
  names, status, remaining and overdue as supplied. No notes or free-form descriptions.
- /timers → ISessionReminderReadQueries.GetSessionRemindersAsync, one bounded
  page with default limit, trusted nonnegative offset (zero by default). Preserve
  AsOfUtc, count, offset, limit, order and distinguish partial from empty; map
  kind, step, status, planned vs next due, IsDue as returned. Virtual reminders
  without notification ID still count. No synthetic timestamps or ack.
- Never return another session's data. Preserve query failure kind without raw
  error detail, no success on error. Forward cancellation. No raw result DTO
  with notes or actor data in output. Use typed outputs, not Telegram markup.

## Acceptance

Recording fakes assert exact command routing, query IDs/options, cancellation,
access denials including mismatched scopes, missing target, malformed command,
read-only success, projection fields, empty and paged reminders including virtual
rows, query failures and unexpected response IDs. No live DB, paid API or network.
Use behavioral RED in BrewDayReadTests, then green. Run
scripts/run-task-gates.ps1 -OutDir .artifacts/p3brewreads/red -Phase baseline
-SkipFull -FocusedProject app -FocusedFilter 'FullyQualifiedName~BrewDayReadTests'
then same focus with -Phase final -OutDir .artifacts/p3brewreads/final without
-SkipFull. Provide tests_final evidence per verification.md; leave logs for review.

## Correction 1

First RED was a throwing scaffold, not behavioral evidence. Add real failing
assertions on the current code BEFORE editing production. Reject impossible query
responses as InvalidQueryResponse with no payload: completed > total; a reminder
page larger than its limit; nonempty rows past total (use overflow-safe arithmetic);
and no rows when offset < total (HasMore would never advance). Keep valid empty
offset >= total, virtual items, and valid partial pages. Verify actual query projection
in ReminderReadProjection. Keep scope; same gates under p3brewreadsc1, separate
report; do not change first evidence. No other work.