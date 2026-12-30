# P3-INBOX-LEASE — quarantine claim and owner binding

Antigravity on feat/telegram-ai. Apply handoff, database, architecture, test-first, C#,
verification and review-and-cleanup. Only new TelegramInboxLease*.cs under
server/src/BrewBotApp.Infrastructure/Repositories and
server/tests/BrewBotApp.Infrastructure.Tests/Repositories plus
docs/superpowers/reports/2026-12-30-phase3-inbox-lease-antigravity.md.

Internal infrastructure helper for the existing TelegramInboxRow (schema 07, spec §68,
delivery-recovery plan). Not a public command or queue. Provide small deterministic row
transitions to be used inside a later short transaction with EF concurrency token. No DB
I/O, fake persistent store, DI, raw body processing, TTL policy, schema, public tools or delivery.

- TryClaim: only clean Received or expired Claimed (deadline inclusive) with valid lease
  fields for that state; fresh nonempty token distinct from old. Accept UTC now and deadline
  supplied by host; compare at PostgreSQL microsecond precision and reject nonpositive windows
  or moving before UpdatedAt. Increment Attempts and ConcurrencyVersion exactly once, set
  Claimed/owner/until/updated. Preserve sender, payload, delivery IDs and prior verified owner.
  Return a small immutable fence with inbox ID, token, current version and expiry, not a row.
- TryBind: validate a live matching fence, sender equality against the original positive
  TelegramUserId and fresh TelegramIdentityLink (nonempty IDs) from resolver. Never replace
  an existing different VerifiedUserId on takeover. Set owner, bump version and updated
  timestamp, return refreshed fence. Do not derive authority from ChatId or payload.
- TryReject for denied access: only with live matching fence. Clear lease and set Rejected,
  fixed non-sensitive reason, version and timestamp; never copy arbitrary exception text.
  No Processed transition until durable result storage is designed.
- Refuse stale, mismatched, expired, malformed or overflowing transitions without any partial
  mutation. Reserve version headroom for binding and finalization at claim, and finalization
  at bind. No claim of atomicity outside a real transaction.

First behavioral RED (successful claim assertion against refusing stub). Compact table tests
for receipt, takeover and stale worker, owner mismatch, legitimate rebind to same owner,
revocation, exact expiry, submicrosecond windows, overflow, terminal statuses, unchanged rows
on failure. Run scripts/run-task-gates.ps1 -Phase baseline -OutDir .artifacts/p3lease/red
-FocusedProject infra -FocusedFilter 'FullyQualifiedName~TelegramInboxLease' -SkipFull;
then same focus -Phase final -OutDir .artifacts/p3lease/final without -SkipFull.
No DB/external calls. Record RED and tests_final evidence. Stop all writes/commands before
RESULT; resume scripted file wait.

Prior acceptance be63592: 45 focused, 1935 Application, 3824 Infrastructure passed;
removed reviewed p3tgr artifacts, kept report.
