# P3-TELEGRAM-RECEIVE — idempotent private text quarantine

Antigravity, feat/telegram-ai, handoff, architecture, database, test-first, C#, verification,
review-and-cleanup. Only new TelegramInboxReceive*.cs or ITelegramInboxReceive*.cs in
server/src/BrewBotApp.Infrastructure/Repositories, new TelegramInboxReceive*.cs in
server/tests/BrewBotApp.Infrastructure.Tests/Repositories and
server/tests/BrewBotApp.Postgres.IntegrationTests/Commands plus
docs/superpowers/reports/2026-12-30-phase3-telegram-receive-antigravity.md.

Internal infrastructure receiver for trusted, transport-verified private text only. See
spec §68, schema 07 and delivery-recovery plan. No public API, DI registration, schema,
lease, commands, logging of text/keys, live calls, retention decision or sender authorization.
ReceiveAsync input: stable configured BotKey (not secret), long UpdateId (>=0), positive
sender ID, matching private ChatId, positive Telegram message ID, nonblank original text.
Reject invalid input before DB, including blank or padded bot key, embedded NULs. Propagate
cancellation and DB errors. No arbitrary raw JSON, model input, user ID or rights.

Use scoped IUnitOfWork + same BrewBotDbContext, dedicated clean operation (explicit
DetectChanges even if auto disabled; refuse pending edits). Short transaction. Parameterized
INSERT INTO brew.telegram_inbox ... ON CONFLICT (bot_key, update_id) DO NOTHING via
ExecuteSqlInterpolatedAsync, not an update or catch-all. Require active transaction on
issuing context. Supply new Guid, Received, version 1, attempts 0, UTC microsecond time
from TimeProvider, no owner/lease/error. RawUpdate jsonb restricted to serialized text
and message_id only; keep original text exact. No additional user-supplied metadata.
Read back only the winning ID by exact pair in a second no-tracking statement under
READ COMMITTED. Commit before returning typed receipt (InboxId and Inserted only).
Duplicate with different payload or sender never replaces winner or exposes stored body;
downstream must always claim and read stored input, never dispatch request directly.

Behavioral RED first via offline input tests and failing positive receipt assertion against
stub in owned PostgreSQL. Test concurrency through actual receiver with two separate scopes
and bounded start synchronization. Verify single inserted winner, shared ID, unchanged body
and sender on altered duplicate, replay after state change never resets it, same update
different bot, same text different update, escaping/Unicode, dirty tracker refusal and
cancellation. Use existing TelegramInboxTestHarness helpers where applicable. Compact tests.
Use scripts/run-task-gates.ps1 -Phase baseline -OutDir .artifacts/p3receive/red
-FocusedProject infra -FocusedFilter 'FullyQualifiedName~TelegramInboxReceive' -SkipFull;
same focus -Phase final -OutDir .artifacts/p3receive/final without -SkipFull.

Explicit authorization for Telegram Inbox PostgreSQL tests ONLY on exact run-owned disposable
DBs. Follow 2026-12-30-phase3-telegram-pg.md and ntf-pg Evidence instructions, fresh
.artifacts/p3receivepg/ attempts, only FullyQualifiedName~TelegramInboxReceive, no additional
build after successful gate builds. Check cleanup report in finally on each run, no other
DBs or global pool cleanup. Report RED, tests_final and cleanup evidence, stop commands and
writes before RESULT; resume file wait. No commits.

Prior 56e1efb: 3/3 PostgreSQL checks, both cleanup reports clean, no run markers. Retain
the two p3tgpg cleanup reports and provisioning evidence for disposable resource audit.
