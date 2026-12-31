# P3-RECEIPT-FENCE — recheck Telegram authority inside the actual stock transaction

Base 88ab647 on feat/telegram-ai, one integration branch. Gemini owns shared source, no commits.
Native Sol only .artifacts/p3-receipt-flow-sol/ for separate Application policy; Codex only
.artifacts/p3-receipt-wire.md for next plan. AGENTS/GEMINI; handoff, test-first, architecture,
csharp, database, verification, review-and-cleanup. Roadmap §3: recovery must not duplicate
domain effects or use a stale inbox lease/identity. Preparation already fences first insert;
now protect the real mutation (including recovery), not just the outbox. No activation, DI
or transport changes. No schema, external calls, old data, credentials or live DB commands.

## Allowlist
- server/src/BrewBotApp.Infrastructure/Repositories/{InventoryReceiptRepository,
  TelegramReceiptPreparationFence,TelegramReceiptMutation*,InventoryReceiptRecoveryStore}.cs
- server/tests/BrewBotApp.Infrastructure.Tests/{Persistence,Telegram,Repositories}/TelegramReceiptMutation*Tests.cs
  and server/tests/BrewBotApp.Postgres.IntegrationTests/Commands/TelegramReceiptMutation*Tests.cs
- docs/superpowers/reports/2026-12-31-phase3-receipt-fence-antigravity.md

## Contract
- [ ] Preserve normal (unfenced) journal semantics incl alias recovery and all existing public
  constructors/DI. Preserve CreateTelegramFenced alias behavior (da594eb live tests).
  Add an internal CreateTelegramPrimaryFenced factory on InventoryReceiptRecoveryStore with
  same parameters as CreateTelegramFenced. On this path reuse its existing fences and fail
  closed on lookup and existing preparation
  unless exact original inbox ID=correlation, owner, bot/private chat, null thread, primary update
  and message match the fence (not just alias or message); never return NotFound for a collision,
  never attach new aliases on this narrow route. Preserve existing tests for legitimate primary
  replays. Missing/invalid fence cannot silently fall back to unfenced. No public API addition.
- [ ] Add internal InventoryReceiptRepository.CreateTelegramFenced(IUnitOfWork, BrewBotDbContext,
  TimeProvider, TelegramReceiptPreparationFence, ITelegramIdentityResolver) for an isolated scope.
  Reject invalid configuration. Use existing unit-of-work transaction and idempotency lock.
  On this path require a usable fence for this exact verified owner and the deterministic key
  "telegram-receipt:" + inboxId.ToString("N"). Ensure clean scope, lock inbox FOR UPDATE before
  acquiring domain locks, verify current identity, full projection incl text, owner, positive
  UpdateId and lease with existing verification helpers. Keep lock through commit/rollback.
- [ ] After lock waits use TryReverifyIdentityAndFenceAsync again, including before any new
  stock write commit; use transaction.TryCommitBeforeAsync with verified deadline, not just
  a clock check before SaveChanges. Reject a changed canonical kind, missing canonical ID or
  mismatched catalog name (use CanonicalIngredientRow.Name, ignore case) on new fenced writes.
  Preserve domain replay even after later catalog changes: do not re-resolve catalog on replay.
  No new bypass or external mutation; no impact on ordinary InventoryReceiptRepository.
  Lost authority, stale input/key, lease expiry or failed deadline must roll back and THROW a
  non-sensitive exception (the execution coordinator treats as uncertain/recoverable), never
  return a terminal command failure for loss of authority. Preserve caller cancellation.
  No tracking or transaction leaks under success, replay, failure or cancellation.
- [ ] Behavioral RED first, offline policy tests (exercise production predicates/projection
  checks with invalid and matching cases), add real PG command tests using repo fixture,
  authentic verified inbox and Application/domain path incl success, idempotent replay, wrong
  owner/key/text, post-wait revocation, late deadline rollback, changed catalog and recovery
  lookup collisions. No bypass/weakening. Build but defer mutating PG tests until next authorized
  schema gate, no GET path change. No EF InMemory as PG evidence.
- [ ] ./scripts/run-task-gates.ps1 -Phase baseline -OutDir .artifacts/p3fence/red -FocusedProject infra -FocusedFilter 'FullyQualifiedName~TelegramReceiptMutation' -SkipFull
- [ ] ./scripts/run-task-gates.ps1 -Phase final -OutDir .artifacts/p3fence/final -FocusedProject infra -FocusedFilter 'FullyQualifiedName~Telegram|FullyQualifiedName~InventoryReceipt'
  Report RED, exact commands/results, CPU, elapsed, TRX, tests_final and deferred gates.
  Stop all commands/writes before RESULT; scripted wait.
