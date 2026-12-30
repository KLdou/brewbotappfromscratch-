# P3-DISPATCH — bounded recovery pass for stored slash commands and replies

Base 4b61de2. Antigravity feat/telegram-ai. AGENTS/GEMINI handoff, test-first, architecture, database,
C#, verification, cleanup. Codex reserves .artifacts/p3-host.md for next-plan prep.
Edit server/src/BrewBotApp.Infrastructure/Telegram/{ITelegramDispatch*,TelegramDispatch*}.cs,
server/src/BrewBotApp.Infrastructure/Repositories/TelegramDispatch*.cs,
server/tests/BrewBotApp.Infrastructure.Tests/Telegram/TelegramDispatch*Tests.cs,
server/tests/BrewBotApp.Postgres.IntegrationTests/Commands/TelegramDispatch*.cs and
docs/superpowers/reports/2026-12-31-phase3-dispatch-antigravity.md only. No schema,
live host, actual external calls or commits. Keep types internal and implementation small.

- [ ] One explicit async pass for one bot. No background loop/timer yet. Discover a
  bounded batch of stored private slash inbox work, process via existing
  TelegramPrivateSlashProcessor.TryProcessAndStageAsync (null target, inventory enabled),
  then discover a separate bounded batch of reply work including freshly staged answers,
  deliver via TelegramReplyDeliveryWorker.TryDeliverAsync. Use explicit positive lease
  durations and per-lane batch size 1..32. Validate before discovery and respect cancellation.
  Keep concrete processors; avoid duplicating safety logic or wrapping every dependency.
- [ ] Implement a scoped read-only candidate reader via EF/Postgres and wire via a new
  explicit opt-in dispatch extension (requires slash scopes and provided ITelegramPlainTextSender; do not
  register any actual transport). No shared consumer DbContext. Dispose discovery scopes
  before claims/processing; no locks, tracking, open readers or transactions across calls.
  Reuse existing claim/fence checks as authority. Candidate results contain only internal
  queue ID, work ID, timestamp, never route or body. No sensitive logs or raw errors.
- [ ] Parameterized query: exact bot; inbox Received or Claimed expired by UTC cutoff;
  only slash intent matching BrewDaySlashRouter Trim().StartsWith('/') including leading
  .NET whitespace (e.g. bind explicit char set for ltrim on raw_update ->> 'text');
  never consume ordinary text. Delivery Pending or expired Claimed scoped to bot via
  owned User message and original Processed inbox. Pass original MessageId not outbox id.
  Filter terminal/live leases. Order per lane by created_at and row id, bounded SQL LIMIT,
  stable seek after independent caller-supplied cursors. Reset cursor on a short page,
  advance even after unavailable/failed/ambiguous candidates; next pass can wrap.
  Cursors are ephemeral per-bot scheduling hints, never authorization or durable offsets.
- [ ] No inner retries, duplicate work IDs, or unbounded loops. A failure/claim loss on one
  item must not block later items or second lane, even if discovery in first lane fails.
  No recalc on delivery retry. Preserve cancellation, bounded sanitized counts by lane
  including failure/unavailable vs successful stages/sent/suppressed; no invented success.
  Caller is responsible for delay between passes, not a tight loop.
- [ ] Offline RED tests: ordering, independent capacity and cursor wrap, failures,
  cancellation, DI opt-in, scope disposal, no model/real sender. Compile owned PG tests:
  varied bots/messages, tied creation times, expired vs live and terminal, unsupported slash
  vs ordinary, stable pages, retry, duplicate, exact reply persisted once, composed
  private update JSON -> receiver -> pass -> fake sender -> Assistant and Sent.
- [ ] ./scripts/run-task-gates.ps1 -Phase baseline -OutDir .artifacts/p3dispatch/red -FocusedProject infra -FocusedFilter 'FullyQualifiedName~TelegramDispatch' -SkipFull
- [ ] ./scripts/run-task-gates.ps1 -Phase final -OutDir .artifacts/p3dispatch/final -FocusedProject infra -FocusedFilter 'FullyQualifiedName~Telegram'
- [ ] No live mutating runs without explicit permission. Report RED, commands, CPU, elapsed,
  TRX, limitations, cleanup and tests_final. Stop all writes and commands before RESULT,
  then scripted wait.
