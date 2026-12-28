# P2-FORECAST-36 — Distinguish Calculated OG, Predicted FG and Measured FG (Antigravity)

- **Task ID:** `P2-FORECAST-36` (session `84eb78fe-8fae-4c6a-a9f1-f0de146f2c16`, base `feat/application` at `a657a9c`)
- **Outcome:** `completed`
- **`tests_final`:** `true` (no code, test, build-input, config, or fixture edits after `.artifacts/forecast36/final`)
- **Commands/writes stopped:** `true`

## Per-ID Findings Validation (`ExternalReview/brewbot-review-2cdc3d440fbe.md`)

- **36.1 (line 10, non-positive target volume after kettle loss) — Already covered / Verified:** `BrewSessionActualForecastCalculator` and `BrewSessionForecastVolumeTests` already guard and test `PostBoil` loss equal to (`22000`) and greater than (`25000`) target volume (`TargetVolumeNotPositiveAfterLoss`), withholding `VolumeDeltaFromPlanMl` and `OgAtOriginalVolumeSg/Brix` while preserving independent `PredictedIntoFermenterMl`, `TargetOgSg`, and `PredictedColorEbc`, as well as explicit zero loss vs unknown loss. Verified via `BrewSessionForecastVolumeTests` (21/21 passed); no duplicate tests added.
- **36.2 (line 16, `AbvBasis` provenance for calculated OG vs measured/predicted FG) — Confirmed:** `CalculateRecipeSummary` passed calculated OG into `CalculateFermentationAndAlcohol`, which emitted `AbvBasis` as `"Calculated from measured OG and measured FG (ASBC Beer-6 / Balling)."` with `AssumptionSource.ExplicitInput` whenever measured FG was present — mislabeling summary's calculated OG as measured (and also claiming direct callers' provided OG was necessarily measured). Predicted FG vs measured FG metrics, diagnostics, and numeric ABV calculations were already distinct and accurate.

## Changed Files

- `server/src/BrewBotApp.BrewingCalculations/Recipes/BrewRecipeAndBatchCalculator.cs`:
  - **36.2:** Extracted `private CalculateFermentationAndAlcoholCore(FermentationAndAlcoholRequest request, bool ogIsCalculated)` with no public API, contract shape, or numeric formula changes.
  - Summary path (`ogIsCalculated: true`) emits a single `AbvBasis` assumption with `AssumptionSource.Derived` and explicit `"calculated OG"` + `"measured FG"` or `"predicted FG"` provenance (zero duplicated/conflicting assumptions).
  - Direct API path (`ogIsCalculated: false`) labels `"provided OG"` (never claiming caller's OG is necessarily measured) and preserves `AssumptionSource.ExplicitInput` when measured FG is used and `AssumptionSource.Derived` when predicted FG is used.
- `server/tests/BrewBotApp.BrewingCalculations.Tests/Recipes/BrewRecipeAndBatchCalculatorTests.cs`:
  - Added `CalculateRecipeSummary_AndDirectFermentation_DistinguishesCalculatedOgPredictedFgAndMeasuredFgProvenance` covering all four `(attenuation × measured FG)` combinations on `CalculateRecipeSummary` with calculated OG and full hop inputs (status, diagnostics, predicted FG SG/°Brix, measured FG, ABV basis/value/source) plus direct `CalculateFermentationAndAlcohol` regression controls.

## Verification & Evidence

Environment: `CPU_COUNT=16`, `CONFIG=Release`, `MAX_CPU_COUNT=0`, `MAX_PARALLEL_THREADS=0`, `PS_VERSION=5.1.26100.9168`.

- **RED command:** `dotnet test server/tests/BrewBotApp.BrewingCalculations.Tests -c Release --filter 'FullyQualifiedName~BrewRecipeAndBatchCalculatorTests' --logger "trx;LogFileName=.artifacts/forecast36/red-v2/focused.trx"`
  - `focused` (calc): failed (expected behavioral RED), 50 passed / 1 failed / 0 skipped (51 executed), 9.08s, exit 1 — `AbvBasis` missing `"calculated OG"` (`"Forecasted from OG and predicted FG..."`), log `.artifacts/forecast36/red-v2/focused.log`, exit `.artifacts/forecast36/red-v2/exit.txt`
- **Final gate command:** `./scripts/run-task-gates.ps1 -OutDir .artifacts/forecast36/final -Phase final -FocusedProject app -FocusedFilter 'FullyQualifiedName~BrewSessionForecastVolumeTests'`
  - `diff-check`: passed, 0.09s, exit 0; `git-status`: passed, 0.09s, exit 0
  - `build` (Release, `-m`): passed, 0 warnings / 0 errors, 42.58s, exit 0
  - `focused` (app, `BrewSessionForecastVolumeTests`): passed, 21 passed / 0 failed / 0 skipped (21 executed), 3.17s, exit 0
  - `app` (`Application.Tests`, concurrent): passed, 1350 passed / 0 failed / 0 skipped (1350 executed), 4.33s, exit 0
  - `infra` (`Infrastructure.Tests`, concurrent): passed, 3589 passed / 0 failed / 0 skipped (3589 executed), 59.09s, exit 0 (`CONCURRENT_WALL=61.35s`)
- **Final `BrewingCalculations.Tests` command:** `dotnet test server/tests/BrewBotApp.BrewingCalculations.Tests -c Release --no-build --logger "trx;LogFileName=.artifacts/forecast36/final/trx-calc/calc.trx"`
  - `calc` (`BrewingCalculations.Tests`): passed, 189 passed / 0 failed / 0 skipped (189 executed), 2.53s, exit 0, log `.artifacts/forecast36/final/calc.log`, exit `.artifacts/forecast36/final/calc-exit.txt`
- **Retained evidence:**
  - RED: `.artifacts/forecast36/red-v2/{focused.log,exit.txt,focused.trx}`
  - Final: `.artifacts/forecast36/final/{summary.json,env.txt,git-status.txt,diff-check.log,build.log,focused.log,app.log,infra.log,calc.log,calc-exit.txt,trx-focused/focused.trx,trx-app/app.trx,trx-infra/infra.trx,trx-calc/calc.trx}`

## Cleanup, Limitations & Unselected Checks

- Removed superseded compile-error directory `.artifacts/forecast36/red`; retained `.artifacts/forecast36/{red-v2,final}/` for Codex review.
- No DB, config, forecast source wiring, contract shape, numeric formula, 36.3, or P3 changes. Formatting runs at pre-commit. No staging or commit performed.
- All task commands and file writes have stopped before publishing `RESULT`.
