# P3-TELEGRAM-PRIVATE — open or reuse private Telegram conversation atomically

Antigravity, feat/telegram-ai. Handoff, architecture, C#, database, test-first, verification,
review-and-cleanup. Edit only server/src/BrewBotApp.Infrastructure/Repositories/
[I]TelegramConversationAppend*.cs, new TelegramConversationPrivate*.cs there and tests
TelegramConversationPrivate*.cs in server/tests/BrewBotApp.Infrastructure.Tests/Repositories
and server/tests/BrewBotApp.Postgres.IntegrationTests/Commands (may extract shared test
setup from TelegramConversationAppendDatabaseTests.cs, avoid copying large fixtures). Report
docs/superpowers/reports/2026-12-30-phase3-telegram-private-antigravity.md.

Add internal TryAppendPrivateAsync(string botKey, TelegramInboxBindReceipt receipt,
CancellationToken) same nullable result and validation as TryAppendAsync minus conversationId.
Share core; preserve explicit destination behavior. No DI, activation, rotation/retention,
schema, external calls or dispatch. Never take sender/text/owner from caller.
After same inbox lock + verification, serialize automatic selection for same verified owner
and identity via parameterized SELECT ... FROM brew.user_identity ... FOR NO KEY UPDATE
in same transaction, before separate fresh selection statement. Match key+owner; require
still active per real schema. Select up to two active conversations for that owner and identity
with a User message matching exact verified BotKey and ChatId. Ambiguity or selected conversation
also containing User history outside that tuple (including unknown) -> rollback null.
No matching active history -> insert minimal new conversation (Guid, owner, identity, UTC,
version 1, optional fields null) within same transaction, never reuse empty/unattributed
or archived conversation. Otherwise reuse single matching id. Preserve insert destination
lock + owner/identity/archive checks, classifier, final verification and lease deadline.
No newly created conversation left on conflict, replay, failure or lost lease (rollback).
No changes to existing conversation metadata. No loading history content for selection.

Behavioral RED offline validation + real PG initial creation before implementation.
Synthetic real receive/claim/bind PG: bounded independent concurrent distinct messages
same channel -> one new conversation, two rows; two updates same message -> one conversation
and one row, replay same ids. Different bot same identity isolated. Archive then replay
does not leave empty conversation; new message opens fresh. Ambiguous/mixed -> fail closed.
Verify expired lease or revocation after lock wait leaves no conversation/message.
scripts/run-task-gates.ps1 -Phase baseline -OutDir .artifacts/p3priv/red -FocusedProject infra
-FocusedFilter 'FullyQualifiedName~TelegramConversationPrivate' -SkipFull; final -Phase final
-OutDir .artifacts/p3priv/final focus FullyQualifiedName~Telegram without -SkipFull.
User authorized synthetic conversation/message and Telegram inbox/access PG tests only on
run-owned disposable DBs with exact cleanup. Follow 2026-12-30-phase3-telegram-pg.md
runner procedure including BREWBOT_TEST_ENV_FILE with fresh .artifacts/p3privpg/ attempts,
RED filter FullyQualifiedName~TelegramConversationPrivate, final
'FullyQualifiedName~TelegramConversation|FullyQualifiedName~TelegramInboxBound'.
No rebuild after gates; cleanup in finally. Report tests_final, RED, TRX and cleanup evidence.
Use relative report links. No commits, stop writes/commands before RESULT, resume scripted file wait.
