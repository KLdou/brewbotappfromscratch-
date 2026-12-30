# P3-DELIVERY-STORE — deliver the staged answer under a second live fence

Base 202bc61. Extends [delivery](2026-12-30-phase3-telegram-deliver.md) and
[staging](2026-12-31-phase3-staging-store.md). AGENTS/GEMINI handoff, architecture,
test-first, database, C#, verification and cleanup. Antigravity feat/telegram-ai only:
server/src/BrewBotApp.Infrastructure/Repositories/{TelegramReplyDelivery*,TelegramReplySource*}.cs,
server/src/BrewBotApp.Infrastructure/Telegram/TelegramSlashServiceCollectionExtensions.cs,
server/tests/BrewBotApp.Infrastructure.Tests/Telegram/TelegramReplyDeliveryStore*Tests.cs,
server/tests/BrewBotApp.Infrastructure.Tests/Telegram/TelegramSlashReplyStagingStoreTests.cs
(only update old no-delivery-store assertion for opt-in scopes, not sender or worker),
server/tests/BrewBotApp.Postgres.IntegrationTests/Commands/TelegramReplyDeliveryStore*.cs,
docs/superpowers/reports/2026-12-31-phase3-delivery-store-antigravity.md.
Codex reserves .artifacts/p3-dispatch.md for next-plan prep.
Keep compact. Reuse the staging test setup via extracted internal helpers in
Commands/TelegramReplyDeliveryStore*.cs if needed (can move common setup only from
Commands/TelegramSlashReplyStagingDatabaseTests.cs). No new platform abstractions.
No migration, scheduler, external calls, actual sender activation, GET or commits.

- [ ] Implement ITelegramReplyDeliveryStore, TryAddScoped via opt-in AddTelegramSlashReads
  only. Respect worker's separate operation scopes. Verify DI lifetime, override and absence
  from defaults; compose real worker + store with fake sender only. No DB locks or UoW
  across transport. Reject dirty contexts. Honor cancellation and rollback on all refusals.
- [ ] Resolve only by exact bot + original User MessageId through durable ownership and
  source Processed inbox. Never by route supplied separately or duplicate UpdateId.
  Take short PostgreSQL locks in consistent order with staging (inbox, user, identity,
  allowance, conversation, message, outbox; skip unneeded locks). Avoid taking outbox
  before inbox. No second inbox lock. Revalidate after waiting,
  including ownership, UTC time and exact current fence (token/version/id/deadline).
  Use existing TelegramReplyDeliveryTransitions for claim/reclaim, release, suppress and
  sent; write once per version (beware EF stamping), preserve unrelated fields.
  Fresh random token; lease duration checked, UTC microseconds, overflow fail closed.
  Commit via TryCommitBeforeAsync before applicable deadline including claim; no returning
  a lease after expiry. Invalid/stale/expired input => no change, no text.
- [ ] ReadForSend: recheck original verified private payload, sender=chat, owner,
  exact User message, bot and conversation, active Telegram link to same user and
  current allowlist, matching outbox, coherent Claimed row and live fence. Use shared
  validation where applicable. Reuse TelegramReplySourceValidation where possible; avoid
  divergent copies of outbox state logic. Ready only for immutable exact verified snapshot including
  valid plain text. Unavailable without body for any stale, missing, ambiguous, corrupt
  or transient result. AccessLost without body only for proven permanent denial such as
  explicit revoked allowance or definitive reassignment after verifying the source.
  Do not equate a null resolver result alone with permanent denial. No sensitive logs.
- [ ] Suppress only under same live fence on confirmed denial (recheck). Sent is an
  acknowledgement of an actual send, not a new disclosure: don't undo it on a subsequent
  permission change. For positive Telegram id only, finalize and atomically insert ONE
  Assistant/Text conversation_message (fresh Guid, same owner/conversation, exact reply,
  bot + chat + acknowledged id, UTC now, no InboxId or transcript). Use immutable
  source association. No history on failed/stale/ambiguous/suppressed attempts. No
  exactly-once transport claim; a crash before durable ack can cause redelivery.
- [ ] RED offline for meaningful DI and mapping/validation behavior. Add PostgreSQL tests
  exercising fresh scopes: staging to delivery, claim contention, expiry while waiting,
  reclaim at boundary, forged fences, wrong bot/owner, revoked or ambiguous access,
  snapshot privacy, retry, cancellation/rollback, stale vs current finalizer and
  concurrent/repeated acknowledgement. No timing sleeps as proof of blocking. Assert persisted versions, timestamps, attempts,
  terminal rows, exact single history and no transport inside a transaction. Use same
  injected TimeProvider across scopes and DB. No live calls.
- [ ] ./scripts/run-task-gates.ps1 -Phase baseline -OutDir .artifacts/p3delivery/red -FocusedProject infra -FocusedFilter 'FullyQualifiedName~TelegramReplyDeliveryStore' -SkipFull
- [ ] ./scripts/run-task-gates.ps1 -Phase final -OutDir .artifacts/p3delivery/final -FocusedProject infra -FocusedFilter 'FullyQualifiedName~Telegram'
- [ ] Compile PG integration tests; defer live mutating suites pending permission.
  Report RED, actual commands, CPU/elapsed, TRX, limitations, cleanup and tests_final.
  Confirm all commands and writes stopped before RESULT, then scripted wait.

## Codex C1 — enforce the actual persisted deadline and reliable denial evidence

Only TelegramReplyDeliveryStore.cs and TelegramReplySourceValidation.cs in assigned
Repositories, the assigned TelegramReplyDeliveryStoreTests.cs and
TelegramReplyDeliveryStoreDatabaseTests.cs, report
docs/superpowers/reports/2026-12-31-phase3-delivery-store-c1-antigravity.md.

- [ ] Store issues canonical UTC microsecond leases. Currently a fence advanced 1 tick
  passes normalized comparisons, and raw fence.LeaseUntil is passed to TryCommitBeforeAsync
  which truncates now but NOT the deadline (EfUnitOfWork.cs:428-429). A save reaching
  exact expiry could therefore commit after lease expiry. Reject non-aligned delivery
  fences at store boundary on all operations. For suppress, sent and release use verified
  currentState.LeaseUntil.Value for guarded commit, never untrusted input. Do not change
  pure transition contracts. Behavioral RED offline for +1 and +9 ticks, no transaction,
  no snapshot, no effects; add to existing PG forged cases.
- [ ] ClassifyDeliveryAccess must not treat malformed evidence as permanent denial:
  revoked row with Guid.Empty AccessId, or missing/mismatched owner row with denial
  currently suppresses. Guard owner and malformed identifiers before permanent denial.
  Keep explicit, well-formed revocation/reassignment distinct from missing resolver.
  Offline RED for malformed denial combinations; do not weaken existing tests.
- [ ] In first PG test guard against vacuous no-lock evidence by asserting non-empty PID
  capture; scope observation only to this attempt (not already pooled seeding pids).
- [ ] ./scripts/run-task-gates.ps1 -Phase baseline -OutDir .artifacts/p3deliveryc1/red -FocusedProject infra -FocusedFilter 'FullyQualifiedName~TelegramReplyDeliveryStore' -SkipFull
- [ ] ./scripts/run-task-gates.ps1 -Phase final -OutDir .artifacts/p3deliveryc1/final -FocusedProject infra -FocusedFilter 'FullyQualifiedName~Telegram'
- [ ] Compile only PG, no live mutating runs. Report RED, exact commands, counters, TRX,
  limitations, tests_final, all writes and commands stopped before RESULT then scripted wait.
