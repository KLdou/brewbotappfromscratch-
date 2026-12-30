# P3-TELEGRAM-CLAIM — claim an existing private update by receipt

Antigravity, feat/telegram-ai. Handoff, architecture, test-first, database, C#, verification,
review-and-cleanup. New [I]TelegramInboxClaim*.cs only in server/src/BrewBotApp.Infrastructure/Repositories,
new TelegramInboxClaim*.cs in server/tests/BrewBotApp.Infrastructure.Tests/Repositories and
server/tests/BrewBotApp.Postgres.IntegrationTests/Commands plus
docs/superpowers/reports/2026-12-30-phase3-telegram-claim-antigravity.md.

Internal scoped repository: TryClaimAsync(string botKey, Guid inboxId, TimeSpan leaseDuration,
CancellationToken) returns only TelegramInboxLeaseFence?; never return a payload here.
Host supplies duration (no policy). Validate key as receiver, nonempty id and positive duration
at least one microsecond before I/O. Cancellation/errors propagate. Dedicated clean scoped
IUnitOfWork + same BrewBotDbContext and TimeProvider. Explicitly detect dirty edits even with
AutoDetectChanges disabled, refuse pretracked target or active transaction. No nested contexts.

Short UoW transaction: require active transaction on issuing context, parameterized SELECT
of exact bot+id FOR UPDATE via FromSqlInterpolated with AsTracking even under NoTracking.
Lock before reading clock. Use TelegramInboxLeaseTransitions.TryClaim with fresh random
token, checked UTC deadline (reject overflow); no reimplementation of transition rules.
Missing, wrong bot, busy and terminal -> RollbackCleanAsync and null, no mutation. Explicitly
detect changes before TryCommitBeforeAsync(fence.LeaseUntil, clock, token), return fence only
after successful commit. Expired before commit -> no persisted claim. No ambient owner, raw
body logging, policy for retries, binding, transport, DI, schema changes or other features.

Behavioral RED first (stub returns null): invalid input offline, successful persisted claim PG.
Prove concurrent same-receipt calls in separate scopes give one winner, one null, one increment.
Reload to assert fence, takeover at expiry, wrong bot and terminal refusal. Test dirty tracker,
NoTracking, disabled auto-detect, and expiry before commit with scripted clock. Bound all race
waits. Share helpers, keep compact. Use scripts/run-task-gates.ps1 -Phase baseline
-OutDir .artifacts/p3claim/red -FocusedProject infra -FocusedFilter 'FullyQualifiedName~TelegramInboxClaim'
-SkipFull and same focus -Phase final -OutDir .artifacts/p3claim/final without -SkipFull.
User authorized only run-owned disposable Telegram PostgreSQL tests and exact run cleanup.
Use 2026-12-30-phase3-telegram-pg.md runner procedure (including BREWBOT_TEST_ENV_FILE)
with fresh .artifacts/p3claimpg/ attempts and filter FullyQualifiedName~TelegramInboxClaim,
no rebuild after gates, cleanup in finally. Report tests_final, RED, TRX and cleanup evidence.
No commits, stop writes and commands before RESULT; resume scripted file wait.

Previous 46c3bc1: 25 focused, 1945 Application, 3917 Infrastructure and 4 PG passed.
Removed reviewed p3receive gate outputs. Retained p3receivepg evidence including first
configuration/cleanup rejection before any lease; subsequent RED and final cleanup clean.
