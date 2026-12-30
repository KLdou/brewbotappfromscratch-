# ER-FORECAST — Antigravity Implementation Report

- **Task**: `ER-FORECAST` (`ER-FORECAST: forecast` — Review `345d91e` S2-043.01 incl. 068.02, S2-043.02)
- **Branch**: `feat/telegram-ai` (no commits made)
- **Plan**: `docs/superpowers/plans/2026-12-30-phase3-forecast.md`
- **tests_final**: `true` (all assigned final gates passed on unchanged final inputs)

## Changed Files

- `server/src/BrewBotApp.Application/BrewSessions/BrewSessionActualForecastCalculator.cs`:
  - When `summary.Data` is `null`, reuse standalone `CalculateColor` and `CalculateBitterness` on eligible adapted inputs (`summaryVolumeMl`, `fermentables`, `hops`, direct `BoilGravitySg`/`BoilGravityBrix` only — never deriving gravity from incomplete extract or failed OG), preserving original diagnostics, exclusions, completeness, mash-loss guard, derived-gravity retry, cold-side/no-hop behavior, and reference assumption provenance without duplicating assumptions (`avoidDuplicates: true`).
  - Keep `predictedIntoFermenterMl == 0m` distinct on the returned forecast while falling back `summaryVolumeMl` to `normalizedTargetIntoFermenterMl` when `predictedIntoFermenterMl` is not positive (`> 0m`), preserving positive predicted volume precedence.
- `server/tests/BrewBotApp.Application.Tests/BrewSessions/BrewSessionForecastCalculatorSpy.cs`:
  - Added `ColorRequests`, `ColorCallCount`, and `LastColorRequest` to capture standalone color request volumes alongside batch, summary, and bitterness requests.
- `server/tests/BrewBotApp.Application.Tests/BrewSessions/BrewSessionForecastInputsTests.cs`:
  - Added `Forecast_preserves_independent_ibu_and_color_when_modeled_partial_og_fails` (S2-043.01 incl. 068.02: 3750 ml IntoFermenter, 4.5 kg malt + 500 ml missing-density syrup + 60 min hot pellet hop, explicit SG 1.050, standalone IBU/EBC oracles, independent missing gravity and missing color checks, used reference assumptions).
  - Added `Forecast_zero_extract_flavoring_and_hot_hop_uses_target_volume_for_ibu_and_keeps_zero_prediction_distinct` (S2-043.02: 0% AsIs flavoring + hot hop only, 20 L target, 12 Brix target OG, SG 1.050, both 1.2 g/ml and absent density, 20000 ml bitterness input, 24.74 IBU complete, flavoring excluded only for missing density, zero prediction distinct from fallback, positive predicted volume precedence).
  - Updated two internal `null`-data summary test stubs to return `InvalidInput`/`Data: null` from `CalculateColor`/`CalculateBitterness` instead of throwing `NotSupportedException`.

## Verification Evidence

Environment (`env.txt`): `CPU_COUNT=16`, `CONFIG=Release`, `RunConfiguration.MaxCpuCount=0`, `xUnit.MaxParallelThreads=0`, `STEP_TIMEOUT_SECONDS=900`.

### RED Baseline (`./scripts/run-task-gates.ps1 -Phase baseline -OutDir .artifacts/erforecast/red -FocusedProject app -FocusedFilter 'FullyQualifiedName~Forecast' -SkipFull`)
- `build`: PASS, warnings=0 errors=0, 43.11s, exit 0 (`.artifacts/erforecast/red/build.log`)
- `focused (app, Forecast)`: FAIL (expected behavioral RED), 101 passed / 2 failed / 0 skipped (103 executed), 3.46s, exit 1 (`.artifacts/erforecast/red/trx-focused/focused.trx`, `.artifacts/erforecast/red/focused.log`)
  - Failed: `Forecast_preserves_independent_ibu_and_color_when_modeled_partial_og_fails` (standalone bitterness not called when `summary.Data` was null) and `Forecast_zero_extract_flavoring_and_hot_hop_uses_target_volume_for_ibu_and_keeps_zero_prediction_distinct` (`summaryVolumeMl=0` skipped summary/bitterness).

### Final Green (`./scripts/run-task-gates.ps1 -Phase final -OutDir .artifacts/erforecast/final2 -FocusedProject app -FocusedFilter 'FullyQualifiedName~Forecast'`)
- `diff-check` / `diff-check-staged` / `git-status`: PASS, 0.25s / 0.21s / 0.22s, exit 0
- `build`: PASS, warnings=0 errors=0, 11.69s, exit 0 (`.artifacts/erforecast/final2/build.log`)
- `focused (app, Forecast)`: PASS, 103 passed / 0 failed / 0 skipped (103 executed), 3.07s, exit 0 (`.artifacts/erforecast/final2/trx-focused/focused.trx`)
- `app (BrewBotApp.Application.Tests)`: PASS, 1803 passed / 0 failed / 0 skipped (1803 executed), 4.34s, exit 0 (`.artifacts/erforecast/final2/trx-app/app.trx`)
- `infra (BrewBotApp.Infrastructure.Tests)`: PASS, 3784 passed / 0 failed / 0 skipped (3784 executed), 63.38s (concurrent wall 63.37s), exit 0 (`.artifacts/erforecast/final2/trx-infra/infra.trx`)
- Summary: `.artifacts/erforecast/final2/summary.json` (`all_passed=true`, `tests_final_candidate=true`)

## Cleanup, Limitations & Stop Confirmation

- **Retained evidence**: `.artifacts/erforecast/red/` and `.artifacts/erforecast/final2/` (logs, `.exit`, `.elapsed`, TRX, `env.txt`, `summary.json`). Removed superseded intermediate `.artifacts/erforecast/final/` (failed on overly strict global assumption distinctness assertion before `final2`).
- **Pending / unselected checks**: No persistent GET forecast scenario located; no DB, network, runtime registration, brewing library, storage, schema, or public contract changes. Formatting runs at pre-commit.
- **Stop confirmation**: All task file writes and verification commands have stopped prior to publishing `RESULT`.
