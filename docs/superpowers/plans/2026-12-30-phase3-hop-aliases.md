# ER-HOP-ALIASES — S2-042.01

Antigravity, feat/telegram-ai. Follow AGENTS.md, handoff, test-first, architecture, C#,
verification and review-and-cleanup. Only these files:

- server/src/BrewBotApp.Application/Inventory/Matching/InventoryPackageMatchEvaluator.cs
- server/tests/BrewBotApp.Application.Tests/Inventory/InventoryMatchingQueriesTests.cs
- docs/agent-tools/inventory/package-matching.md (Russian)
- docs/superpowers/reports/2026-12-30-phase3-hop-aliases-antigravity.md

Verified against 345d91ead17d and current branch: raw form comparison can contradict the
shared BrewSessionHopForm parser already used for quantities. Implement independently,
no patch application. Compare recognized Hop forms by parsed value for reference differences
and same-canonical physical signature. Preserve original strings for display/differences,
existing unknown/missing and non-hop semantics, ranking, reservations, calculations and DTOs.
No changes to parser, catalog, persistence, adapters or other contracts.

Behavioral RED first via real query/evaluator and calculator: otherwise identical WholeLeaf
vs WholeCone (also multiple packages) no spurious difference or choice, unchanged 20 g;
alias family controls including Pellets/Plug variants. Distinct Plug and Pellet remain
distinct even when amounts round alike. Check raw differences, unknown/missing and non-hop
controls. Document selection behavior in card. Run scripts/run-task-gates.ps1 -Phase baseline
-OutDir .artifacts/eralias/red -FocusedProject app -FocusedFilter 'FullyQualifiedName~InventoryMatching'
-SkipFull then same focus -Phase final -OutDir .artifacts/eralias/final without -SkipFull.
Report RED, final tests_final evidence, limitations and cleanup. Offline only; Codex owns
inventory.matching GET after handoff. No commits. Stop all writes and commands before RESULT;
continue file wait.

## Correction 1 — keep the fix small

Reviewed red2 (7 failing) and final (40 passing). Behavior is on target but 584 test
lines and duplicated difference construction are excessive for this local fix.
Use a shared small fixture helper and theory rows rather than repeating query setup;
aim for roughly 120–170 added test lines without dropping control cases. For production,
skip CompareString only when both parse to the same known Hop form; otherwise reuse it.
Use one compact normalized key for the signature (parsed name or unchanged raw value,
only for Hop). Keep the parser and original strings intact. Shorten the card.
Reuse verified red2 as frozen RED; no stub or revert. Same final gates in
.artifacts/eraliasc1/final. Report in docs/superpowers/reports/2026-12-30-phase3-hop-aliases-c1-antigravity.md.
