# P3-TELEGRAM-BOUND-READ — load private text only for a verified current claim

Antigravity, feat/telegram-ai. Handoff, architecture, test-first, database, C#, verification,
review-and-cleanup. Add [I]TelegramInboxBound*.cs in server/src/BrewBotApp.Infrastructure/Repositories,
TelegramInboxBound*.cs in server/tests/BrewBotApp.Infrastructure.Tests/Repositories and
server/tests/BrewBotApp.Postgres.IntegrationTests/Commands. Report
docs/superpowers/reports/2026-12-30-phase3-telegram-bound-read-antigravity.md.

Internal scoped reader TryReadAsync(string botKey, TelegramInboxBindReceipt receipt,
CancellationToken). Return nullable internal projection with TelegramSlashMessage
(InboxId as correlation, stored sender, private chat, verified owner and exact text)
and positive long TelegramMessageId for later conversation dedup. No raw JSON, logging,
dispatch, DI, schema, writes or lease changes. Never accept caller text or chat.

Use TelegramInboxLockedRow and clean short dedicated UoW transaction like bind.
Malformed receipt -> null before I/O. Check HasLiveMatchingFence after lock, exact stored
verified owner, positive private sender=chat, fresh ITelegramIdentityResolver by stored
sender matching both receipt IDs. Only then decode receiver shape via small pure helper:
exact case-sensitive object, message_id positive Int64 JSON number and text nonblank
string without NUL, no extras/duplicates; reject invalid kinds safely. Preserve whitespace.
Release with RollbackCleanAsync on read and denials. Recheck time after async work and
before return; never return text on expiry, wrong bot, stale fence, mismatched or revoked
identity, invalid row or payload. Errors and cancellation propagate. No long-running lock.

Behavioral RED with null stubs. Table tests offline for codec, invalid receipts. Owned PG:
receiver -> claim -> bind -> read, duplicate with altered body returns original only;
old fence/wrong bot, wrong owner/identity, revoked access, expiry during resolution,
fresh assertions no mutations and no tracked inbox. Reuse existing helpers, keep compact.
scripts/run-task-gates.ps1 -Phase baseline -OutDir .artifacts/p3bound/red -FocusedProject infra
-FocusedFilter 'FullyQualifiedName~TelegramInboxBound' -SkipFull; final -Phase final
-OutDir .artifacts/p3bound/final focus FullyQualifiedName~TelegramInbox without -SkipFull.
Only authorized run-owned disposable Telegram PostgreSQL tests and exact run cleanup.
Use 2026-12-30-phase3-telegram-pg.md runner procedure including BREWBOT_TEST_ENV_FILE
with fresh .artifacts/p3boundpg/ attempts and filter FullyQualifiedName~TelegramInboxBound.
No rebuild after gates, cleanup in finally. Report tests_final, RED, TRX and cleanup evidence.
No commits, stop writes and commands before RESULT; resume scripted file wait.
