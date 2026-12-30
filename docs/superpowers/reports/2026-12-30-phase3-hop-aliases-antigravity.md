# ER-HOP-ALIASES — Antigravity Report

- **Task:** `ER-HOP-ALIASES` (`S2-042.01`, `feat/telegram-ai`)
- **Plan:** `docs/superpowers/plans/2026-12-30-phase3-hop-aliases.md`
- **Outcome:** `completed`
- **tests_final:** `true` (all final offline gates passed on unchanged final source/test/doc inputs; only this report and mailbox were written afterward)

## Changed Files

- `server/src/BrewBotApp.Application/Inventory/Matching/InventoryPackageMatchEvaluator.cs` — compared recognized `Hop` forms via shared `BrewSessionHopForm.Parse` in `CompareForm` (`ComputeDifferences`) and in `PackagePropertySignature` (`HaveDifferingPhysicalProperties`), preserving raw `Form` strings for display/differences and existing unknown/missing/non-hop semantics, ranking, reservations, calculations, and DTOs.
- `server/tests/BrewBotApp.Application.Tests/Inventory/InventoryMatchingQueriesTests.cs` — added behavioral TDD coverage via `InventoryMatchingQueries` + real `BrewRecipeAndBatchCalculator` for `WholeLeaf`/`WholeCone` (single and multi-package, unchanged 20 g), alias families (`Pellet`/`Pellets`, `Plug`/`Plugs`, `Whole`/`Whole Leaf`/`Cone`/`Cones`/`Leaf`), distinct `Plug` vs `Pellet` even when amounts round alike (`0.05 g`), raw difference preservation, unknown/missing forms, and non-hop (`Malt`) controls.
- `docs/agent-tools/inventory/package-matching.md` — documented recognized `Hop.Form` alias equivalence and selection/difference behavior in Russian.
- `docs/superpowers/reports/2026-12-30-phase3-hop-aliases-antigravity.md` — this report.

## Verification Evidence

Environment (`env.txt`): `CPU_COUNT=16`, `CONFIG=Release`, `MAX_CPU_COUNT=0`, `MAX_PARALLEL_THREADS=0`, `PS_VERSION=5.1.26100.9168`.

### Behavioral RED
- Command: `./scripts/run-task-gates.ps1 -Phase baseline -OutDir .artifacts/eralias/red2 -FocusedProject app -FocusedFilter 'FullyQualifiedName~InventoryMatching' -SkipFull`
- `build`: PASS (warnings=0, errors=0, elapsed=12.81s, exit=0)
- `focused` (`InventoryMatching`): FAIL (passed=33, failed=7, skipped=0, executed=40, elapsed=3.48s, exit=1) — 7 intended behavioral failures (`HasDifferingSameCanonicalProperties` false and spurious `Form` differences for `WholeLeaf`/`WholeCone` and `Pellet`/`Plug`/`WholeLeaf` aliases). First failure: `MatchPackagesAsync_HopForm_alias_families_match_without_difference_or_choice(refForm: "Plug", pkg1Form: "Plugs", pkg2Form: " plugs ")` (`Assert.False()` failed); log `.artifacts/eralias/red2/focused.log`.
- Retained evidence: `.artifacts/eralias/red2/summary.json`, `.artifacts/eralias/red2/trx-focused/focused.trx`, per-step `.log`/`.exit`/`.elapsed`.

### Final Gates (`tests_final=true`)
- Command: `./scripts/run-task-gates.ps1 -Phase final -OutDir .artifacts/eralias/final -FocusedProject app -FocusedFilter 'FullyQualifiedName~InventoryMatching'`
- `diff-check` / `diff-check-staged` / `git-status`: PASS (0.25s / 0.21s / 0.21s, exit=0)
- `build` (Release `-m`): PASS (warnings=0, errors=0, elapsed=36.52s, exit=0)
- `focused` (`Application.Tests`, `FullyQualifiedName~InventoryMatching`): PASS (passed=40, failed=0, skipped=0, executed=40, elapsed=3.07s, exit=0)
- `app` (`Application.Tests`): PASS (passed=1885, failed=0, skipped=0, executed=1885, elapsed=4.71s, exit=0)
- `infra` (`Infrastructure.Tests`): PASS (passed=3824, failed=0, skipped=0, executed=3824, elapsed=65.02s, exit=0; concurrent wall=65.01s)
- Retained evidence: `.artifacts/eralias/final/summary.json`, `.artifacts/eralias/final/env.txt`, `.artifacts/eralias/final/git-status.txt`, `.artifacts/eralias/final/trx-focused/focused.trx`, `.artifacts/eralias/final/trx-app/app.trx`, `.artifacts/eralias/final/trx-infra/infra.trx`, and all per-step `.log`/`.exit`/`.elapsed`.

## Limitations, Pending Checks & Cleanup

- Offline verification only; live PostgreSQL `inventory.matching` GET check is deferred to Codex after handoff per assignment.
- Pre-commit C# formatting (`csharpier`) was not run (handled at pre-commit by Codex).
- Cleanup: removed initial compile-error attempt folder `.artifacts/eralias/red` (missing `IsUnknownOnReference`/`IsUnknownOnCandidate` property names in test assertions); retained `.artifacts/eralias/red2` and `.artifacts/eralias/final` for Codex review. No commits created; no DB or external resources created.
- **Stop confirmation:** all task edits, builds, and test commands have stopped prior to publishing `RESULT`.
