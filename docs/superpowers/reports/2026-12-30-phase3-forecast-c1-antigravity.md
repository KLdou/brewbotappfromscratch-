# ER-FORECAST-C1 Report (Antigravity)

- **Task:** `ER-FORECAST-C1` (Correction 1 on `feat/telegram-ai`)
- **Plan:** `docs/superpowers/plans/2026-12-30-phase3-forecast.md`
- **Changed files (C1):**
  - `server/src/BrewBotApp.Application/BrewSessions/BrewSessionActualForecastCalculator.cs`
  - `server/tests/BrewBotApp.Application.Tests/BrewSessions/BrewSessionForecastInputsTests.cs`
- **Other task-scoped modified file (unchanged in C1):** `server/tests/BrewBotApp.Application.Tests/BrewSessions/BrewSessionForecastCalculatorSpy.cs`
- **`tests_final`:** `true`

## Changes

- Guarded standalone `CalculateBitterness` in the failed-summary fallback branch (`summary.Data is null`) with `if (hops.Count > 0)` and added `else if (hasRelevantHops) { isBitternessIncomplete = true; }` so failed summaries without eligible hops preserve `PredictedIbu = null` (not invented `0m`) without calling bitterness, while still flagging `IsBitternessIncomplete = true` when all relevant hops were excluded and leaving successful summaries and cold-side behavior unchanged.
- Added `Forecast_failed_summary_without_eligible_hops_preserves_color_and_does_not_invent_zero_ibu` on the 3750 ml `IntoFermenter` fixture covering both no-hop and all-relevant-hops-excluded failure cases, asserting public values (`PredictedColorEbc`, `PredictedIbu = null`, `IsBitternessIncomplete`) before spy checks.
- Reordered assertions in both original regression tests (`Forecast_preserves_independent_ibu_and_color_when_modeled_partial_og_fails` and `Forecast_zero_extract_flavoring_and_hot_hop_uses_target_volume_for_ibu_and_keeps_zero_prediction_distinct`) so public forecast assertions run before spy checks and spy requests are explicitly checked with `Assert.NotNull`.

## Verification

- **Environment:** 16 logical CPUs, `Release`, `RunConfiguration.MaxCpuCount=0`, `xUnit.MaxParallelThreads=0`, `StepTimeoutSeconds=900`.
- **RED (pre-fix, production un-reverted):**
  - Command: `./scripts/run-task-gates.ps1 -Phase baseline -OutDir .artifacts/erforecastc1/red -FocusedProject app -FocusedFilter 'FullyQualifiedName~Forecast' -SkipFull`
  - `focused (app, Forecast)`: FAIL, 103 passed / 1 failed / 0 skipped, 3.28s, exit 1 — `Forecast_failed_summary_without_eligible_hops_preserves_color_and_does_not_invent_zero_ibu` failed at `Assert.Null(noHop.PredictedIbu)` (`Expected: null`, `Actual: 0.00`). Log: `.artifacts/erforecastc1/red/focused.log`; TRX: `.artifacts/erforecastc1/red/trx-focused/focused.trx`.
- **Intermediate final attempts:** `.artifacts/erforecastc1/final`, `final-2`, and `final-3` failed only on the new excluded-hop sub-case fixture (`AlphaAcidPercent = null` still entered `hops`; `CreateHopUsage()` also populated `PlannedRelativeOffsetSeconds` and `PlannedTotalBoilDurationSeconds`). Clearing all three planned timing fields isolated pre-bitterness hop exclusion.
- **Final green run (no source/test/config/fixture edits afterward):**
  - Command: `./scripts/run-task-gates.ps1 -Phase final -OutDir .artifacts/erforecastc1/final-4 -FocusedProject app -FocusedFilter 'FullyQualifiedName~Forecast'`
  - `diff-check` / `diff-check-staged` / `git-status`: PASS, 0.25s / 0.21s / 0.22s, exit 0.
  - `build (Release, -m)`: PASS, 0 warnings / 0 errors, 12.95s, exit 0.
  - `focused (app, Forecast)`: PASS, 104 passed / 0 failed / 0 skipped, 3.27s, exit 0. TRX: `.artifacts/erforecastc1/final-4/trx-focused/focused.trx`.
  - `app (Application.Tests)`: PASS, 1804 passed / 0 failed / 0 skipped, 4.96s, exit 0. TRX: `.artifacts/erforecastc1/final-4/trx-app/app.trx`.
  - `infra (Infrastructure.Tests)`: PASS, 3784 passed / 0 failed / 0 skipped, 63.41s, exit 0. TRX: `.artifacts/erforecastc1/final-4/trx-infra/infra.trx`.
  - Concurrent `app` + `infra` wall time: 63.39s. Summary: `.artifacts/erforecastc1/final-4/summary.json` (`all_passed=true`, `tests_final_candidate=true`).

## Limitations, Cleanup, and Stop Confirmation

- **Unselected checks / limitations:** No DB, network, or runtime registration changes; no persistent GET forecast scenario located; formatting/style runs at pre-commit per `verification.md`.
- **Cleanup:** No temporary source files, DBs, or stray artifacts created outside ignored `.artifacts/erforecastc1/`; RED and final logs/TRX/summaries retained for Codex review. No commits performed.
- **Stop confirmation:** All task writes and commands have stopped prior to publishing `RESULT`.
