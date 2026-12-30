# ER-SUMMARY-GRAVITY (`S2-056.01`) — Antigravity Report

- **Task:** `ER-SUMMARY-GRAVITY` (`S2-056.01`, branch `feat/telegram-ai`, base `345d91e`)
- **Outcome:** `completed`
- **tests_final:** `true` (all final offline suites including `BrewBotApp.BrewingCalculations.Tests` passed on unchanged final inputs)
- **Files modified:**
  - `server/src/BrewBotApp.BrewingCalculations/Recipes/BrewRecipeAndBatchCalculator.cs`
  - `server/tests/BrewBotApp.BrewingCalculations.Tests/Recipes/BrewRecipeAndBatchCalculatorTests.cs`
  - `server/tests/BrewBotApp.Application.Tests/Recipes/RecipePreviewQueriesTests.cs`
  - `docs/superpowers/reports/2026-12-30-phase3-summary-gravity-antigravity.md`

## Implementation Summary

- Gated `CalculateRecipeSummary` fermentation derivation on authoritative OG (`ogResult.Status == CalculationStatus.Success` and `ogResult.Data.OriginalGravitySg.Status == MetricStatus.Calculated`).
- Extracted `ValidateYeastApparentAttenuation` and added `EvaluateSummaryFermentationWithoutAuthoritativeOg` reusing `ResolveGravityPair` (no formula, contract, or standalone `CalculateFermentationAndAlcohol` changes).
- When OG is partial, `CalculateRecipeSummary` preserves partial OG, `MissingFermentableExtract` diagnostic, independent EBC and IBU, withholds predicted FG, alcohol, calories, real extract, and misleading `AbvBasis`/`YeastApparentAttenuationPercent` assumptions, preserves independently measured FG and SG/°Brix/°Plato conversions without comparing against partial OG (including FG above partial numeric OG), and retains attenuation and FG input validation.
- Complete-extract control preserves predicted FG, measured FG basis, and `FinalGravityExceedsOriginalGravity` rejection; `RecipePreviewQueries` keeps `StyleComparison.FgBrix`/`AbvPercent` as `Unknown` on partial OG and populated on complete OG.

## Verification

- **Host/Concurrency:** 16 logical CPUs, `Release`, `RunConfiguration.MaxCpuCount=0`, `xUnit.MaxParallelThreads=0`.
- **RED commands:**
  - `powershell -NoProfile -NonInteractive -File scripts/run-task-gates.ps1 -Phase baseline -OutDir .artifacts/ergravity/red -FocusedProject app -FocusedFilter 'FullyQualifiedName~RecipePreviewQueriesTests' -SkipFull`
  - `dotnet test server/tests/BrewBotApp.BrewingCalculations.Tests -c Release --no-build --no-restore --logger "trx;LogFileName=calc-red.trx" --results-directory .artifacts/ergravity/red/calc -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`
- **RED results (behavioral failures before production edit):**
  - `build` (RED): passed, 0 warnings / 0 errors, `13.35s`, exit `0` (`.artifacts/ergravity/red/build.log`)
  - `focused` (`RecipePreviewQueriesTests`): failed, `11` passed / `1` failed / `0` skipped, `3.48s`, exit `1`; first failure: `PreviewAndCalculateAsync_partial_og_withholds_predicted_fg_and_abv_while_preserving_independent_color_and_ibu` (`Assert.DoesNotContain` matched `AbvBasis`), log `.artifacts/ergravity/red/focused.log`, TRX `.artifacts/ergravity/red/trx-focused/focused.trx`
  - `calc` (`BrewBotApp.BrewingCalculations.Tests`): failed, `191` passed / `1` failed / `0` skipped, `2.43s`, exit `1`; first failure: `CalculateRecipeSummary_PartialOg_WithholdsOgDerivedFermentationMetricsPreservesMeasuredFgAndValidation` (`Assert.DoesNotContain` matched `AbvBasis`), log `.artifacts/ergravity/red/calc/calc.log`, TRX `.artifacts/ergravity/red/calc/calc-red.trx`
- **FINAL commands:**
  - `powershell -NoProfile -NonInteractive -File scripts/run-task-gates.ps1 -Phase final -OutDir .artifacts/ergravity/final -FocusedProject app -FocusedFilter 'FullyQualifiedName~RecipePreviewQueriesTests'`
  - `dotnet test server/tests/BrewBotApp.BrewingCalculations.Tests -c Release --no-build --no-restore --logger "trx;LogFileName=calc-final.trx" --results-directory .artifacts/ergravity/final/calc -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`
- **FINAL results:**
  - `diff-check` / `diff-check-staged` / `git-status`: passed, `0.24s` / `0.21s` / `0.22s`, exit `0`
  - `build` (FINAL): passed, 0 warnings / 0 errors, `8.49s`, exit `0` (`.artifacts/ergravity/final/build.log`)
  - `focused` (`RecipePreviewQueriesTests`): passed, `12` passed / `0` failed / `0` skipped, `3.47s`, exit `0`, TRX `.artifacts/ergravity/final/trx-focused/focused.trx`, log `.artifacts/ergravity/final/focused.log`
  - `app` (`BrewBotApp.Application.Tests`): passed, `1805` passed / `0` failed / `0` skipped, `4.76s`, exit `0`, TRX `.artifacts/ergravity/final/trx-app/app.trx`, log `.artifacts/ergravity/final/app.log`
  - `infra` (`BrewBotApp.Infrastructure.Tests`): passed, `3784` passed / `0` failed / `0` skipped, `66.48s` (concurrent wall `66.47s`), exit `0`, TRX `.artifacts/ergravity/final/trx-infra/infra.trx`, log `.artifacts/ergravity/final/infra.log`
  - `calc` (`BrewBotApp.BrewingCalculations.Tests`): passed, `192` passed / `0` failed / `0` skipped, `2.49s`, exit `0`, TRX `.artifacts/ergravity/final/calc/calc-final.trx`, log `.artifacts/ergravity/final/calc/calc.log`

## Cleanup, Limitations, and Handoff

- **Retained evidence:** `.artifacts/ergravity/red/` and `.artifacts/ergravity/final/` (including `summary.json`, logs, `.exit`, `.elapsed`, and TRX files) retained for Codex review. No temporary files created outside ignored `.artifacts/`.
- **Pending / unselected checks:** No DB, DI, network, or schema changes; affected GET verification deferred to Codex after `RESULT`; CSharpier/IDE0009 style runs at pre-commit.
- **Stop confirmation:** All task writes and commands have stopped prior to publishing `RESULT`.
