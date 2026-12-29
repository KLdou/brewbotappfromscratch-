# Phase 3 — first provider-independent tools, acceptance contract

Baseline 3ef2cb8, feat/telegram-ai. Reconcile the text audit before assignment.
Sources: section 3 of docs/planning/2026-10-07-roadmap.md, docs/architecture/2026-10-07-system-design.md
318–358, docs/agent-tools/inventory/{stock-summaries,package-history,receipt}.md.
Prepare offline only. This does not authorize a live endpoint, database operation or provider.

## Boundary

Inventory is the first group, not the default set of tools for every turn.
Use a provider-independent typed port. Do not put Telegram types, JSON parsing, model clients,
retries or persistence in inventory services. Keep all existing DTOs and interfaces unchanged.
Construct task-specific typed arguments from the reviewed card, with no UserId, rights, confirmation
or key. Server supplies IApplicationActorContext and passes invocation metadata separately.
No service locator or application call by untrusted method name. No provider or SDK dependency.

## P3-INVENTORY-PORT — first implementation after audit

Allowed files only:
- server/src/BrewBotApp.Application/Communication/Tools/Inventory/{IInventoryToolAdapter,InventoryToolAdapter,InventoryReceiptArguments}.cs
- server/src/BrewBotApp.Infrastructure/DependencyInjection.cs (one scoped binding only)
- server/tests/BrewBotApp.Application.Tests/Communication/Tools/Inventory/{InventoryToolAdapterTests,RecordingInventoryServices}.cs
- docs/superpowers/reports/2026-12-30-phase3-inventory-port-antigravity.md

Expose typed GetDetailedAsync(InventoryDetailedQuery, CancellationToken),
ListPackageHistoryAsync(InventoryPackageHistoryQuery, CancellationToken) and
RecordReceiptAsync(InventoryReceiptArguments, string idempotencyKey, CancellationToken).
Return the corresponding unchanged async Application result (never shorten an error to success).
Use IInventoryQueries, IInventoryPackageQueries, IInventoryReceiptCommands and IApplicationActorContext.
Check access before executing, no duplicated validation of brewing rules. Use existing failure shapes.
InventoryReceiptArguments mirrors RecordInventoryReceiptCommand minus IdempotencyKey.
No tool schema exposes server metadata. No activation for actual Telegram writes until durable recovery.

RED first, using recording interface doubles, not a second inventory implementation. Match calls,
objects and cancellation tokens, not just replies. Freeze independently created expected values:
1. Use a nonempty canonical ID in IngredientIdentity, include an additional kind-only filter,
   nondefault archive/empty flags and a nonzero page. Exactly GetDetailedAsync, preserve order,
   returned quantities, query and HasMore. Empty filters mean all, not failure.
2. Two distinct packages for one canonical ingredient. B selected; require the actual ID B and
   nondefault pagination at ListPackageHistoryAsync. Propagate not-found for an inaccessible ID;
   do not fallback to A or infer an owner. Query failure stays failure.
3. Submit Pilsner, 1 kg, explicit canonical ID, kind and date; capture all command fields including
   stable server key. Return 1000 g from the stub with distinct operation, item and transaction IDs;
   pass through WasReplayed on replay and preserve error on failure. A replayed result from a
   double proves propagation only. Also test optional nulls and original punctuation.
4. Empty actor: neither query nor receipt service called. Read-only actor: reads work, receipt
   denied without calling the command. Pre-cancelled token: no calls. Validate trustworthy metadata
   is required before invoking a write. Do not interpret invalid quantities as a default amount.
5. Constructor injection and scoped lifetime. No changes to existing clients or registrations.

Required rules: handoff, test-first, architecture, csharp, verification, review-and-cleanup.
Use scripts/run-task-gates.ps1 with -FocusedProject app -FocusedFilter
'FullyQualifiedName~InventoryToolAdapterTests', baseline -SkipFull, final full Release.
Separate fresh subdirectories under .artifacts/p3inventoryport. No PG. Provide actual RED reason,
final TRX, summary, commands, durations, limitations and tests_final per verification.md.
No unrelated changes, commits or external calls.

## Follow-on slices, not part of port assignment

- Strict provider-neutral schema registry: explicit inventory names only, no group loaded → no
  definitions. Reject unknown or duplicate properties, model-supplied actor/key, malformed UUID
  and missing units before execution. Preserve errors and distinguish no call from failed call.
  Record proposal and actual call separately. No unbounded tool loop or exposed dispatcher.
- Scripted model and fake transport run the five pilot cases through the same handler and registry.
  A new KG clarification after a missing quantity must work without asking for the ingredient again.
  Add two-package switch, an inaccessible package, a forbidden write and a send retry.
- Gate real mutation on identity, deduplication, replay and durable delivery checks. Before live
  testing resolve provider, costs and separate database authorizations. No choosing a model,
  default spend, quota window, TTL policy or retention period here.
