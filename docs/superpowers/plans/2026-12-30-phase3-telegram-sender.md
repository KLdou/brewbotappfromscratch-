# P3-TELEGRAM-SENDER — single-attempt outbound HTTP adapter

Base daf96a7 feat/telegram-ai. Antigravity owns only
server/src/BrewBotApp.Infrastructure/Telegram/TelegramPlainTextSender.cs,
server/tests/BrewBotApp.Infrastructure.Tests/Telegram/TelegramPlainTextSenderTests.cs,
sibling TelegramReplyDeliveryWorkerTests.cs (only to exercise composed path), and
docs/superpowers/reports/2026-12-30-phase3-telegram-sender-antigravity.md.
Codex owns .artifacts/p3-outbox-plan.md and .artifacts/p3-next-send.md.
AGENTS/GEMINI, handoff, architecture, test-first, csharp, verification, review-and-cleanup.
No DI activation, live credentials, sockets in tests, retries, persistence, worker or codec edits.

- [ ] Internal sealed TelegramPlainTextSender : ITelegramPlainTextSender, IDisposable.
  Dedicated long-lived instance per bot. Factory for production with botKey, botToken,
  finite positive timeout (<= 5 min). Own a dedicated HttpMessageInvoker over SocketsHttpHandler
  with redirects and cookies off, no default credentials, no logging middleware. Internal
  constructor accepts owned HttpMessageHandler for offline tests. No HttpClient buffering.
  Validate key per TelegramInboxLockedRow; token strictly ASCII digits colon then one or more
  ASCII letters/digits/_/- (no other separators, whitespace or URI escapes). No actual tokens
  in repo. Never log or expose request, URI, response, error details or token, including
  exceptions, cancellation and ToString. Note host must also disable sensitive HTTP tracing.
- [ ] Caller cancellation first. Require ordinal bot match and codec-valid request before
  dispatch; reject invalid arguments with safe argument exception. Exactly one asynchronous
  POST https://api.telegram.org/bot{token}/sendMessage, JSON bytes from Encode,
  application/json, no correlation header, parse mode, custom headers or fallback.
  Bound entire attempt including body via linked timeout token. Non-200 => Ambiguous/null
  without reading. Stream 200 response into DecodeAsync(expected chat, status, ...).
  Dispose request, response/content and linked source on all outcomes. No raw transport
  exception escapes: failures including unrelated cancellation, timeout, malformed or
  wrong chat => Ambiguous/null. Caller cancellation => fresh cancellation with caller token
  and no inner error. Never RetryableNotSent. No second send or automatic redirects.
- [ ] Use synthetic recording handler and deterministic tests for exact request, bot mismatch,
  unsafe token/path and malformed input, valid receipt and wrong chat, oversized body,
  redirect/non-200 no-read, transport fault and cancellation redaction, disposal,
  cancellation before and during send/read, timeout, one attempt. Include worker + actual
  sender over fake handler with successful receipt and ambiguous failure (no release).
  Keep tests compact; reuse fixtures. Use compilable behavioral stub, no NotImplemented RED.
- [ ] ./scripts/run-task-gates.ps1 -Phase baseline -OutDir .artifacts/p3sender/red -FocusedProject infra -FocusedFilter 'FullyQualifiedName~TelegramPlainTextSender|FullyQualifiedName~TelegramReplyDeliveryWorker' -SkipFull
- [ ] ./scripts/run-task-gates.ps1 -Phase final -OutDir .artifacts/p3sender/final -FocusedProject infra -FocusedFilter 'FullyQualifiedName~Telegram'
- [ ] Report RED, files, commands/results, CPU/parallelism, elapsed, limitations, cleanup,
  retained TRX/logs, tests_final and stopped commands/writes. No commits, no DB. Publish
  RESULT under lock then scripted wait.

## Codex C1 review of RESULT 1493
Reviewed 741/1965/4539 passing and diff. Same paths, preserve all prior evidence.
Report docs/superpowers/reports/2026-12-30-phase3-telegram-sender-c1-antigravity.md.
- Response.Dispose in finally runs outside exception redaction and may leak a
  transport exception (including URI) or mask caller cancellation. RED: synthetic
  throwing response content Dispose after valid response and after caller cancellation;
  require Ambiguous/null or fresh caller cancellation without secret inner exception.
  Own response via using inside guarded try. Let response/content own its cached
  stream (avoid double disposal; assert once). Keep all other outcomes intact.
- In timeout body test Assert.True inside onReadWithToken can itself be swallowed
  by catch(Exception). Capture observed token and assert cancellation OUTSIDE sender.
  Use same principle for send timeout. No weakening. Keep patch compact.
- Repeat same baseline and final commands with p3senderc1/red and p3senderc1/final.
  No DB, network, commits. Stop all task writes and commands before RESULT.
