# P3-STAGING-STORE — atomically stage or finish duplicate under original inbox lease

Approved b3c9910 (20261230194522_TelegramReplyOutbox). AGENTS/GEMINI handoff, architecture, test-first,
database, csharp, verification and review-and-cleanup. Codex owns .artifacts/p3-delivery-store.md.
On feat/telegram-ai only:
server/src/BrewBotApp.Infrastructure/Repositories/{TelegramSlashReplyStagingStore,
TelegramInboxLeaseTransitions}.cs and optional internal TelegramReplySource*.cs helpers,
server/src/BrewBotApp.Infrastructure/Telegram/TelegramSlashServiceCollectionExtensions.cs,
server/tests/BrewBotApp.Infrastructure.Tests/{Repositories/TelegramInboxLeaseTransitions*,
Telegram/TelegramSlashReplyStaging*}Tests.cs and Telegram/TelegramPrivateSlashProcessorTests.cs
for the old no-store-registration assertion only,
server/tests/BrewBotApp.Postgres.IntegrationTests/Commands/TelegramSlashReplyStaging*.cs,
docs/superpowers/reports/2026-12-31-phase3-staging-store-antigravity.md.
No migrations, send, DB provisioning changes, external calls, host activation or commits.

- [ ] Implement scoped ITelegramSlashReplyStagingStore for opt-in slash scopes only.
  Replace previous no-registration assertion only for AddTelegramSlashReads, retain
  no activation via default DI; verify TryAddScoped + scoped lifetime. No sender.
  Constructor DI like TelegramConversationAppendRepository. Clean unit of work,
  one short transaction per call. Validate bot, bind + append receipts including enum,
  IDs, text via TelegramPlainTextSendRequest.IsValidPlainText, no tracking leaks, no swallowing cancellation.
  Reuse TelegramInboxLockedRow.LoadForUpdateAsync, TelegramInboxBoundVerification,
  lease microsecond time semantics, active user/identity and allowed access checks.
  Resolve conversation and exact source message from DB, not just supplied IDs.
  Require correct owner, identity, unarchived private conversation, role User/kind Text,
  exact ordinal payload, bot, telegram message and private chat. No cross-user mismatch.
  Serialize against revocation and source changes, consistent lock order and recheck live
  fence/identity after waits. Lock app_user, user_identity and telegram_access
  rows in addition to validating via the resolver (no snapshot-only access checks).
  Match Telegram provider and invariant external id. Preserve resolver ambiguity denial.
  Check original inbox source without circular acquisition against other inbox-first writers.
  Explicitly deny forged swapped duplicate receipts without locking two inboxes out of order.
  Never hold locks across model, execution or network.
- [ ] TryStageAsync only Inserted/SameInbox with same source inbox; persist exact text
  via one TelegramReplyOutboxRow with fresh nonempty Id, attempts 0, Pending,
  verified owner and source MessageId, version 1, no lease/sent ID, explicit UTC timestamps,
  no replacement. Atomic with new TryProcess transition on
  bound same live fence only: Processed, lease fields/error null, preserve binding and
  attempts, bump version once with headroom, updated UTC. Commit via TryCommitBeforeAsync
  (check EF UoW version stamping, avoid double bump). No mutations survive refusal or
  deadline. Match clean vs dirty rollback contracts. No Assistant row on staging.
- [ ] TryCompleteDuplicateAsync only DuplicateUpdate, distinct bound inbox with matching
  immutable source from original Processed inbox plus existing matching durable outbox,
  including already Sent or Suppressed. Do not resurrect, re-stage, or dispatch for duplicates.
  Mark only duplicate processed. No original outcome => false with retry possible.
- [ ] Prove invalid/stale/expired fence including exact cutoff and waiting across expiry,
  caller cancellation and rollback, foreign actor/chat, revoked or forged data, altered
  payload, invalid text and dispositions; original, retry, duplicate before/after outcome,
  concurrent contenders yield one exact reply. Check persisted version, lease fields,
  invalid surrogate and NUL rejection, no leaked identity or raw text on exceptions,
  no second delivery/replace, fresh contexts and no sender invoked. Include composed
  TryProcessAndStageAsync via existing slash pipeline.
- [ ] ./scripts/run-task-gates.ps1 -Phase baseline -OutDir .artifacts/p3staging/red -FocusedProject infra -FocusedFilter 'FullyQualifiedName~TelegramInboxLeaseTransitions|FullyQualifiedName~TelegramSlashReplyStaging' -SkipFull
- [ ] ./scripts/run-task-gates.ps1 -Phase final -OutDir .artifacts/p3staging/final -FocusedProject infra -FocusedFilter 'FullyQualifiedName~Telegram'
- [ ] Write and compile PostgreSQL tests but do not run live mutating suites (non-schema
  step, explicit permission pending); report these as deferred. No GET paths changed.
  For integration DI pass the same TimeProvider into DbContext as processor.
- [ ] Report behavioral RED, commands, CPU, elapsed, counters, TRX, limitations, cleanup
  and tests_final, confirm all writes/commands stopped before RESULT then scripted wait.

## Codex C1 — deterministic contention coverage (test only)

- [ ] Only server/tests/BrewBotApp.Postgres.IntegrationTests/Commands/TelegramSlashReplyStagingDatabaseTests.cs
  and docs/superpowers/reports/2026-12-31-phase3-staging-store-c1-antigravity.md.
  No production changes. The original offline RED and final2 stand.
- [ ] Task.Delay(150) does not establish that staging reached the locked access row:
  the revocation test can pass even if the worker starts after commit. Verify the exact
  blocking relationship before releasing, with bounded timeout (see
  Persistence/UnitOfWorkDatabaseTests.WaitUntilBlockedByAsync, runtime data source).
  Capture backend pids from the held connections, ensure transaction release on failures,
  drain worker and avoid unbounded waits. No sleeps as synchronization.
- [ ] Add the missing waiting-across-expiry case: hold access lock with unchanged allowed
  value, actually observe staging blocked, then advance injected clock to exact fence
  deadline before releasing. Assert false, unchanged inbox + no outbox from fresh scope.
  Use safely synchronized clock across tasks. Keep exact-before-save cutoff test.
- [ ] No live PG authorization yet. This correction adds tests only; document the gap,
  don't invent a RED or rerun the passed offline batches. Compile updated tests via
  ./scripts/run-task-gates.ps1 -Phase final -OutDir .artifacts/p3stagingc1/final -FocusedProject infra -FocusedFilter 'FullyQualifiedName~TelegramSlashReplyStagingStore' -SkipFull
  Report original offline evidence separately, fresh focused gate and explicit live deferral.
  Confirm stopped before RESULT as usual.
