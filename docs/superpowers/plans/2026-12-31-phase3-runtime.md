# P3-RUNTIME — single-bot composition boundary for the Telegram host

Base bce323b. AGENTS/GEMINI, test-first, architecture (spec §§5,68), C#, verification, cleanup.
Antigravity on feat/telegram-ai. Codex reserves .artifacts/p3-api.md for next-plan prep.
Edit server/src/BrewBotApp.Infrastructure/Telegram/{ITelegramRuntime*,TelegramRuntime*,TelegramPlainTextSender}.cs,
server/tests/BrewBotApp.Infrastructure.Tests/Telegram/TelegramRuntime*Tests.cs and
docs/superpowers/reports/2026-12-31-phase3-runtime-antigravity.md only. No schema, package,
live host, real external requests, secrets, unrelated edits or commits.

- [ ] Expose a small public ITelegramRuntime and opt-in AddTelegramRuntime extension for
  one dedicated root after AddBrewBotPersistence + AddBrewBotApplication. Compose existing
  slash, dispatch and singleton disposable TelegramPlainTextSender.Create (10s timeout)
  via DI; no nested provider or service locator in runtime. Keep all work types internal,
  no runtime friend assembly. No global default activation. Reject duplicate registrations,
  conflicting sender or actor at setup. Verify production DI graph with ValidateScopes.
- [ ] Accept only trusted configuration (bot token and webhook secret). Validate eagerly,
  reuse existing sender token validator (may make internal). Derive stable queue key
  telegram:<canonical positive decimal bot id prefix before colon> from configured token;
  reject zero, leading zeros and overflow of Int64. Token rotation with same prefix keeps key.
  Never retain raw bot token in queue key or expose credential-bearing record/ToString,
  error, log or public property. Bind receipt, discovery and delivery to same key.
- [ ] ReceiveAsync takes one nullable header value (host supplies null for missing or multiple),
  Stream and cancellation. Webhook secret syntax [A-Za-z0-9_-]{1,256} exact ASCII per
  https://core.telegram.org/bots/api#setwebhook; compare with fixed-time primitive,
  no trimming/folding or query fallback. Forbidden before any body read or scope on mismatch.
  Read at most 1 MiB + one byte even for non-seekable/chunked streams, handle partial reads,
  no caller stream disposal. Bound per-read allocations; never retain body. No persistence for oversized payload. Pass bounded bytes to
  existing TelegramPrivateTextUpdateReceiver once; expose only Forbidden, TooLarge, Ignored
  (unsupported/malformed), Stored (incl durable duplicate). No dispatch/send here. Propagate
  cancellation and failures to host (never map storage errors to success).
- [ ] One DispatchOnceAsync per caller request, small bounded batch (8 per lane, 2 min leases)
  using the existing TelegramDispatchPassRunner.RunPassAsync. Remember independent ephemeral cursors between calls. Reject overlap
  before doing work and release on all exits. Avoid swallowing cancellation. Expose a coarse
  health signal for worker (both lanes, discovery or item failures, ambiguous or retry results), never sensitive details. No loop here.
- [ ] Offline behavioral RED then GREEN: hostile and duplicate header representation, exact
  secret vs invalid ASCII/bounds, unread stream on rejection, partial reads and size boundary,
  invalid/unsupported, private receipt + duplicate via fake repository, failure/cancel,
  stable/distinct queue keys, DI opt-in and safe config errors, cursor continuation/wrap,
  overlap, failure and recovery using fake discovery. No outbound or DB calls.
- [ ] ./scripts/run-task-gates.ps1 -Phase baseline -OutDir .artifacts/p3runtime/red -FocusedProject infra -FocusedFilter 'FullyQualifiedName~TelegramRuntime' -SkipFull
- [ ] ./scripts/run-task-gates.ps1 -Phase final -OutDir .artifacts/p3runtime/final -FocusedProject infra -FocusedFilter 'FullyQualifiedName~Telegram'
- [ ] Report RED, final commands, CPU, elapsed, TRX, limitations and cleanup. tests_final
  boolean; stop all writes and commands before RESULT, then scripted wait.
