# P3-TELEGRAM-BIND — bind the stored private sender under a live lease

Antigravity, feat/telegram-ai. Handoff, architecture, test-first, database, C#, verification,
review-and-cleanup. In server/src/BrewBotApp.Infrastructure/Repositories add [I]TelegramInboxBind*.cs,
share TelegramInboxLockedRow.cs with TelegramInboxClaimRepository.cs, allow internal visibility
for HasLiveMatchingFence in TelegramInboxLeaseTransitions.cs. New TelegramInboxBind*.cs in
server/tests/BrewBotApp.Infrastructure.Tests/Repositories and server/tests/BrewBotApp.Postgres.IntegrationTests/Commands.
Report docs/superpowers/reports/2026-12-30-phase3-telegram-bind-antigravity.md.

Internal scoped TryBindAsync(string botKey, TelegramInboxLeaseFence fence, CancellationToken)
returns a nullable internal receipt containing only refreshed fence, VerifiedOwnerUserId and
IdentityId. No raw data, caller-supplied user, DI, schema, transport or dispatch here.
Validate bot as claim; guard invalid fence before I/O. Same clean dedicated context, UoW,
clock and ITelegramIdentityResolver. Extract claim's tracker guards and parameterized exact
bot+id FOR UPDATE (AsTracking) into shared helper. Detach newly loaded row and dispose its
owned JSON document on every exit without masking errors or disposing caller-owned data.

Check live matching fence after lock and again after async resolution via transitions.
Only positive stored TelegramUserId in matching private chat; resolve by sender, not chat.
Fresh verified identity and compatible owner -> TryBind (advance version); denial, admin-only,
invalid chat or prebound owner mismatch -> TryReject (access_denied), never transfer.
Missing/wrong bot/stale/expired -> clean rollback, null. Detect changes explicitly before
TryCommitBeforeAsync with original deadline even on rejection. Only return receipt after
committed bind, otherwise null. Errors/cancellation propagate without persisted changes.

Behavioral RED with null stub: offline invalid input, real PG successful persisted bind.
Test receiver -> claim -> bind, concurrent original fence once, stale/expired/wrong bot
unchanged, revoked/reassigned sender after takeover, admin denial, expiry before commit.
Fresh assertions, bounded waits, reuse helpers, compact cases. scripts/run-task-gates.ps1
-Phase baseline -OutDir .artifacts/p3bind/red -FocusedProject infra
-FocusedFilter 'FullyQualifiedName~TelegramInboxBind' -SkipFull; final -Phase final
-OutDir .artifacts/p3bind/final focus FullyQualifiedName~TelegramInbox without -SkipFull.
User authorized only run-owned disposable Telegram PostgreSQL tests and exact run cleanup.
Use 2026-12-30-phase3-telegram-pg.md runner procedure including BREWBOT_TEST_ENV_FILE
with fresh .artifacts/p3bindpg/ attempts, RED filter FullyQualifiedName~TelegramInboxBind,
final 'FullyQualifiedName~TelegramInboxBind|FullyQualifiedName~TelegramInboxClaim'.
No rebuild after gates, cleanup in finally. Report tests_final, RED, TRX and cleanup evidence.
No commits, stop writes and commands before RESULT; resume scripted file wait.

Previous 734506d: 19 focused, 1945 Application, 3936 Infrastructure and 4 PG passed.
Removed reviewed p3claim gate outputs; retained p3claimpg audit evidence.
