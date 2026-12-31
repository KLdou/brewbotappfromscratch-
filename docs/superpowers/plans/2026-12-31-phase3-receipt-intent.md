# P3-RECEIPT-INTENT — conservative evidence gate for an immediate private receipt

Base 7388fdb, Sol native parallel with Gemini P3-RECEIPT-BRIDGE per user. Codex owns integration,
HEAD, acceptance. Sol owns ONLY ignored .artifacts/p3-intent-sol/ during parallel development.
No shared builds, Git state edits, linked checkout, worktree or mailbox edits. Gemini owns other
files. Use git show 7388fdb:path for contracts; never inspect partial source.
Future integration (by Codex after both stop): server/src/BrewBotApp.Application/Communication/
Recovery/InventoryReceiptIntent.cs, server/tests/BrewBotApp.Application.Tests/Communication/
Recovery/InventoryReceiptIntentTests.cs, docs/superpowers/reports/2026-12-31-phase3-receipt-intent-sol.md.
AGENTS + handoff, architecture, test-first, csharp, verification, review-and-cleanup. Roadmap §3,
existing InventoryKnownIngredient, InventoryReceiptArguments. Pure helper, no change to command
contract or catalog. Not an NLP parser, user consent for other operations, or authorization:
callers must independently check access, context freshness, and domain constraints.

- [ ] Public static InventoryReceiptIntent.Matches(string? text, InventoryKnownIngredient? known,
  InventoryReceiptArguments? proposal) : bool. Only true for an entire unambiguous affirmative
  purchase in this narrow Russian subset: Купил/Купила/Купили positive amount, supported g/г,
  kg/кг, ml/мл, l/л, optional exact kind noun солода=Malt or хмеля=Hop, exact trusted single
  ingredient name. Ordinary spaces, optional space between number/unit, outer spaces and
  optional one terminal period, ordinal case insensitive text. Amount ASCII digits with optional
  comma/dot and 1..6 fractional digits, no sign, leading zeros (except 0.x), exponent or rounding.
  Honor existing InventoryReceiptQuantity.TryNormalize bounds. No unit conversion in matching:
  exact proposal amount and corresponding canonical unit code, original name equals known name,
  ID is same nonempty, kind equals known kind if supplied (noun requires trusted kind),
  no inferred purchase date. Conservative bounded name tokens letters/digits and internal
  hyphens, space-separated, no punctuation, controls, line breaks, confusables normalization,
  extra clauses or alternatives. Reject null/blank/oversized, ambiguous or unsupported inputs.
  Negative means no automatic write, not a denial of the user's intent. No domain calls.
- [ ] Test actual seed, hops/decimal/unit variants, bounds/cultures, no quantity/unit,
  negative, question, quotation, correction, future/conditional, extra commands, prompt
  injection, duplicate item, ID/name/kind/date/unit/amount substitutions, precision and
  overflow, non-ASCII digits, invisible separators. No culture-sensitive numeric parsing.
- [ ] Test-first in an isolated offline .artifacts/p3-intent-sol/ harness only: use accepted
  source snapshots via git show (UTF8), repo-pinned xunit and SDK from local cache; isolate
  outputs, no changes to shared props/lockfiles. Record real behavioral RED against stub,
  then GREEN. No DB or provider. Report commands/results/duration and scope limitations.
  Stop writes/commands before return. Codex integrates exact source and tests only after
  joint stop, runs repo gates -Phase final -OutDir .artifacts/p3intent/final -FocusedProject app
  -FocusedFilter 'FullyQualifiedName~InventoryReceipt' before acceptance.
