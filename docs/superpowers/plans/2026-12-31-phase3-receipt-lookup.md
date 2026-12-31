# P3-RECEIPT-LOOKUP — resolve receipt evidence independently before proposing

Base 9f8f071 on feat/telegram-ai; no feature forks or merges to main. Per user Sol owns only
.artifacts/p3-receipt-lookup-sol/ as scratch; Gemini owns shared P3-RECEIPT-TELEGRAM.
Codex integrates after joint stop before the next pair. No shared commands, file edits,
Git state changes, mailbox, network or credentials. Read base sources with git show only.
AGENTS + handoff, test-first, architecture, csharp, verification and review-and-cleanup.
Roadmap §3 assistant must never use model-chosen IDs to authorize a purchase. No change
to client contracts, domain, DI, LLM, runtime or persistence.

Integration paths only (by Codex):
- server/src/BrewBotApp.Application/Communication/Recovery/InventoryReceiptIntent.cs (existing)
- server/tests/BrewBotApp.Application.Tests/Communication/Recovery/InventoryReceiptLookupTests.cs
- docs/superpowers/reports/2026-12-31-phase3-receipt-lookup-sol.md

- [ ] Add public static Task<InventoryKnownIngredient?> ResolveAsync(string? text,
  ICanonicalIngredientQueries queries, CancellationToken cancellationToken = default)
  to InventoryReceiptIntent. Share one private parse of the exact same bounded purchase
  grammar and normalization as Matches. No synthetic arguments, model-derived names or IDs.
  Retain all intent tests. No search on unsupported verb/unit/amount/precision/name/shape.
  Never use raw multi-clause text as a query; only the bounded parsed name. Ambiguity in
  the grammar must not lead to mutation: Matches still required after any lookup.
- [ ] Query once via existing SearchAsync, Text=extracted name, unfiltered active only,
  offset 0, limit 2. Only accept a successful consistent page for that same query (no
  unrelated filters, no inactive, exact pagination); Unique, TotalRows=1, HasMore=false,
  exactly one active item with nonempty ID, supported non-null kind via existing
  InventoryToolDefinitions.AllowedIngredientKinds, matching explicit noun if present,
  and exact name (OrdinalIgnoreCase; no alias/fuzzy match). Use actual catalog casing.
  Otherwise return null. Propagate cancellation including post-query and infrastructure
  exceptions. This method supplies evidence only, never permission or execution.
- [ ] Real RED then GREEN in scratch like previous task, with accepted snapshots of query
  types/grammar, existing intent tests and new tests: narrow seed, variants, case, paging,
  cancellation, access denied, malformed pages, false unique, ambiguity, unrelated results,
  unknown kinds, wrong name or noun, inactive, invalid or excessive input. Assert no second
  lookup or query for malformed syntax. Include report, commands, TRX, CPU, durations,
  limitations and confirm all stopped. Codex will run repository final gates with focused
  InventoryReceipt after integration.
