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
