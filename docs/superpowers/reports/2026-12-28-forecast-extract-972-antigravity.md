# P2-FORECAST-EXTRACT-972 — Implementer Report (Antigravity)

- **Branch / Base:** `feat/application` at `8470b67` (no live DB, settings, migrations, staging, commits, or P3)
- **Plan:** `docs/superpowers/plans/2026-12-28-forecast-extract-972.md`
- **CPU / Concurrency:** `16` logical CPUs; `run-task-gates.ps1` (`-m`, `RunConfiguration.MaxCpuCount=0`, `xUnit.MaxParallelThreads=0`, concurrent `Application.Tests` + `Infrastructure.Tests`)
- **Final status:** `outcome=completed`, `tests_final=true`, `commands_stopped=true`

## Independent Audit & Verdicts (Reviewed SHAs & Current HEAD `8470b67`)

### 1. `97.1` (`ExternalReview/brewbot-review-987ead2060ec.md` P2-1) — Confirmed regression; fixed

- **Audit:** At `987ead2060ec` and `8470b67`, `BrewSessionActualForecastCalculator.cs:149-155` unconditionally set `hasSkippedFermentableMass = true` on any fermentable lacking resolvable mass, even when the row's extract pair was verified `0% AsIs` (which contributes `0 g` extract for any positive density).
- **Fix:** Resolved the `(extract, extractBasisRaw)` pair (preserving lot-over-reference priority and pair integrity; `null` never treated as `0`) before the mass guard, renamed to `hasUnknownExtractContribution`, and left `hasUnknownExtractContribution` false only for verified `extract == 0m && extractBasisEnum == ExtractBasis.AsIs`. The row is still excluded from `fermentables` (`ExcludedUsageIds`) without fabricating mass, and unrelated incompleteness (e.g. another malt missing extract) still withholds FG/ABV.
- **Test:** Added `Forecast_verified_zero_extract_AsIs_adjunct_without_density_matches_with_density_while_positive_or_unknown_blocks` comparing `0% AsIs` without density vs `1.2 g/ml` (identical IBU/FG/ABV), broken lot pair (`0%` + `null` basis with reference `AsIs`), lot `80%` overriding reference `0%`, reference `0% AsIs`, and unrelated malt missing extract.

### 2. `97.2` (`brewbot-review-987ead2060ec.md` P2-2) & `106.1` (`brewbot-review-c3d7790ac52e.md` P2) — Confirmed defect; fixed

- **Audit:** At both reviewed SHAs and `8470b67`, `summaryVolumeMl = predictedIntoFermenterMl ?? normalizedTargetIntoFermenterMl` used `predictedIntoFermenterMl` derived from the reduced grist (`20603.25 ml`) as the IBU denominator even when `hasUnknownExtractContribution` was true (and even when `TargetVolumeMl` was `null`).
- **Fix (no public shape changes; existing predicted volume fields preserved):** When `hasUnknownExtractContribution` is true, `summaryVolumeMl` now uses `normalizedTargetIntoFermenterMl` only (never partial-grist `predictedIntoFermenterMl` and never `PreBoilVolumeMl`), recording a `BitternessVolumeMl` assumption (`Source = "BrewPlanSnapshot"`) when relevant hops are present. When `normalizedTargetIntoFermenterMl` is `null`, `summaryVolumeMl` is `null`, marking `IsBitternessIncomplete = true`, withholding `PredictedIbu`, and emitting `SummaryVolumeUnavailable`.
- **Tests:** Tightened existing direct SG/Brix (`97.2`) and selected corrected SG (`106.1`) tests to assert `LastSummaryRequest.TargetVolumeMl == 20000m`, and added `Forecast_incomplete_extract_uses_normalized_target_volume_for_ibu_and_withholds_when_target_missing` verifying direct SG (`1.050`) and Brix (`12.4`) against independent `BrewRecipeAndBatchCalculator.CalculateBitterness` at `20000 ml`, missing target (`TargetVolumeMl = null`) withholding IBU with `SummaryVolumeUnavailable`, and complete-grist control using full `PredictedIntoFermenterMl`.

### 3. `63.1` (`ExternalReview/brewbot-review-c32a67b03310.md` first P2) — Confirmed existing behavior; added paired A/B evidence

- **Audit:** Query-level `YeastApparentAttenuationPercent` override already worked when repository `YeastApparentAttenuationPercent` is `null`; existing tests covered with-attenuation and without-attenuation in separate tests with slightly different inputs (`25000.5m` vs `25000m`).
- **Test:** Added `Forecast_explicit_query_attenuation_vs_none_keeps_ibu_independent_while_toggling_fg_abv` exercising public `ForecastActualCompositionAsync` with real `BrewRecipeAndBatchCalculator` and repository `yeastAttenuation: null`, proving identical positive `PredictedIbu` (`!IsBitternessIncomplete`) while FG/ABV toggle from calculated (`ExplicitInput` assumption) to `null` + `MissingYeastAttenuation`. No new persisted attenuation source added.

## Verification Evidence

- **RED (pre-fix):**
  - `./scripts/run-task-gates.ps1 -OutDir .artifacts/extract972/red -Phase red -SkipFull -FocusedProject app -FocusedFilter 'FullyQualifiedName~BrewSessionForecast'`
  - Exit `1`, `build` `0W/0E` `39.84s`, `focused` `52/56` passed, `4` behavioral RED failures (`97.1`, `97.2`, `106.1`) `2.96s` (`.artifacts/extract972/red/summary.json`, `.artifacts/extract972/red/trx-focused/focused.trx`).
- **Formatting (touched files only):** `dotnet csharpier format` on 2 touched C# files -> exit `0` (`1111ms`).
- **Final (post-fix, no subsequent edits):**
  - `./scripts/run-task-gates.ps1 -OutDir .artifacts/extract972/final -Phase final -FocusedProject app -FocusedFilter 'FullyQualifiedName~BrewSessionForecast|FullyQualifiedName~BrewSessionAnalysis'`
  - Exit `0`, `ALL_PASSED=True`: `diff-check` `0.08s`, `git-status` `0.08s`, `build` `0W/0E` `14.46s`, `focused` `58/58` `2.79s`, `app` `1338/1338` `3.97s`, `infra` `3564/3564` `59.28s`, `CONCURRENT_WALL=61.38s`.
  - Retained evidence: `.artifacts/extract972/final/summary.json`, `.artifacts/extract972/final/trx-focused/focused.trx`, `.artifacts/extract972/final/trx-app/app.trx`, `.artifacts/extract972/final/trx-infra/infra.trx`.

## Cleanup & Stop Confirmation

- **Diff:** 2 allowlisted files modified (`+411/-14`), `git diff --check` exit `0`; no live DB runs, no staging/commits, no out-of-scope edits.
- **Stop confirmation:** All task writes and verification commands have stopped before `RESULT` publication.
