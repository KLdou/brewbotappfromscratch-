# P2-FORECAST-HOPS-ONLY — Antigravity Report

- **Task:** `P2-FORECAST-HOPS-ONLY` (seq `697` -> `698` -> `699`), session `cc8ffed1-c995-4960-a96a-1085f478f736`
- **Branch / Base HEAD:** `feat/application` @ `987ead2` (no commits/pushes made)
- **Outcome:** `completed`

## Files Changed (exact allowlist)
- `server/src/BrewBotApp.Application/BrewSessions/BrewSessionActualForecastCalculator.cs` (`+122/-82` net in diff stat: 184 changed lines)
  - When `fermentables.Count == 0` and `hops.Count > 0` (with `!isMashExtractionMissingLoss && summaryVolumeMl is > 0m`), calls `recipeCalculator.CalculateBitterness(new BitternessRequest(summaryVolumeMl.Value, hops, resolvedInputs.BoilGravitySg, resolvedInputs.BoilGravityBrix, ibuMethodEnum))` instead of `CalculateRecipeSummary`.
  - Preserves `ResolvePreBoilInputs`, `AppendAppliedInputAssumptions`, selected measurement precedence, timing assumptions, normalized volume, `IbuMethod`, and incomplete/missing-loss guards; never passes `PreBoilVolumeMl` to `CalculateBitterness` and never calls both calculators.
  - Extracted shared `ApplyBitternessResult` helper used by both `CalculateRecipeSummary` and `CalculateBitterness` branches for `ExcludedHopIds`, `TotalIbu.Status`, and `isBitternessIncomplete` handling.
- `server/tests/BrewBotApp.Application.Tests/BrewSessions/BrewSessionForecastInputsTests.cs` (`+285/-0` net in diff stat)
  - Added `BitternessCallCount` and `LastBitternessRequest` (plus `SummaryCallCount`) to `SpyRecipeCalculator`.
  - Added 4 public-query tests covering: SG/Brix/`Rager` matching independent `CalculateBitterness` (no `EmptyCollection`, no invented OG/FG/ABV/color/volume); selected pre-boil gravity correction + explicit override precedence; missing gravity and `PreBoilVolumeMl`-only returning `MissingBoilGravity` without `EmptyCollection` or `DerivedBoilGravitySg`; missing AA hop alongside good hop withholding partial IBU with exact `ExcludedUsageIds`.
- `server/tests/BrewBotApp.Application.Tests/BrewSessions/BrewSessionForecastVolumeTests.cs` (`+16/-4` net in diff stat)
  - Separate call-routing spy update (not part of behavioral RED): added `BitternessCallCount` / `LastBitternessRequest` to `SpyCalc`, updated `Hops_only_fallback_uses_normalized_target_and_skips_summary_when_unsafe` to assert `SummaryCallCount == 0`, `BitternessCallCount == 1`, `BatchVolumeMl == 20000m` (from `22000 - 2000`), and unsafe `Packaged` calls neither calculator.
- `docs/superpowers/reports/2026-12-27-forecast-hops-only-antigravity.md` (this report)

## Verification Evidence (`.artifacts/forecast-hops-only-697/`, CPU=16, `MaxCpuCount=0 xUnit.MaxParallelThreads=0`)
- **Behavioral RED (`red/`, `BrewSessionForecastInputsTests` only, before production edit):**
  - First attempt: build exit `1` (`15.13s`) — test typo `VolumeDeltaMl` -> `VolumeDeltaFromPlanMl`.
  - RED run: build exit `0` (`6.07s`), test exit `1` (`2.96s`), TRX `22 total / 18 passed / 4 failed / 0 skipped`:
    - `Hops_only_forecast_calculates_independent_bitterness_for_sg_brix_and_rager`: `Expected: 24.74 | Actual: null`
    - `Hops_only_forecast_preserves_selected_gravity_and_explicit_override_precedence`: `Expected: 23.48 | Actual: null`
    - `Hops_only_forecast_without_gravity_or_with_only_pre_boil_volume_reports_missing_boil_gravity`: `Found: "EmptyCollection"` in `["EmptyCollection", "MissingBoilGravity"]`
    - `Hops_only_forecast_with_missing_alpha_acid_alongside_good_hop_withholds_partial_ibu`: `ExcludedUsageIds` was `[]` (missing `missingAaHop.UsageId`)
- **Focused (`focused/`, filter `BrewSessionForecast|BrewSessionActualForecast|BrewSessionAnalysisRead`):**
  - `dotnet build server/BrewBotApp.slnx -c Release -m`: exit `0` (`14.64s`, 0W/0E)
  - Concurrent `Application.Tests`: exit `0` (`2.79s`), TRX `74 total / 74 passed / 0 failed / 0 skipped`
  - Concurrent `Infrastructure.Tests`: exit `0` (`10.56s`), TRX `12 total / 12 passed / 0 failed / 0 skipped`
- **Style & Diff (`style/`, wall `77.3s`):**
  - `dotnet tool restore`: exit `0` (`0.46s`)
  - `dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore`: exit `0` (`34s`)
  - `dotnet csharpier format .`: exit `0` (`1.59s`)
  - `./scripts/check-code-style.ps1`: exit `0` (`41.12s`)
  - `git diff --check`: exit `0`; `git status --short`: exit `0` (only allowlist files modified)
- **Final (`final/`):**
  - `dotnet build server/BrewBotApp.slnx -c Release -m`: exit `0` (`3.71s`, 0W/0E)
  - Concurrent full `Application.Tests`: exit `0` (`3.67s`), TRX `1294 total / 1294 passed / 0 failed / 0 skipped`
  - Concurrent full `Infrastructure.Tests`: exit `0` (`200.03s`), TRX `3173 total / 3173 passed / 0 failed / 0 skipped`

## Gaps / Cleanup / Retained Evidence
- **Unselected / out of scope:** Integration tests and live DB migrations were not run (offline unit-test task per plan). Shared math and contracts unchanged.
- **Cleanup:** Temporary lock/replace files cleaned in `finally`. Pre-existing untracked docs/assets untouched.
- **Retained evidence:** `.artifacts/forecast-hops-only-697/` (`red`, `focused`, `style`, `final`). Did not touch `.artifacts/phase2-697-prep/`.
- **Commands / writes:** All task writes and commands are stopped before publishing `RESULT`.

## Codex 700 — corrections required
Restore, style, format, script, diff and Release -m passed (0 warnings/errors); offline concurrent TRX Application 1294/0/0 (4.06s), Infrastructure 3173/0/0 (189.78s), exits 0. Summary spy count never incremented; zero assertions vacuous. Removed reviewed forecast-hops-only-697 and -700 logs and 697 draft.

---

## Correction Round 1 — `P2-FORECAST-HOPS-ONLY-C1` (seq `701` -> `702` -> `703`)
- **Scope:** Test fixture correction only (`BrewSessionForecastInputsTests.cs` + this report). No production edits, no commits/pushes.
- **Changes:**
  - Extended `Forecast_with_preboil_volume_and_attenuation_derives_gravity_and_computes_ibu_fg_abv_invariantly` to assert `SummaryCallCount == 1` and `BitternessCallCount == 0`.
  - Fixed `SpyRecipeCalculator.CalculateRecipeSummary` to increment `this.SummaryCallCount++` alongside `this.LastSummaryRequest = request;`.
- **Accurate final `git diff --numstat` (supersedes initial diff stats above):**
  - `112	72	server/src/BrewBotApp.Application/BrewSessions/BrewSessionActualForecastCalculator.cs`
  - `286	2	server/tests/BrewBotApp.Application.Tests/BrewSessions/BrewSessionForecastInputsTests.cs`
  - `12	4	server/tests/BrewBotApp.Application.Tests/BrewSessions/BrewSessionForecastVolumeTests.cs`
- **Verification Evidence (`.artifacts/forecast-hops-only-701/`, CPU=16, `MaxCpuCount=0 xUnit.MaxParallelThreads=0`):**
  - **RED (`red/`):** build exit `0` (`3.54s`), test exit `1` (`2.47s`), TRX `1 total / 0 passed / 1 failed / 0 skipped` — `Assert.Equal() Failure: Expected: 1 | Actual: 0`.
  - **Focused (`focused/`, filter `BrewSessionForecast|BrewSessionActualForecast|BrewSessionAnalysisRead`):** build exit `0` (`3.65s`, 0W/0E); concurrent App `74/74` (`2.65s`, exit `0`), Infra `12/12` (`9.33s`, exit `0`).
  - **Style & Diff (`style/`, wall `76.06s`):** `tool restore` exit `0` (`0.45s`), `format style` exit `0` (`33.97s`), `csharpier` exit `0` (`1.56s`), `check-code-style.ps1` exit `0` (`39.89s`), `git diff --check` exit `0`, `git status --short` exit `0`, `git diff --numstat` exit `0`.
  - **Final (`final/`):** Release build exit `0` (`2.52s`, 0W/0E); concurrent full App `1294/1294` (`3.55s`, exit `0`), Infra `3173/3173` (`190.6s`, exit `0`).
- **Cleanup / Retained Evidence:** `.artifacts/forecast-hops-only-701/` retained; `.artifacts/phase2-701-prep/` untouched. All writes and commands stopped before publishing `RESULT`.

## Codex acceptance 704
Reviewed independent bitterness, safe volume, selected and explicit gravity,
shared status handling and exclusions while verifying. C1 confirmed RED
(expected 1 vs actual 0), then exactly three test lines changed: two control
assertions and the spy increment. Verified production and volume tests
byte-identical to review 700. Both routing directions now checked.
Independent restore/style/CSharpier/style script/diff check and Release -m
build passed (0 warnings/errors). Parallel offline runs (16 CPUs,
MaxCpuCount=0, MaxParallelThreads=0), both exit 0, TRX passed/failed/skipped:
Application 1294/0/0 (4.07s), Infrastructure 3173/0/0 (198.13s).
Removed scoped forecast-hops-only-701 and forecast-hops-only-704 evidence after review.
