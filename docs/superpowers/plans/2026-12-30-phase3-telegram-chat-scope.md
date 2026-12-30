# P3-TELEGRAM-CHAT-SCOPE — allow verified selected-session reads without trusting the target

Antigravity, feat/telegram-ai. Handoff, architecture, C#, test-first, verification, review-and-cleanup.
Only server/src/BrewBotApp.Application/Communication/Telegram/{TelegramSlashMessage,TelegramSlashDispatcher}.cs,
server/src/BrewBotApp.Infrastructure/Telegram/TelegramSlashExecutor.cs,
server/tests/BrewBotApp.Infrastructure.Tests/Telegram/TelegramSlashExecutorTests.cs,
server/tests/BrewBotApp.Application.Tests/Communication/Telegram/TelegramSlashDispatcherTests.cs,
docs/superpowers/reports/2026-12-30-phase3-telegram-chat-scope-antigravity.md.

Current dispatch always sets envelope.ConversationScope=null. Thus even correctly selected
/status and /timers return InvalidRequest. Do NOT weaken BrewDayReadHandler. Add optional init
property string? VerifiedBotKey to trusted TelegramSlashMessage (keep positional signature).
Executor sets it via with from the exact botKey used in the successful bound-reader lookup,
never a target field. Dispatcher uses this key when present (malformed non-null blank, padded
or embedded NUL -> deny before lookup), validated private chat id as invariant decimal,
and constant "main" for this private non-threaded channel to construct InventoryTurnConversationScope.
No key -> retain existing null envelope scope, no inferred target. No changes to actor,
TrustedContext, query selection, model, storage, transport or PG. No echo/logging of keys.

RED first: update prior executor routing matrix expecting actual Status and Timers with data
and exactly one matching query each instead of InvalidRequest. Wrong bot/chat/channel or owner
must still fail without querying. Preserve no-target clarification and existing unscoped checks.
Test dispatcher malformed keys and exact envelope independently of supplied target, compact
tables, reuse fixtures. Offline scripts/run-task-gates.ps1 -FocusedProject infra
-FocusedFilter 'FullyQualifiedName~TelegramSlashExecutorTests' -Phase baseline
-OutDir .artifacts/p3chat/red -SkipFull; final -Phase final -OutDir .artifacts/p3chat/final
without -SkipFull (includes Application suite). Report RED, tests_final and TRX evidence.
Stop all commands/writes before RESULT, no commits; resume scripted file wait.

Prior 052adb0: 232 focused, 1945 Application, 4021 Infrastructure, 1 owned PG passed.
Removed p3scope gates and retained p3scopepg evidence. This follow-up closes selected reads,
not a waiver for the null-scope limitation observed in that task.
