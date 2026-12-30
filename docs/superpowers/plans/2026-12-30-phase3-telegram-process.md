# P3-TELEGRAM-PROCESS — stored inbox to verified read-only slash result

Antigravity feat/telegram-ai. Handoff, architecture, C#, database, test-first, verification,
review-and-cleanup. Only server/src/BrewBotApp.Infrastructure/Telegram/TelegramPrivateSlashProcessor.cs
and TelegramSlashServiceCollectionExtensions.cs; server/tests/BrewBotApp.Infrastructure.Tests/Telegram/
TelegramPrivateSlashProcessorTests.cs; server/tests/BrewBotApp.Postgres.IntegrationTests/Commands/
TelegramSlashScopeDatabaseTests.cs (reuse provider) and report
docs/superpowers/reports/2026-12-30-phase3-telegram-process-antigravity.md.

Internal singleton TelegramPrivateSlashProcessor via opt-in AddTelegramSlashReads only,
TryAddScoped append repository. Trusted worker calls TryProcessAsync(botKey, inboxId,
leaseDuration, BrewDayReadTarget? target, bool inventoryGroupEnabled, CancellationToken)
-> BrewDaySlashRouteResult?; no incoming transport/request or sender/body/actor parameters.
No host, new schema, external services, model, delivery, business mutation or Processed flag.
This stages private User text even when not slash; result is internal preview, never delivery.
Validate via existing guards. Observe cancellation between steps; propagate errors.
Inject IServiceScopeFactory and existing singleton TelegramSlashExecutor. Separate fresh
await using async scope for each operation, fully disposed before next:
1 claim stored id via ITelegramInboxClaimRepository; 2 bind via ITelegramInboxBindRepository;
3 TryAppendPrivateAsync using refreshed bind receipt. Null at any stage stops. Reject
mismatched inbox/token and malformed receipts; bind refreshes version. Only valid
Inserted or SameInbox IDs can proceed; DuplicateUpdate or unknown -> null, no dispatch.
4 Call existing executor with refreshed receipt and unchanged trusted args; keep executor
rechecks and actor isolation. Never return binding/lease. No logging sensitive inputs.

Behavioral RED offline and PG before implementation. Verify order, disposal, short circuits,
cancellation, no dispatch for duplicate, normal and recovery paths. PG synthetic real
receive then processor /status no target clarification + one history row, concurrent
same message different UpdateIds only one result, retry under live lease denied, expired
reclaim of original reuses same history, denied sender no message. No model resolution.
Reuse existing helpers, keep compact. No persistent DB.
scripts/run-task-gates.ps1 -Phase baseline -OutDir .artifacts/p3process/red -FocusedProject infra
-FocusedFilter 'FullyQualifiedName~TelegramPrivateSlashProcessor' -SkipFull; final -Phase final
-OutDir .artifacts/p3process/final focus FullyQualifiedName~Telegram without -SkipFull.
User authorized synthetic conversation/message and Telegram inbox/access PG tests only on
run-owned disposable DBs with exact cleanup. Follow 2026-12-30-phase3-telegram-pg.md
runner procedure including BREWBOT_TEST_ENV_FILE with fresh .artifacts/p3processpg/ attempts,
RED filter FullyQualifiedName~TelegramSlashScope, final
'FullyQualifiedName~TelegramSlashScope|FullyQualifiedName~TelegramConversationPrivate'.
No rebuild after gates; cleanup in finally. Report tests_final, RED, TRX and cleanup evidence.
Relative links. No commits, stop writes/commands before RESULT, resume scripted file wait.
