# P3-TELEGRAM-UPDATE — authenticated transport Update to quarantine

Antigravity feat/telegram-ai. Handoff, architecture, C#, test-first, database, verification,
review-and-cleanup. Only server/src/BrewBotApp.Infrastructure/Telegram/TelegramPrivateTextUpdate*.cs
and TelegramSlashServiceCollectionExtensions.cs, server/tests/BrewBotApp.Infrastructure.Tests/
Telegram/TelegramPrivateTextUpdate*.cs, server/tests/BrewBotApp.Postgres.IntegrationTests/Commands/
TelegramSlashScopeDatabaseTests.cs (reuse provider), report
docs/superpowers/reports/2026-12-30-phase3-telegram-update-antigravity.md.

Codex verified Context7 /websites/core_telegram_bots_api (partial) then official
https://core.telegram.org/bots/api#update #message #user #chat (no SDK pinned).
Implement offline internal singleton TelegramPrivateTextUpdateReceiver via existing opt-in
AddTelegramSlashReads. Trusted already authenticated transport only; not a public endpoint.
TryReceiveAsync(string botKey, ReadOnlyMemory<byte> utf8Update, CancellationToken)
-> TelegramInboxReceiveReceipt? for worker only. Validate server botKey via existing guard,
honor cancellation. Strict System.Text.Json parse single Update synchronously into owned
TelegramInboxReceiveRequest before awaiting. Invalid/unsupported -> null no scope, no logging.
On valid input use fresh await using async scope for ITelegramInboxReceiver.ReceiveAsync once;
propagate persistence errors/cancellation. Never run processor or release any reply from here.
No DI activation, SDK, network, host, new config, model, schema, raw payload persistence or dispatch.

Require root object exactly update_id (Int64 >=0 per existing contract) and message object,
no ambiguous multiple events. Require direct message_id >0, chat.type exactly private,
from.is_bot false, positive matching chat.id and from.id Int64, direct text exact nonblank
no NUL. Reject duplicate decoded property names in all four interpreted objects, malformed
UTF8/escapes in consumed fields, wrong kinds and integer overflow. Do not interpret nested
reply/quote or origin as sender/text. Ignore normal optional metadata (date, entities,
names, language etc); exclude unsupported alternate contexts (sender_chat, business_connection_id,
sender_business_bot, guest_query_id, message_thread_id, direct_messages_topic, is_topic_message,
ephemeral_message_id, receiver_user, edit_date, via_bot, forward_origin, is_from_offline).
BotKey never from payload. No approval implied for access or actions.

RED offline and PG before implementation. Cover realistic UTF8 text, supplementary Unicode,
64-bit ids, whitespace preserved, metadata ignored, wrong and duplicate fields, malformed
types, unsupported contexts, cancellation, scope disposal and repository exceptions.
PG synthetic Update -> quarantine -> separately invoke existing processor for /status;
replay same UpdateId with changed payload does not overwrite or dispatch, original only,
no names/metadata retained. No live service. Keep compact.
scripts/run-task-gates.ps1 -Phase baseline -OutDir .artifacts/p3update/red -FocusedProject infra
-FocusedFilter 'FullyQualifiedName~TelegramPrivateTextUpdate' -SkipFull; final -Phase final
-OutDir .artifacts/p3update/final focus FullyQualifiedName~Telegram without -SkipFull.
User authorized synthetic conversation/message and Telegram inbox/access PG tests only on
run-owned disposable DBs with exact cleanup. Follow 2026-12-30-phase3-telegram-pg.md
runner procedure including BREWBOT_TEST_ENV_FILE with fresh .artifacts/p3updatepg/ attempts,
RED and final filter FullyQualifiedName~TelegramSlashScope.
No rebuild after gates; cleanup in finally. Report tests_final, RED, TRX and cleanup evidence.
Relative links. No commits, stop writes/commands before RESULT, resume scripted file wait.
