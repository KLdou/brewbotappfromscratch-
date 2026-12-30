# P3-TELEGRAM-APPEND — store one verified private User/Text in an existing conversation

Antigravity, feat/telegram-ai. Handoff, architecture, C#, database, test-first, verification,
review-and-cleanup. server/src/BrewBotApp.Infrastructure/Repositories: new [I]TelegramConversationAppend*.cs,
TelegramInboxBoundReader.cs and optional extracted TelegramInboxBoundVerification.cs.
New TelegramConversationAppend*.cs in server/tests/BrewBotApp.Infrastructure.Tests/Repositories
and server/tests/BrewBotApp.Postgres.IntegrationTests/Commands. Report
docs/superpowers/reports/2026-12-30-phase3-telegram-append-antigravity.md.

Internal scoped TryAppendAsync(string botKey, TelegramInboxBindReceipt receipt, Guid conversationId,
CancellationToken) -> nullable receipt containing only MessageId, ConversationId and disposition
Inserted / SameInbox / DuplicateUpdate. No authorization to execute or deliver implied. No
activation, DI, schema, creation/rotation policy, command, delivery or mutation of existing rows.
Never take text, sender or owner separately. Dedicated clean scoped UoW/context/time/resolver.
Share bound reader verification under TelegramInboxLockedRow in this same short transaction;
no separate read transaction, no weakening original reader final checks. Fresh live fence,
owner/identity, private sender, codec required. Validate arguments/cancellation before I/O.

Parameterized SQL insert into brew.conversation_message from exactly supplied conversation
locked FOR SHARE matching id, verified user + identity and archived_at IS NULL (or equivalent
explicit row lock). No guessing or selecting another conversation. New Guid, User/Text,
exact text and tuple, inbox id, UTC now. ON CONFLICT DO NOTHING for BOTH unique indexes.
On zero insert consult existing candidates via one no-tracking projection OR on inbox id
(any role) and User tuple, join conversation to verify identity. No hiding split collisions.
Use TelegramConversationMatchClassifier. Only exact verified replay may return original ids
(including previously rotated conversation); conflict/no match -> null. Never retry insert.
Recheck identity after lock waits and deadline before releasing results (including replay).
No-op clean rollback; inserted -> TryCommitBeforeAsync original deadline; no return before
success. Denials/expiry -> null with no new row. Errors propagate. Keep compact.

Behavioral RED offline invalid input and real PG successful persistence before implementation.
Synthetic fixtures with existing harness, real receive/claim/bind. Race two UpdateIds same
sender/bot/message/text independent scopes with bounded waits -> one Inserted, one DuplicateUpdate,
same ids, exactly one original row by fresh read. SameInbox after retry, changed text conflict,
new message id same text accepted. Foreign or archived destination, reassigned or revoked sender,
stale fence, expiry before commit -> no write or disclosure. No real data or persistent DB.
scripts/run-task-gates.ps1 -Phase baseline -OutDir .artifacts/p3append/red -FocusedProject infra
-FocusedFilter 'FullyQualifiedName~TelegramConversationAppend' -SkipFull; final -Phase final
-OutDir .artifacts/p3append/final focus FullyQualifiedName~Telegram without -SkipFull.
User authorized synthetic conversation/message and Telegram inbox/access PG tests only on
run-owned disposable DBs with exact cleanup. Follow 2026-12-30-phase3-telegram-pg.md
runner procedure including BREWBOT_TEST_ENV_FILE with fresh .artifacts/p3appendpg/ attempts,
RED filter FullyQualifiedName~TelegramConversationAppend, final
'FullyQualifiedName~TelegramConversationAppend|FullyQualifiedName~TelegramInboxBound'.
No rebuild after gates; cleanup in finally. Report tests_final, RED, TRX and cleanup evidence.
No commits, stop writes/commands before RESULT, resume scripted file wait.

Prior b747c9a: 89 focused, 1961 Application, 4123 Infrastructure passed; p3match gates removed.
