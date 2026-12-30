# P3-RECEIPT-STREAM — bounded Telegram send response reading

Base 5db7554 on feat/telegram-ai. Build on e9078b2, not a new wire contract.
Antigravity owns only server/src/BrewBotApp.Infrastructure/Telegram/TelegramSendMessageCodec.cs,
server/tests/BrewBotApp.Infrastructure.Tests/Telegram/TelegramSendMessageCodecTests.cs
(or sibling TelegramSendMessageStreamTests.cs), and
docs/superpowers/reports/2026-12-30-phase3-telegram-receipt-stream-antigravity.md.
Codex owns .artifacts/p3-next-send.md. Follow AGENTS/GEMINI, handoff, architecture,
test-first, csharp, verification and review-and-cleanup. No commits, DB, network calls,
HTTP client, credentials, DI, retry, worker or persistence edits.

- [ ] Add internal codec entry DecodeAsync(long expectedChatId, int httpStatusCode,
  Stream body, CancellationToken cancellationToken) returning Task<TelegramPlainTextSendResult>.
  Non-null caller-owned stream; never dispose, seek, inspect Length or require sync reads.
  Check caller cancellation before work and propagate caller cancellation during reads.
  For invalid expected chat or non-200 status return Ambiguous/null without reading.
- [ ] Read asynchronously from current position with the token; bounded memory, shared
  64 KiB limit. Require EOF, consume at most limit + 1 bytes even for endless input.
  Reuse Decode for complete bodies. Oversize, IOException, HttpRequestException and
  cancellation unrelated to caller => Ambiguous/null, no payload/error details or retries.
  Do not swallow unrelated programming failures. Preserve existing sync behavior.
- [ ] TDD with compilable scaffold: valid private receipt split across short reads,
  exact limit padded with JSON whitespace, one extra byte after valid prefix, endless
  input counting read sizes/bytes, invalid or truncated body, mismatched chat, preflight
  no-read cases, read fault after valid prefix, timeout vs caller cancellation before
  and during read, token forwarding and stream ownership. Assert statuses and IDs.
- [ ] Run from repo root, retain logs/TRX and counters:
  ./scripts/run-task-gates.ps1 -Phase baseline -OutDir .artifacts/p3stream/red -FocusedProject infra -FocusedFilter 'FullyQualifiedName~TelegramSendMessage' -SkipFull
  ./scripts/run-task-gates.ps1 -Phase final -OutDir .artifacts/p3stream/final -FocusedProject infra -FocusedFilter 'FullyQualifiedName~Telegram'
- [ ] Report behavioral RED, files, exact commands/results, CPU/concurrency, elapsed,
  limitations, cleanup and retained evidence, tests_final per verification.md and stopped
  writes/commands. Publish RESULT under lock then scripted wait.
