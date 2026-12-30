# P3-TELEGRAM-MESSAGE-MATCH — incoming message identity vs inbox identity

Antigravity, feat/telegram-ai. Handoff, architecture, C#, database, test-first, verification,
review-and-cleanup. New files only: server/src/BrewBotApp.Infrastructure/Repositories/TelegramConversationMatch*.cs,
server/tests/BrewBotApp.Infrastructure.Tests/Repositories/TelegramConversationMatchTests.cs,
docs/superpowers/reports/2026-12-30-phase3-telegram-message-match-antigravity.md.

Pure internal classifier for ON CONFLICT loser/recovery. See schema module 07:
two distinct unique indexes on any InboxId and User (BotKey,ChatId,TelegramMessageId).
Inputs: exact trusted bot key, TelegramInboxBindReceipt, TelegramInboxBoundMessage,
and compact candidate list (0..2 distinct rows from future OR projection matching either
index). Candidate: message Guid id, conversation id + identity id, user id, nullable inbox,
role, kind, nullable Telegram tuple, text. No caller target conversation: replays must
stay attached to original even after rotation. No DB, DI or new public API.
Return only enum NoMatch, SameInbox, DuplicateUpdate, Conflict. NoMatch only for zero rows
and valid input. Validate nonempty IDs, bound correlation/owner and private sender=chat,
positive message id and nonblank NUL-free text. One exact User/Text candidate with matching
owner + identity, complete matching tuple (ordinal bot), exact ordinal original text,
nonempty message/conversation/inbox ids -> SameInbox for same inbox, DuplicateUpdate for
different inbox. All ambiguity, invalid input or mismatch including altered text => Conflict.
Never infer authorization from this check; live lease and identity resolved independently.
NoMatch after insert conflict cannot authorize a second insert. Never return content from
a candidate. Use immutable types, no sensitive text in candidate ToString. Keep compact.

Behavioral RED, small table tests incl split collision, remap, malformed tuple, different
body, whitespace and identical body with different message id. scripts/run-task-gates.ps1
-FocusedProject infra -FocusedFilter 'FullyQualifiedName~TelegramConversationMatch'
-Phase baseline -OutDir .artifacts/p3match/red -SkipFull then -Phase final
-OutDir .artifacts/p3match/final without -SkipFull. Report tests_final, RED and TRX evidence.
Stop commands/writes before RESULT, no commits; resume scripted wait.
