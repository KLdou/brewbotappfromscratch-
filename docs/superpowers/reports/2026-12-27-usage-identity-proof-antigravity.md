# P2-USAGE-IDENTITY-PROOF — Antigravity Report

- Task: `P2-USAGE-IDENTITY-PROOF` (sequence `793 -> 794`, baseline `15a7905`, branch `feat/application`)
- Mode: Paired file mode (`tests_final: true`), test-only extension; no production, P3 refactoring, DB, integration, settings, Git index, or commit changes.
- Rules checked: `AGENTS.md`, `GEMINI.md`, `docs/agent-file-protocol.md`, `docs/agent-rules/verification.md` (unchanged from `7e2dead`).

## Files changed (exact allowlist)
- `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewSessionUsageIngredientIdentityTests.cs` (`+332/-1`):
  - Added `AssumedAvailable_rejects_seeded_foreign_or_stale_revision_PlanIngredientId_and_accepts_own_frozen_line` theory (`missing`, `foreign-owner` with own plan/revision, `other-plan` for same owner, `previous-revision` on same plan); explicitly asserts fixture distinctions, requires `NotFound("PlanIngredientId")`, unchanged session version (`1`), and empty ops/usages/revisions/transactions/allocations/audits/events/calculations. Positive control on own frozen line (`saltPlanIngId`) with the same valid inputs commits stock-free. Existing missing-ID case retained.
  - Preserved A record -> ordinary edit -> all-null B snapshot chain (`MassFraction`, no `Weight` fixture) and explicit-null/replay coverage; added explicit `Assert.Equal("MassFraction", recA.Value!.Usage!.ConcentrationBasis)` at creation alongside existing edit (`MassFraction`) and B (`null`) assertions.
  - Added `Package_replacement_isolates_alpha_acid_loss_from_known_hop_form_in_auto_recalculation` theory (`provideExplicitAlphaAcid`: `false` and `true`). Both start from A (`WholeLeaf`, `12%` AA, `30g` -> `41.52` IBU) and replace with B (`WholeLeaf`, `null` AA, same mass and timing; AA override is the only material difference). When `false`, asserts persisted `CalculationUsageInputRow` references B's exact `RevisionId`, `EffectiveAlphaAcidPercent == null`, source `"Unknown"`, `USAGE_ALPHA_ACID_MISSING:<usageBId>`, no `USAGE_HOP_FORM_UNKNOWN`, and `Ibu == null`. When `true`, asserts B's `RevisionId`, `12m`, source `"Snapshot"`, neither missing code, and `41.52` IBU.
- `docs/superpowers/reports/2026-12-27-usage-identity-proof-antigravity.md` (this report).

## Verification (logical CPUs: `16`, concurrency: `MaxCpuCount=0 xUnit.MaxParallelThreads=0`, `.artifacts/usage-identity-proof-793/final/`)
- Style/format (`tool restore`, `dotnet format style --diagnostics IDE0011 IDE0009 IDE1006`, `dotnet csharpier format .`, `./scripts/check-code-style.ps1`, `git diff --check`, `git status --short`): exit `0`, `81.2s`, `style.log` / `style.exit`.
- Build (`dotnet build server/BrewBotApp.slnx -c Release -m`): exit `0`, `14.53s`, `0 Warning(s) | 0 Error(s)`, `build.log` / `build.exit`.
- Assigned focused filter note: `BrewSessionUsageIngredientIdentityTests.cs` is declared as `public sealed partial class BrewSessionUsageAutoRecalculationTests`, so the exact plan filter `FullyQualifiedName~BrewSessionUsageIngredientIdentityTests` matched `0` tests (`focused-assigned.log` / `focused-assigned.exit`, exit `0`, `3.3s`, `trx-focused-assigned/Kanstantsin_DESKTOP-GC5CBVH_2026-12-27_22_38_28_net10.0.trx`).
- Actual focused (`Infrastructure.Tests`, `--filter "FullyQualifiedName~BrewSessionUsageAutoRecalculationTests"`): exit `0`, `18.02s`, `total=48 executed=48 passed=48 failed=0 error=0 notExecuted=0`, `focused.log` / `focused.exit` / `trx-focused/Kanstantsin_DESKTOP-GC5CBVH_2026-12-27_22_38_37_net10.0.trx`.
  - Confirmed in focused TRX (`Passed`): all 4 `AssumedAvailable_rejects_seeded_foreign_or_stale_revision_PlanIngredientId_and_accepts_own_frozen_line` cases, `Package_replacement_uses_replacement_properties_including_nulls_without_inheriting_old_package_while_ordinary_edit_retains_A`, and both `Package_replacement_isolates_alpha_acid_loss_from_known_hop_form_in_auto_recalculation` cases (`False`/`True`).
- Concurrent `Application.Tests`: exit `0`, `4.39s`, `total=1304 executed=1304 passed=1304 failed=0 error=0 notExecuted=0`, `app.log` / `app.exit` / `trx-app/Kanstantsin_DESKTOP-GC5CBVH_2026-12-27_22_38_51_net10.0.trx`.
- Concurrent `Infrastructure.Tests`: exit `0`, `201.82s`, `total=3235 executed=3235 passed=3235 failed=0 error=0 notExecuted=0`, `infra.log` / `infra.exit` / `trx-infra/Kanstantsin_DESKTOP-GC5CBVH_2026-12-27_22_38_52_net10.0.trx`.
- Concurrent wall time: `203.92s` (`concurrent.wall`, via `Start-Job` with explicit `$LASTEXITCODE` files).

## Notes, cleanup & handoff
- `tests_final`: `true` (all final assigned checks passed with explicit exit `0` on unchanged final inputs).
- No artificial RED performed per plan; no production defects found.
- Limitations / unselected checks: offline fake-session tests only; PostgreSQL/integration suites not selected.
- Evidence retained under `.artifacts/usage-identity-proof-793/final/` through review; no pre-existing untracked files touched.
- Confirmation: all task writes and commands have stopped.

## Codex acceptance 796
Reviewed seeded owner/plan/revision and isolated AA controls. Gemini tests_final=true before Codex fixture correction. Verified Release build + runner exits 0 TRX App 1304/0/0 Infra 3235/0/0 actual focused 48/0/0 (excluded zero-match file filter). Codex corrected previous/current revision numbers 1/2 for CHECK >=1 and shared source version. Tool restore/style format/CSharpier/style script/diff check all passed; Release -m 6.57s 0 warnings/errors. Infrastructure Release --no-build --filter FullyQualifiedName~AssumedAvailable_rejects_seeded_foreign_or_stale_revision_PlanIngredientId with same parallel settings: 8.83s exit 0 TRX 4 executed/passed, no skips/failures. No Codex full rerun.
Removed scoped usage-identity-proof-793 and usage-identity-proof-796 evidence after review.
