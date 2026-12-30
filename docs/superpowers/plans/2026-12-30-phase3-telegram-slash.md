# P3-TELEGRAM-SLASH — authorize a claimed private text read

Antigravity, feat/telegram-ai. Apply handoff, architecture, test-first, C#, verification,
review-and-cleanup. New TelegramSlash* files only in server/src/BrewBotApp.Application/Communication/Telegram
and server/tests/BrewBotApp.Application.Tests/Communication/Telegram; report
docs/superpowers/reports/2026-12-30-phase3-telegram-slash-antigravity.md.

Roadmap §3 degradation mode, schema 07-communication, delivery-recovery plan. This is an
internal read step AFTER trusted transport, deduplication, claim and initial owner binding.
No webhook/SDK, persistence, DI, new rights, group chats, mutation, model or delivery.
Do not claim lease validation or exactly-once. No new public tools.

Compose ITelegramIdentityResolver, existing scoped IApplicationActorContext and
IBrewDaySlashRouter in TelegramSlashDispatcher. DispatchAsync accepts trusted claimed private
message (correlation Guid, sender Int64, private chat Int64, verified owner Guid from inbox,
text), separate trusted BrewDayReadTarget? and inventoryGroupEnabled, CancellationToken.
No chat-derived identity, model-selected owner, or caller-provided active/allowed flags.
Require nonempty IDs, positive sender, private chat equal to sender for this bounded path,
nonblank text, scoped actor matching verified owner. Return null on invalid/denied,
never expose text or reason. Resolve sender afresh; require nonempty identity and same owner.
Only then construct InventoryVerifiedTurnEnvelope for TextMessage, no context/selection,
original correlation and text. Route once with original trusted controls and token.
Recheck sender immediately before releasing the typed result: require identical link (including
identity), same actor and matching correlation. Discard on revocation, rebind or mismatch.
Propagate infrastructure errors and cancellation, checking between awaits even for ignoring ports.

Behavioral RED with denying stub first. Compact table-driven tests for success through real
router with recording handlers (/status, /timers, /stock with zero budgets and writes disabled),
unsupported and ordinary text never reaching handlers, invalid input/actor, revoked, relinked,
wrong correlation, cancellation and exception paths; verify call order and no disclosure.
Use scripts/run-task-gates.ps1 -Phase baseline -OutDir .artifacts/p3tgr/readred
-FocusedProject app -FocusedFilter 'FullyQualifiedName~TelegramSlash' -SkipFull then same
focus -Phase final -OutDir .artifacts/p3tgr/final without -SkipFull. Record tests_final
evidence and cleanup. No DB or external calls, no commits. Stop writes and commands before
RESULT; resume scripted file wait.
