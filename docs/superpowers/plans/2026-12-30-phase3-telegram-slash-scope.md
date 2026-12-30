# P3-TELEGRAM-SLASH-SCOPE — opt-in read-only execution, no delivery

Antigravity, feat/telegram-ai. Handoff, architecture, test-first, C#, database, verification,
review-and-cleanup. New files only: server/src/BrewBotApp.Infrastructure/Telegram/TelegramSlash*.cs,
server/tests/BrewBotApp.Infrastructure.Tests/Telegram/TelegramSlash*.cs,
server/tests/BrewBotApp.Postgres.IntegrationTests/Commands/TelegramSlashScope*.cs,
docs/superpowers/reports/2026-12-30-phase3-telegram-slash-scope-antigravity.md.

Use an internal opt-in extension AddTelegramSlashReads on a dedicated service collection
already configured with AddBrewBotApplication + AddBrewBotPersistence. No changes to
existing defaults. Reject preconfigured IApplicationActorContext (no shadowing). Use a
scoped read-only actor (empty until initialized once from bound message; never CanMutateDomain).
Register real inbox services, resolver and deterministic handler/router/dispatcher chain.
Construct InventoryTextTurnHandler specifically for this router with a throwing no-model
implementation, never resolve a provider or change normal model registrations.

Internal TelegramSlashExecutor (scope factory only) TryExecuteAsync(botKey,
TelegramInboxBindReceipt receipt, BrewDayReadTarget? target, bool inventoryGroupEnabled,
CancellationToken): fresh async scope to load with ITelegramInboxBoundReader; null stops.
Fresh isolated actor scope per invocation, initialize before resolving ITelegramSlashDispatcher,
dispatch only that verified message via existing dispatcher; do not hold transaction across it.
Re-read with same receipt in another fresh scope before returning any non-null result, require
same message (including message id) and correlation, otherwise null. Errors/cancellation
propagate. No output logging, provider/network, completion, persistence of replies, workers,
authored target selection, mutations or new public surface. No direct incoming message API.

TDD behavioral RED. Offline DI/lifetime tests, real deterministic routing with controlled
resolver and bound reader, denial before and after, mismatched message, cancellation,
actor isolation under concurrent calls, no model resolution. Owned PG integration prove
real receive/claim/bind -> executor with /status without target (clarification, no domain
data required), replay after revocation denied, no inbox mutation. Keep fixtures compact.
scripts/run-task-gates.ps1 -Phase baseline -OutDir .artifacts/p3scope/red -FocusedProject infra
-FocusedFilter 'FullyQualifiedName~TelegramSlash' -SkipFull; final -Phase final
-OutDir .artifacts/p3scope/final focus FullyQualifiedName~Telegram without -SkipFull.
Only authorized run-owned disposable Telegram PostgreSQL tests and exact run cleanup.
Use 2026-12-30-phase3-telegram-pg.md runner procedure including BREWBOT_TEST_ENV_FILE
with fresh .artifacts/p3scopepg/ attempts and filter FullyQualifiedName~TelegramSlashScope.
No rebuild after gates, cleanup in finally. Report tests_final, RED, TRX and cleanup evidence.
No commits, stop writes and commands before RESULT; resume scripted file wait.
