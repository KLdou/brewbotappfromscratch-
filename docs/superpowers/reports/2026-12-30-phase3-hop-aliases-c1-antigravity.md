# ER-HOP-ALIASES-C1 — Antigravity Report (Correction 1)

- **Task:** `ER-HOP-ALIASES-C1` (`S2-042.01`, `feat/telegram-ai`, correction round `1`)
- **Plan:** `docs/superpowers/plans/2026-12-30-phase3-hop-aliases.md`
- **Outcome:** `completed`
- **tests_final:** `true` (all final offline gates passed on unchanged final source/test/doc inputs; only this report and mailbox were written afterward)

## Changed Files

- `server/src/BrewBotApp.Application/Inventory/Matching/InventoryPackageMatchEvaluator.cs` (+44/-13 vs HEAD) — simplified `CompareForm` to skip `CompareString` only when both `Hop` forms parse to the same known `HopForm`, otherwise delegating directly to `CompareString`; replaced dual signature fields with a single `string? Form` populated via `NormalizeFormForSignature` (parsed enum name for recognized `Hop` forms, unchanged raw value otherwise). Parser and original display/difference strings are intact.
- `server/tests/BrewBotApp.Application.Tests/Inventory/InventoryMatchingQueriesTests.cs` (+156/-2 vs HEAD) — compacted tests to a shared `MatchByFormsAsync` fixture helper plus two `[Theory]` suites and one `[Fact]` without dropping any control cases: single/multi `WholeLeaf`/`WholeCone` (unchanged 20 g), alias families (`Pellet`/`Pellets`, `Plug`/`Plugs`, `Whole`/`Whole Leaf`/`Cone`/`Cones`/`Leaf`), distinct `Plug` vs `Pellet` when amounts round alike (`0.05 g`), raw difference preservation, unknown/missing `Form` controls (`Cryo`/`cryo`, null ref, null candidate), and non-hop (`Malt`) control.
- `docs/agent-tools/inventory/package-matching.md` (+1/-0 vs HEAD) — shortened the Russian `Hop.Form` note.
- `docs/superpowers/reports/2026-12-30-phase3-hop-aliases-c1-antigravity.md` — this report.

## Verification Evidence

Environment (`env.txt`): `CPU_COUNT=16`, `CONFIG=Release`, `MAX_CPU_COUNT=0`, `MAX_PARALLEL_THREADS=0`, `PS_VERSION=5.1.26100.9168`.

### Frozen Behavioral RED (reused per Correction 1)
- Reused verified `.artifacts/eralias/red2` (7 intended behavioral failures out of 40 tests in `InventoryMatching`; exit=1); no stub or revert.

### Final Gates (`tests_final=true`)
- Command: `powershell -NoProfile -NonInteractive -File scripts/run-task-gates.ps1 -Phase final -OutDir .artifacts/eraliasc1/final -FocusedProject app -FocusedFilter 'FullyQualifiedName~InventoryMatching'`
- `diff-check` / `diff-check-staged` / `git-status`: PASS (0.24s / 0.21s / 0.22s, exit=0)
- `build` (Release `-m`): PASS (warnings=0, errors=0, elapsed=36.73s, exit=0)
- `focused` (`Application.Tests`, `FullyQualifiedName~InventoryMatching`): PASS (passed=45, failed=0, skipped=0, executed=45, elapsed=3.09s, exit=0)
- `app` (`Application.Tests`): PASS (passed=1890, failed=0, skipped=0, executed=1890, elapsed=4.73s, exit=0)
- `infra` (`Infrastructure.Tests`): PASS (passed=3824, failed=0, skipped=0, executed=3824, elapsed=68.36s, exit=0; concurrent wall=68.35s)
- Retained evidence: `.artifacts/eraliasc1/final/summary.json`, `.artifacts/eraliasc1/final/env.txt`, `.artifacts/eraliasc1/final/git-status.txt`, `.artifacts/eraliasc1/final/trx-focused/focused.trx`, `.artifacts/eraliasc1/final/trx-app/app.trx`, `.artifacts/eraliasc1/final/trx-infra/infra.trx`, and all per-step `.log`/`.exit`/`.elapsed`.

## Limitations, Pending Checks & Cleanup

- Offline verification only; live PostgreSQL `inventory.matching` GET check remains owned by Codex after handoff.
- Pre-commit C# formatting (`csharpier`) was not run (handled at pre-commit by Codex).
- Cleanup: no temporary files, commits, DBs, or external resources created; retained `.artifacts/eralias/red2` and `.artifacts/eraliasc1/final`.
- **Stop confirmation:** all task edits, builds, and test commands have stopped prior to publishing `RESULT`.
