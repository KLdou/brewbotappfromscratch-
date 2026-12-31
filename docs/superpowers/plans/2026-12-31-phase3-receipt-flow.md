# P3-RECEIPT-FLOW — Application policy for verified private inventory text

Base 88ab647 on feat/telegram-ai. Per user Gemini owns shared P3-RECEIPT-FENCE. Native Sol owns
only .artifacts/p3-receipt-flow-sol/ scratch including isolated offline build outputs. Codex
integrates after joint stop directly in one branch. No shared builds or source reads, Git state
changes, mailbox, network, provider, database or credentials. Read only accepted snapshots via
git show. AGENTS, handoff, test-first, architecture, csharp, verification, review-and-cleanup.
Roadmap §3: only one unambiguous authorized purchase can be journaled after metered proposal;
never replan a durable intent. This is the opt-in private receipt endpoint only, not DI.

Codex integration paths:
- server/src/BrewBotApp.Application/Communication/Recovery/InventoryReceiptFlow.cs
- server/tests/BrewBotApp.Application.Tests/Communication/Recovery/InventoryReceiptFlowTests.cs
- docs/superpowers/reports/2026-12-31-phase3-receipt-flow-sol.md

- [ ] Add public InventoryReceiptFlow in Recovery; inject IApplicationActorContext,
  IInventoryReceiptExecutionCoordinator, ICanonicalIngredientQueries and a narrow proposal-only
  delegate matching InventoryTextTurnHandler.ProposeAsync (no HandleAsync or direct adapter).
  Async API accepts InventoryVerifiedTurnEnvelope, InventoryReceiptIdentity, InventoryTurnControls
  (inventory, canonical, writes enabled; server supplies budgets but no key), cancellation.
  Return a typed decision: defer (no reply), ordinary read-only fallback (caller may run existing
  read-only handler ONCE; only if nothing was proposed), safe unlinked deterministic reply, or
  confirmed plain text with linked EntryId. No model text reaches a decision.
- [ ] Check empty/invalid IDs, exact owner + CanMutateDomain, verified active/allowed text,
  nonempty non-slash text, null trusted context, exact bot/chat/main scope (private canonical
  invariant positive Int64 chat and null route thread), positive update/message, matching
  correlation, positive budgets/enabled groups and null caller key; otherwise defer, no calls.
  Honor cancellation throughout; fail closed on actor drift, including across awaits.
- [ ] ALWAYS RecoverForOutboxAsync for trusted actor & exact lookup before catalog/model.
  Only a clean initial NotFound can proceed. On ReadyForOutbox require non-null
  InventoryReceiptConfirmation.TryFormat result; return that text and linked EntryId only.
  On genuine ExecutionFailed (matching nonempty entry + correlation and error, no receipt or
  delivery flags) return generic safe unlinked failure. All other outcomes incl malformed,
  busy, stale, unknown, persistence failure -> defer. No model, catalog or retries on recovery.
- [ ] On clean miss use InventoryReceiptIntent.ResolveAsync with original text. No match ->
  ordinary read-only fallback (caller cannot write). Exact known selection -> propose once with
  KnownIngredientTurnSelection bound to current owner/scope and key "telegram-receipt:" +
  inboxId.ToString("N"). Respect input budgets. Only a matching ReceiptProposed with matching
  correlation, no committed receipt, errors or reply, and InventoryReceiptIntent.Matches
  may go to ExecuteForOutboxAsync. Preserve amount/unit and canonical ID; take trusted exact
  name and kind even if proposal omitted kind. Never execute on changed/injected parameters.
  Invalid proposal, free prose, or no proposal after calling model -> deterministic safe
  unlinked clarification, never second turn or raw output. Invalid actor/correlation -> defer.
  Same delivery policy for execution as recovery, including NotFound after execution -> defer.
- [ ] Isolated RED/GREEN offline harness with snapshots of actual contracts and helpers. Test
  evidence incl winning seed, replay, missing kind, hostile proposal/prose, mismatches, identity
  drift, no-match, no double model, every recovery branch incl dirty miss, and cancellation.
  Report commands/results, TRX, CPU, elapsed, limitations; stop commands and writes. Codex runs
  repository final gates focused InventoryReceipt after Gemini also stops.
