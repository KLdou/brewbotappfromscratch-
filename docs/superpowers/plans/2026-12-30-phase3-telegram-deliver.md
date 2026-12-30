# P3-TELEGRAM-DELIVER — one offline delivery attempt

Previous lease accepted a5abbf3 (545 Telegram, 1961 Application, 4338 Infrastructure;
reviewed p3outlease gates removed). Follow [design](2026-12-30-phase3-telegram-outbox-lease.md).
Antigravity feat/telegram-ai. Handoff, architecture, C#, test-first, verification, cleanup.
Only new files TelegramReplyDeliveryWorker.cs, ITelegramReplyDeliveryStore.cs,
ITelegramPlainTextSender.cs and necessary small internal contract types in
server/src/BrewBotApp.Infrastructure/Telegram/, tests in
server/tests/BrewBotApp.Infrastructure.Tests/Telegram/TelegramReplyDeliveryWorkerTests.cs,
docs/superpowers/reports/2026-12-30-phase3-telegram-deliver-antigravity.md. Keep compact.

Internal worker TryDeliverAsync(string botKey, Guid messageId, TimeSpan leaseDuration,
CancellationToken) typed outcome without payload/ids. No route/text from caller.
TimeProvider, IServiceScopeFactory, injected fake-only sender; no DI wiring, live calls,
DB/schema, hosted loop, logs or real transport. Fresh async scope for each scoped store
operation, fully disposed before sender. Document transactional requirements on ports:
- TryClaimAsync by bot, original message, duration returns fence only or unavailable.
- ReadForSendAsync(botKey,fence,ct) must revalidate actual live lease, original verified
  private inbox, conversation, active identity and allowlist. Explicit permanent access
  loss -> fenced suppress; stale/unavailable or malformed result -> no send or finalize.
  Ready snapshot: verify exact bot key, fence including message, nonempty inbox id,
  positive private chat id equal to sender user id, well-formed UTF16 nonblank plain
  text <=4096 UTF16 units without NUL. Redact bot, token, route and body in ToString.
- Check live UTC fence (including after scope disposal) and cancellation before sender.
  Validate inputs and fence. One plain-text call (no parse mode, link previews disabled).
  Positive TelegramMessageId -> fenced mark sent. Explicit retryable definitely-not-sent
  -> fenced release. Every write conditional on same bot + live exact fence in store.
  Ambiguous (exception, cancellation, invalid response, lost lease, persistence failure
  after send): no release or second send. No raw sensitive transport errors; propagate
  caller cancellation without leaking exception details. No exactly-once guarantee.
- Test with fakes: success ordering/disposal, denials, malformed inputs/results, expiry
  during disposal, cancellation, retryable vs ambiguous, failed finalization/reclaim.
TDD scripts/run-task-gates.ps1 -Phase baseline -OutDir .artifacts/p3deliver/red -FocusedProject infra
-FocusedFilter 'FullyQualifiedName~TelegramReplyDeliveryWorker' -SkipFull; final -Phase final
-OutDir .artifacts/p3deliver/final focus FullyQualifiedName~Telegram without -SkipFull.
Report tests_final, RED, TRX, cleanup, relative report links. No commits, stop writes/commands before RESULT, resume scripted file wait.
