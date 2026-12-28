# P2-ADAPTATION-32 — Adaptation and Preview Boundaries (Antigravity)

- **Task ID:** `P2-ADAPTATION-32` (session `84eb78fe-8fae-4c6a-a9f1-f0de146f2c16`, base `feat/application` at `19338f0`)
- **Outcome:** `completed`
- **`tests_final`:** `true` (no code, test, build-input, config, or fixture edits after `.artifacts/adapt32/final-v2`)
- **Commands/writes stopped:** `true`

## Per-ID Findings Validation (`ExternalReview/brewbot-review-1b936fc63840.md`)

- **32.1 — Confirmed:** When `ScaleRecipe` explicitly rejects scaling (`hasScalingError = true`, e.g., Whirlpool 101 °C), `BrewPlanAdaptationQueries` preserved `source.Ingredients[i].Amount` in `adaptedAmounts[i]` but still passed it through `RoundAdaptedAmount` (clamping `0.004 g` to `0.01 g`), causing a spurious `0.006 g` shortfall against `0.004 g` stock.
- **32.2 — Confirmed:** Both `BrewPlanAdaptationQueries.ComputeSummaryTargets` and `RecipePreviewQueries.PreviewAndCalculateAsync` omitted Whirlpool hops with unknown timing (`offset 700` of `600`, no usable step) from `HopAdditions`, causing `CalculateRecipeSummary` to return `Calculated(0.00 IBU)` as if no hops existed and feeding `0` into style comparison.
- **32.3 — Confirmed:** `BrewPlanAdaptationQueries` zeroed out both `scaleOrigEff` and `scaleTargetEff` whenever `source.EfficiencyPercent` was `null`, hiding an explicit user `TargetEfficiencyPercent` (80%) from `ScaleRecipe` and suppressing `MissingEfficiency` on `OriginalEfficiencyPercent`.

## Changed Files

- `server/src/BrewBotApp.Application/BrewPlans/Queries/BrewPlanAdaptationQueries.cs`:
  - **32.1:** Bypass `RoundAdaptedAmount` when `hasScalingError` is `true` so exact `ing.Amount` flows into `AdaptedAmount` and stock availability; ordinary successful rounding unchanged.
  - **32.2:** Track `hasUnknownWhirlpoolHopTiming` in `ComputeSummaryTargets`; when `hasUnknownWhirlpoolHopTiming && hops.Count == 0`, return `TargetIbu = null` (so style comparison is `Unknown` and independent OG/color remain intact) instead of `0` or `source.TargetIbu`. Partial known hop contributions and genuine 0 IBU (no hops or offset 600 of 600) preserved.
  - **32.3:** Pass `scaleTargetEff = source.EfficiencyPercent.HasValue ? targetEfficiencyPercent : normalized.TargetEfficiencyPercent` to `ScaleRecipe`, so explicit target with unknown source triggers `MissingEfficiency` (`OriginalEfficiencyPercent`) + `Partial` + linear fallback scaling (`4 -> 5 kg`), while both-unset and policy-default paths remain unchanged.
- `server/src/BrewBotApp.Application/Recipes/Queries/RecipePreviewQueries.cs`:
  - **32.2:** Return `UnknownThermalHopIds` from `BuildCalculatorInputs`; when `hopAdditions.Count == 0 && unknownThermalHopIds.Count > 0`, mark `summaryData.Bitterness.TotalIbu` as `MetricStatus.Unavailable` (`Value = null`, `ExcludedHopIds = unknownThermalHopIds`), yielding `Unknown` IBU style comparison while preserving OG/color and genuine 0 / partial known contributions.
- `server/tests/BrewBotApp.Application.Tests/BrewPlans/BrewPlanAdaptationQueriesTests.cs`: added 3 regression tests covering 32.1 (101 °C + `0.004 g` + equal stock + ordinary 80 °C rounding control), 32.2 (no hops, offset 600, offset 700 with style comparison & OG/color, offset 700 + valid second hop), and 32.3 (explicit 80% with unknown source 20->25 L / 4->5 kg / 78% attenuation, plus both-unset and policy-default controls).
- `server/tests/BrewBotApp.Application.Tests/Recipes/RecipePreviewQueriesTests.cs`: strengthened `offset700` assertions in existing whirlpool test and added style-comparison regression test for 32.2 (no hops, offset 600, offset 700, offset 700 + valid second hop).

## Verification & Evidence

Environment: `CPU_COUNT=16`, `CONFIG=Release`, `MAX_CPU_COUNT=0`, `MAX_PARALLEL_THREADS=0`, `PS_VERSION=5.1.26100.9168`.

- **RED command:** `./scripts/run-task-gates.ps1 -OutDir .artifacts/adapt32/red-v3 -Phase red -SkipFull -FocusedProject app -FocusedFilter 'FullyQualifiedName~BrewPlanAdaptationQueriesTests|FullyQualifiedName~RecipePreviewQueriesTests'`
  - `build` (Release, `-m`): passed, 0 warnings / 0 errors, 3.57s, exit 0
  - `focused` (app): failed (expected behavioral RED), 25 passed / 5 failed / 0 skipped (30 executed), 3.01s, exit 1 — failures: 32.1 (`Expected: 0.004, Actual: 0.01`), 32.2 adaptation (`Expected: null, Actual: 0.00`), 32.2 preview x2 (`Expected: Unavailable, Actual: Calculated`), 32.3 (`Expected: Partial, Actual: Success`), log `.artifacts/adapt32/red-v3/focused.log`
- **Final command:** `./scripts/run-task-gates.ps1 -OutDir .artifacts/adapt32/final-v2 -Phase final -FocusedProject app -FocusedFilter 'FullyQualifiedName~BrewPlanAdaptationQueriesTests|FullyQualifiedName~RecipePreviewQueriesTests'`
  - `diff-check`: passed, 0.11s, exit 0; `git-status`: passed, 0.07s, exit 0
  - `build` (Release, `-m`): passed, 0 warnings / 0 errors, 3.55s, exit 0
  - `focused` (app): passed, 30 passed / 0 failed / 0 skipped (30 executed), 2.77s, exit 0
  - `app` (`Application.Tests`, concurrent): passed, 1349 passed / 0 failed / 0 skipped (1349 executed), 4.26s, exit 0
  - `infra` (`Infrastructure.Tests`, concurrent): passed, 3586 passed / 0 failed / 0 skipped (3586 executed), 68.21s, exit 0 (`CONCURRENT_WALL=70.46s`)
- **Retained evidence:**
  - RED: `.artifacts/adapt32/red-v3/{summary.json,env.txt,git-status.txt,build.log,focused.log,trx-focused/focused.trx}`
  - Final: `.artifacts/adapt32/final-v2/{summary.json,env.txt,git-status.txt,diff-check.log,build.log,focused.log,app.log,infra.log,trx-focused/focused.trx,trx-app/app.trx,trx-infra/infra.trx}`

## Cleanup, Limitations & Unselected Checks

- Removed superseded intermediate directories `.artifacts/adapt32/{red,red-v2,final}`; retained `.artifacts/adapt32/red-v3/` and `.artifacts/adapt32/final-v2/` for Codex review.
- No live DB, persistence, schema, shared calculator, public model, or P3 changes. Formatting runs at pre-commit. No staging or commit performed.
- All task commands and file writes have stopped before publishing `RESULT`.


## C1 Follow-up (`P2-ADAPTATION-32-C1`, Codex review 1005)

- **Task ID:** `P2-ADAPTATION-32-C1` (correction round 1, session `84eb78fe-8fae-4c6a-a9f1-f0de146f2c16`)
- **Outcome:** `completed`
- **`tests_final`:** `true` (no code, test, build-input, config, or fixture edits after `.artifacts/adapt32-c1/final`)
- **Commands/writes stopped:** `true`

### Changes

- `server/src/BrewBotApp.Application/Recipes/Queries/RecipePreviewQueries.cs`:
  - Added `ApplyUnknownThermalHops` and `MergeExcludedHopIds` and applied them in both the summary branch (`fermentables.Count > 0`) and hop-only branch (`fermentables.Count == 0 && hopAdditions.Count > 0`).
  - When `unknownThermalHopIds.Count > 0`:
    - `knownHopCount == 0`: preserves `MetricStatus.Unavailable` (`Value = null`, `Additions = []`, `ExcludedHopIds = mergedExcludedHopIds`).
    - `knownHopCount > 0` and existing `TotalIbu.Status == MetricStatus.Unavailable`: keeps `MetricStatus.Unavailable` (`Value = null`) and merges `unknownThermalHopIds` alongside existing `ExcludedHopIds`.
    - `knownHopCount > 0` and existing `TotalIbu.Status != MetricStatus.Unavailable`: preserves known `Value`/`Additions`, sets `TotalIbu.Status = MetricStatus.Partial` with completeness note, and merges `unknownThermalHopIds` alongside existing `ExcludedHopIds`.
  - No change to honest zero, fully known hops, or `BrewPlanAdaptationQueries`.
- `server/tests/BrewBotApp.Application.Tests/Recipes/RecipePreviewQueriesTests.cs`:
  - Extended `PreviewAndCalculateAsync_distinguishes_no_hops_and_zero_exposure_from_unknown_whirlpool_time_with_style_comparison` to assert `TotalIbu.Status == MetricStatus.Partial` and `ExcludedHopIds` for mixed known + skipped hops, mixed with existing missing-AA% exclusion, and existing `Unavailable` preserved with both excluded IDs.
  - Added `PreviewAndCalculateAsync_marks_mixed_unknown_thermal_hops_partial_and_preserves_exclusions_in_hop_only_branch` covering the same three mixed/exclusion/unavailable cases in the hop-only branch.

### C1 Verification & Evidence

- **RED command:** `./scripts/run-task-gates.ps1 -OutDir .artifacts/adapt32-c1/red -Phase red -SkipFull -FocusedProject app -FocusedFilter 'FullyQualifiedName~BrewPlanAdaptationQueriesTests|FullyQualifiedName~RecipePreviewQueriesTests'`
  - `build` (Release, `-m`): passed, 0 warnings / 0 errors, 10.52s, exit 0
  - `focused` (app): failed (expected behavioral RED), 29 passed / 2 failed / 0 skipped (31 executed), 2.81s, exit 1 — both summary and hop-only mixed cases failed with `Expected: Partial, Actual: Calculated`, log `.artifacts/adapt32-c1/red/focused.log`
- **Final command:** `./scripts/run-task-gates.ps1 -OutDir .artifacts/adapt32-c1/final -Phase final -FocusedProject app -FocusedFilter 'FullyQualifiedName~BrewPlanAdaptationQueriesTests|FullyQualifiedName~RecipePreviewQueriesTests'`
  - `diff-check`: passed, 0.07s, exit 0; `git-status`: passed, 0.09s, exit 0
  - `build` (Release, `-m`): passed, 0 warnings / 0 errors, 10.29s, exit 0
  - `focused` (app): passed, 31 passed / 0 failed / 0 skipped (31 executed), 3.10s, exit 0
  - `app` (`Application.Tests`, concurrent): passed, 1350 passed / 0 failed / 0 skipped (1350 executed), 3.97s, exit 0
  - `infra` (`Infrastructure.Tests`, concurrent): passed, 3586 passed / 0 failed / 0 skipped (3586 executed), 58.24s, exit 0 (`CONCURRENT_WALL=60.25s`)
- **Retained evidence:** preserved original `.artifacts/adapt32/{red-v3,final-v2}/` plus C1 `.artifacts/adapt32-c1/{red,final}/`.
- All task commands and file writes have stopped before publishing `RESULT`.
