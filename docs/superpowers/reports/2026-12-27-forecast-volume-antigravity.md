# P2-FORECAST-VOLUME — Antigravity report

- **Task:** `P2-FORECAST-VOLUME` (BRE-12 4cc3870fffca P2 #1 and #2 — diagnose missing forecast target and pin predicted summary volume precedence)
- **Session:** `cc8ffed1-c995-4960-a96a-1085f478f736` (`seq 673 -> 674 -> 675`)
- **Branch / Base:** `feat/application` at `8a9c710` (no commits, no pushes, no math/query/persistence/API/DB changes)
- **Allowlist files changed:**
  - `server/src/BrewBotApp.Application/BrewSessions/BrewSessionActualForecastCalculator.cs` (+1)
  - `server/tests/BrewBotApp.Application.Tests/BrewSessions/BrewSessionForecastVolumeTests.cs` (+93)
  - `docs/superpowers/reports/2026-12-27-forecast-volume-antigravity.md` (this report)
- **Plan:** `docs/superpowers/plans/2026-12-27-forecast-volume.md`

## Changes

- Added `diagnostics.Add("TargetVolumeMissing");` in `BrewSessionActualForecastCalculator.NormalizeTargetVolumeToIntoFermenter` when `!targetVolumeMl.HasValue`. Volume math, queries, persistence, public shape, dependencies, `NoActualIngredients` early return, and all other diagnostics remain unchanged.
- Added three test methods (4 test cases) to `BrewSessionForecastVolumeTests`:
  - `Missing_target_volume_reports_TargetVolumeMissing_and_preserves_independent_prediction`: valid malt + null `TargetVolumeMl`/`TargetVolumeBasis`; requires exactly one `TargetVolumeMissing`, excludes `TargetVolumeBasisMissing` and `TargetVolumeNotPositive`, verifies independent positive `PredictedIntoFermenterMl`, `TargetOgSg`, color/FG/ABV survive, `OgAtOriginalVolumeSg`/`OgAtOriginalVolumeBrix`/`VolumeDeltaFromPlanMl` stay `null`, and raw targets stay `null`.
  - `Missing_target_volume_with_no_usages_keeps_NoActualIngredients_early_return_without_TargetVolumeMissing`: null target pair with no usages; keeps `NoActualIngredients`, excludes `TargetVolumeMissing`, zero batch/summary calls via `SpyCalc`, raw targets stay `null`.
  - `PostBoil_normalization_passes_normalized_target_to_batch_and_predicted_volume_to_summary` (`IntoFermenter`, `MashExtraction`): pins existing precedence using local delegating `SpyCalc` on `PostBoil` 22000 ml minus 2000 ml kettle loss and 4000 g malt; asserts real batch receives `OriginalTargetVolumeMl == 20000m`, real summary receives exact positive `PredictedIntoFermenterMl` (different from `20000m`), not original target.
- Preserved all existing equivalent-basis, raw-target, and hops-only fallback tests.

## Evidence (CPU=16, `RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`)

- **Behavioral RED** (`.artifacts/forecast-volume-673/red/`): build `exit=0 elapsed=15.13s`; `BrewSessionForecastVolumeTests` `exit=1 elapsed=2.75s`, TRX `total=18 executed=18 passed=17 failed=1 skipped=0` — only `Missing_target_volume_reports_TargetVolumeMissing_and_preserves_independent_prediction` failed (`Collection: []` — no `TargetVolumeMissing`). No-usages early return and both `SpyCalc` precedence cases passed on baseline as expected.
- **Focused build** (`dotnet build server/BrewBotApp.slnx -c Release -m`): `exit=0 elapsed=4.13s`.
- **Focused concurrent tests** (`--filter "FullyQualifiedName~BrewSessionForecast|FullyQualifiedName~BrewSessionActualForecast|FullyQualifiedName~BrewSessionAnalysisRead"`, `.artifacts/forecast-volume-673/focused/`):
  - Application.Tests: `exit=0 elapsed=2.85s total=53 executed=53 passed=53 failed=0 skipped=0`
  - Infrastructure.Tests: `exit=0 elapsed=9.66s total=12 executed=12 passed=12 failed=0 skipped=0`
- **Style & diff gates** (`.artifacts/forecast-volume-673/style/`, wall `77.78s`): `dotnet tool restore` `exit=0 (0.47s)`, `dotnet format style ... --diagnostics IDE0011 IDE0009 IDE1006 --no-restore` `exit=0 (33.81s)`, `dotnet csharpier format .` `exit=0 (1.34s)`, `./scripts/check-code-style.ps1` `exit=0 (41.99s)`, `git diff --check` `exit=0`.
- **Final build** (`dotnet build server/BrewBotApp.slnx -c Release -m`): `exit=0 elapsed=2.59s`, `0 Warning(s)`, `0 Error(s)`.
- **Final concurrent unit tests** (`.artifacts/forecast-volume-673/final/`):
  - Application.Tests: `exit=0 elapsed=3.89s total=1273 executed=1273 passed=1273 failed=0 skipped=0`
  - Infrastructure.Tests: `exit=0 elapsed=191.39s total=3173 executed=3173 passed=3173 failed=0 skipped=0`
- **`git status --short`:** only the two allowlisted source/test files modified (+ pre-existing untracked docs/assets and plan).

## Limitations & Unselected Checks

- Offline unit tests only; no DB read path changed and no integration/GET/RoundTrip tests run (out of scope per plan).
- P3 formatting/spy consolidation deferred per plan.
- Retained evidence: `.artifacts/forecast-volume-673/` (`red`, `focused`, `style`, `final`). Did not touch `.artifacts/phase2-673-prep/`.
- Cleanup: none needed (no temp DBs or leftover processes). All task writes and commands have stopped.

## Codex acceptance 676
Reviewed during independent runs. Verified the single RED missing-diagnostic
failure and 53 + 12 focused passes. No usages still returns before target
normalization. Both efficiency cases distinguish the normalized batch input
from the actual predicted volume passed into the summary. No DB read change.
Independent restore/style/CSharpier/style script/diff check and Release -m
build passed (0 warnings/errors). Parallel offline runs (16 CPUs,
MaxCpuCount=0, MaxParallelThreads=0), both exit 0, TRX passed/failed/skipped:
Application 1273/0/0 (4.13s), Infrastructure 3173/0/0 (189.26s).
Removed scoped forecast-volume-673 and forecast-volume-676 evidence after review.
