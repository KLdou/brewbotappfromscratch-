# P3-TELEGRAM-OUTBOX-LEASE — independent reply delivery fence

## Design boundary (Codex, not migration approval)

Extends [recovery design](2026-12-30-phase3-delivery-recovery.md). Telegram slash reads
produce one bounded private plain-text reply. Processed means durable outcome, NOT sent.
Separate future brew.telegram_reply_outbox: one row per original User message, user_id +
message_id FK to conversation_message(user_id,id), primary inbox id via that message.
Unique source message, not just UpdateId. No second InboxId on Assistant. Capture exact
answer once in same short transaction as Processed under original live inbox fence.
On retry no recalculation; a second UpdateId never gets its own reply. Do not use this
queue for notification groups, mutation preparation, temporary traces or arbitrary routes.
Route and identity come only from original message + conversation + verified inbox,
never supplied by caller. Recheck active identity and allowlist before disclosure, including
after reclaim. No DB transaction across sender call. A delivery may repeat after ambiguous
network acceptance; never promise exactly once. Durable success records Telegram output
message id; future Assistant history must not be created for failed sends. Retention,
notifications, multi-chunk delivery and live activation outside this task.

## Assignment: pure internal lease state only

Antigravity feat/telegram-ai. Handoff, architecture, C#, test-first, verification, cleanup.
Only new server/src/BrewBotApp.Infrastructure/Telegram/TelegramReplyDelivery*.cs and
server/tests/BrewBotApp.Infrastructure.Tests/Telegram/TelegramReplyDelivery*.cs.
Report docs/superpowers/reports/2026-12-30-phase3-telegram-outbox-lease-antigravity.md.
No database, EF, DI, schema, routes, text, network, external calls or host changes.
Keep concise immutable records + static pure transition functions, no service.

State: Guid MessageId (original User message), status Pending/Claimed/Sent/Suppressed,
long Version, int Attempts, UTC CreatedAt/UpdatedAt, nullable Guid LeaseToken,
nullable UTC LeaseUntil, nullable long SentTelegramMessageId. No token in logs.
Factory Pending version 1, attempts 0, created=updated. Validate coherent inputs:
nonempty ids, timestamps UTC monotonic at PG microsecond precision, positive versions,
nonnegative attempts, only Claimed has both lease fields and strictly later deadline
than UpdatedAt, only Sent has positive sent id. Non-Pending requires attempts >0.
Reject invalid states/unknown enum, no mutation or overflow. Use shared truncation
helper if accessible. Normalize supplied instants before comparison and storage.
TryClaim from Pending or expired Claimed incl exact deadline, new nonempty token
(not same as prior), now >= UpdatedAt, explicit future deadline. Increment version
and attempts with headroom for one completion. Return updated state and fence
(MessageId, Version, LeaseToken, LeaseUntil). Never permit early takeover.
TryMarkSent(positive output id), TryReleaseForRetry(to Pending), TrySuppress(permanent
access denial, no send): only live matching claim incl exact deadline identity, now
strictly before deadline. Increment version once, preserve attempts, clear both lease
fields. Sent/Suppressed terminal. Caller decides retry/backoff, not a retry loop.
Return false/null with no usable output on any denial.
TDD RED: success & retry, expiry -1us/equality/submicrosecond, reclaim+stale completion,
each fence component independently, wrong states, bad timestamps, backwards clocks,
version max-2 succeeds/max-1 denied claim, attempts boundary, invalid ids, terminality.
scripts/run-task-gates.ps1 -Phase baseline -OutDir .artifacts/p3outlease/red -FocusedProject infra
-FocusedFilter 'FullyQualifiedName~TelegramReplyDelivery' -SkipFull; final -Phase final
-OutDir .artifacts/p3outlease/final focus FullyQualifiedName~Telegram without -SkipFull.
Report tests_final, RED, commands, TRX and cleanup; relative links. No commits. Stop all
writes and commands before RESULT, resume scripted wait.
Prior 792954a: 520 focused, 1961 Application, 4313 Infrastructure passed. Both reviewed
p3reply and p3replyc1 temporary gate directories removed.
