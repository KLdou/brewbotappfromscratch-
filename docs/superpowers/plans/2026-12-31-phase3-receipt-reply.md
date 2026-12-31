# P3-RECEIPT-REPLY — deterministic Russian confirmation of a committed receipt

Base 4077552 on feat/telegram-ai. Per user Gemini owns shared P3-RECEIPT-ACK. Native Sol owns only
.artifacts/p3-receipt-reply-sol/ scratch, including its isolated offline build outputs. Codex
integrates after joint stop directly in the same branch. No shared builds, shared source reads,
Git state changes, mailbox, network, provider, database or credentials. Read base snapshots only
via git show. AGENTS, handoff, test-first, architecture, csharp, verification, review-and-cleanup.
Roadmap §3: never report a write based on model prose or before durable success.

Codex integration paths:
- server/src/BrewBotApp.Application/Communication/Recovery/InventoryReceiptConfirmation.cs
- server/tests/BrewBotApp.Application.Tests/Communication/Recovery/InventoryReceiptConfirmationTests.cs
- docs/superpowers/reports/2026-12-31-phase3-receipt-reply-sol.md

- [ ] Implement public static string? InventoryReceiptConfirmation.TryFormat(Guid expectedInboxId,
  string? originalText, InventoryReceiptRecoveryResult? result) for the narrow private receipt
  flow only. Require exact nonempty correlation, nonempty EntryId, ReadyForOutbox only, neither
  delivery flag, no error, PreparedArguments and Receipt. Nonempty OperationId, InventoryItemId
  and InventoryTransactionId, non-default UTC commit timestamp. Verify amount and canonical
  unit against InventoryReceiptQuantity.TryNormalize on persisted arguments (e.g. 1 kg -> 1000 g).
  Require nonempty canonical ID and original text evidence; reuse InventoryReceiptIntent.Matches
  against the stored name and ID. For this dedicated flow require the known
  canonical kind persisted from trusted selection (InventoryToolDefinitions.AllowedIngredientKinds).
  The future orchestrator must explicitly supply the trusted kind when binding a proposal that
  omits it, after validating the original proposal. No new grammar, raw
  echo, provider, config, I/O, domain or DI changes. Invalid state -> null, never a fake success.
- [ ] Return e.g. "Записано на склад: Pilsner — 1 кг." referencing persisted parameters,
  Russian г/кг/мл/л, decimal comma without trailing zeros or scientific notation, independent
  of culture. Identical output for successful replay and initial execution. No IDs/keys, dates,
  totals, markup, diagnostics or free-form model text. Not an authorization mechanism; caller
  must validate trusted route/owner and recheck before staging.
- [ ] Behavioral RED then GREEN isolated offline harness with snapshots of actual contracts,
  exact trusted seed and variants including hops, fractional and replayed, culture independence,
  changed or missing text, substituted/malformed parameters, normalized quantity mismatch,
  malformed success/other outcomes, flags and secret leakage checks. Report commands/results,
  TRX, CPU, elapsed, limitations; stop all commands/writes. Codex integrates and runs repository
  final gates with focused InventoryReceipt after Gemini also stops.
