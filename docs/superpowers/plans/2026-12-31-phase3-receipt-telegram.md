# P3-RECEIPT-TELEGRAM — bind journal preparation to a live private inbox claim

Base 9f8f071. Single integration branch feat/telegram-ai. Per user, Gemini owns shared implementation
and Sol only the disjoint ignored .artifacts/p3-receipt-lookup-sol/ harness (no shared builds).
Codex owns acceptance/commits and disjoint .artifacts/p3-receipt-ack.md planning. No merges into main.
AGENTS/GEMINI + handoff, test-first, architecture, csharp, database, verification, review-and-cleanup.
Roadmap §3 durable private mutation retry. No DI/runtime enablement, schema, model, secrets,
network, old data or live DB. No changes to Application or to reply staging/delivery here.

## Allowlist
- server/src/BrewBotApp.Infrastructure/Repositories/{InventoryReceiptRecoveryStore,
  TelegramInboxBoundMessage,TelegramInboxBoundVerification,TelegramReceiptPreparationFence*}.cs
  and server/src/BrewBotApp.Infrastructure/Telegram/TelegramBoundTextValidation.cs
- server/tests/BrewBotApp.Infrastructure.Tests/Repositories/{TelegramInboxBound,
  InventoryReceiptRecoveryStore,TelegramReceiptPreparationFence*}Tests.cs
- server/tests/BrewBotApp.Postgres.IntegrationTests/Commands/{TelegramInboxBoundDatabase,
  InventoryReceiptRecoveryStore,TelegramReceiptPreparationFence*}Tests.cs
- docs/superpowers/reports/2026-12-31-phase3-receipt-telegram-antigravity.md

## Contract
- [ ] Add long UpdateId init-only to TelegramInboxBoundMessage from the locked persisted row
  (not raw JSON). Require initial/rechecked UpdateId equality for bound comparisons. Zero is
  legitimate for transport reads; no receipt write for zero or negative. Do not change the
  2-arg constructor, existing slash behavior or general read-only contract.
- [ ] Provide an internal immutable TelegramReceiptPreparationFence carrying trusted bot key,
  bind receipt and original verified ordinary bound message. Allow an explicitly fenced instance
  of InventoryReceiptRecoveryStore (no new injected dependencies on the default constructor).
  Keep the normal store and public contracts working. Fenced PrepareOrGetAsync must fail
  closed with AccessMismatch (no entry) if the fence is unusable or mismatched, including
  default/null fields; never silently fall back to regular prepare.
- [ ] Before journal locks in the SAME preparation transaction, lock the exact inbox row via
  TelegramInboxLockedRow.LoadForUpdateAsync; revalidate using TelegramInboxBoundVerification
  with identity resolver from this scope. Check original vs fresh via ordinary validation:
  exact owner/actor, identity link, live lease token/version/deadline, unchanged text, sender,
  private chat, non-slash, bot, positive update/message IDs. Also require requested journal
  identity matches this fresh row: bot key ordinal, invariant decimal chat string, private
  ThreadKey=null, correlation=inbox GUID, update and Telegram message IDs. Never trust model
  fields for transport identity. Recheck identity and fence after waits immediately before
  returning an existing entry or committing either write (incl alias). Use TryCommitBeforeAsync
  with inbox deadline for both writes, no entry on expired/rolled-back transaction. Dispose
  row/transaction on all paths. Preserve winner replay, dedup/conflict, cancellation and
  exception semantics. No command, external send or journal claim in this transaction.
- [ ] Behavioral RED first. Offline tests cover valid projection and every mismatch including
  changed update/text, slash, invalid bind, zero update and foreign identity. Add real PG tests
  using existing fixtures for successful fresh+replay, expired/reclaimed lease, changed access,
  no journal or alias leak on rejection, late expiry rollback; keep previous checks. No PG
  execution here (no schema change); compile PG tests offline and report deferred coverage.
- [ ] ./scripts/run-task-gates.ps1 -Phase baseline -OutDir .artifacts/p3tg/red -FocusedProject infra -FocusedFilter 'FullyQualifiedName~TelegramReceiptPreparationFence|FullyQualifiedName~TelegramInboxBound' -SkipFull
- [ ] ./scripts/run-task-gates.ps1 -Phase final -OutDir .artifacts/p3tg/final -FocusedProject infra -FocusedFilter 'FullyQualifiedName~Telegram|FullyQualifiedName~InventoryReceipt'
- [ ] Retain evidence, concise report with commands, RED, TRX, timings/CPU, limitations and
  tests_final. All writes and commands stopped before RESULT; scripted wait.
