# P3-TELEGRAM-STAGE — offline orchestration for slash reply staging

Antigravity feat/telegram-ai; handoff, test-first, architecture, C#, verification, cleanup.
Only:
server/src/BrewBotApp.Infrastructure/Telegram/TelegramPrivateSlashProcessor.cs
server/src/BrewBotApp.Infrastructure/Telegram/ITelegramSlashReplyStagingStore.cs
server/tests/BrewBotApp.Infrastructure.Tests/Telegram/TelegramPrivateSlashProcessorTests.cs
docs/superpowers/reports/2026-12-30-phase3-telegram-stage-antigravity.md

Follow [outbox design](2026-12-30-phase3-telegram-outbox-lease.md). Extend internal
TelegramPrivateSlashProcessor with Task<bool> TryProcessAndStageAsync (same arguments
as TryProcessAsync). True means staging transaction confirmed, NEVER sent. Preserve
TryProcessAsync, factor common validated claim/bind/append into private helper without
duplicating pipeline. Reuse existing tests/fixture. Keep implementation and diff compact.

New scoped internal ITelegramSlashReplyStagingStore port, no implementation except fake:
- Inserted/SameInbox valid append only: execute existing slash executor as today; use
  TelegramSlashReplyFormatter.TryFormat with expected inbox id. No staging on null,
  non-slash, mismatched, unsupported result shape or unavailable receipt. Exact formatted
  text only. TryStageAsync(botKey, refreshedBindReceipt, appendReceipt, plainText, ct).
  Document store MUST lock/reverify original live bound inbox fence, enabled access,
  verified payload, owner/conversation and original message association, atomically
  persist one exact reply by source message + mark inbox Processed. Never replace reply.
- DuplicateUpdate with valid message + conversation ids: NEVER execute/format/stage
  a second reply. Separate TryCompleteDuplicateAsync(botKey, bind, append, ct) may
  complete duplicate only after verifying same source, access, live fence and durable
  original outcome, else false. Never mark duplicate merely on append.
- Call each port once at most in fresh disposed async scope after earlier scopes closed,
  propagate false, errors and cancellation, never claim success on uncertain outcome.
  No retries, caller-supplied route/text, logging, network, DI registration or DB changes.
Test both paths, exact arguments, disposal, denials/malformed, cancellation, failure.
TDD scripts/run-task-gates.ps1 -Phase baseline -OutDir .artifacts/p3stage/red -FocusedProject infra
-FocusedFilter 'FullyQualifiedName~TelegramPrivateSlashProcessor' -SkipFull; final -Phase final
-OutDir .artifacts/p3stage/final focus FullyQualifiedName~Telegram without -SkipFull.
Report tests_final, RED, TRX, cleanup, relative links. No commits, stop commands and writes
before RESULT, resume scripted file wait.

## Correction 1 — compact tests only

Production accepted. Test additions of 913 lines contain repeated setup and reflection
checks for signatures already checked by compilation. Keep behavioral coverage, simplify
the new tests only. Remove new signature reflection checks, share staging setup (including
tracking scopes) and factor repeated malformed input loops. Keep clean split between valid
original and duplicate assertions. Do not change shared fixture behavior for prior tests.
No new RED (existing behavioral RED reviewed, green-to-green refactor). Only modify
TelegramPrivateSlashProcessorTests.cs and create
docs/superpowers/reports/2026-12-30-phase3-telegram-stage-c1-antigravity.md.
Run final with .artifacts/p3stagec1/final, focused infra filter
FullyQualifiedName~TelegramPrivateSlashProcessor -SkipFull. Report counts and stop.
