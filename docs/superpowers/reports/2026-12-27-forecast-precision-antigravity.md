# P2-FORECAST-PRECISION — Antigravity Report

- **Task:** `P2-FORECAST-PRECISION` (seq `705` -> `706` -> `707`), session `cc8ffed1-c995-4960-a96a-1085f478f736`
- **Branch / Base HEAD:** `feat/application` @ `360e8ab` (no commits/pushes made)
- **Outcome:** `completed`

## Files Changed (exact allowlist, `git diff --numstat`)
- `3	3	server/src/BrewBotApp.Application/BrewSessions/BrewSessionActualForecastCalculator.cs`
  - Changed the 5 format specifiers in `TargetVolumeNormalizedToIntoFermenter` (`targetVolumeMl`, `converted`, `kettleLossMl`) and explicit `BoilGravitySg` / `BoilGravityBrix` assumption formatting from `:0.######` to `:0.############################` (full decimal precision without trailing zeros, invariant culture, matching `HopTiming`).
  - No changes to rounding, math, validation, selected measurement formatting, other assumptions, persistence, or contracts.
- `106	0	server/tests/BrewBotApp.Application.Tests/BrewSessions/BrewSessionForecastInputsTests.cs`
  - Added `Explicit_gravity_assumptions_preserve_full_decimal_precision_and_compact_zeros_invariantly` under `ru-RU` culture (restored in `finally`), checking `1.0500001 SG` vs `1.0500004 SG`, compact `1.0500m -> "1.05 SG"`, `12.3456789 °Brix`, compact `12.5000m -> "12.5 °Brix"`, exact summary request values, `ExplicitInput`, precedence notes, and `SummaryCallCount == 1` / `BitternessCallCount == 0`.
- `43	0	server/tests/BrewBotApp.Application.Tests/BrewSessions/BrewSessionForecastVolumeTests.cs`
  - Added `PostBoil_normalization_assumption_preserves_full_decimal_precision_invariantly` under `ru-RU` culture (restored in `finally`), checking post-boil `22000 ml`, override `1500.0000004 ml` (over plan `2000 ml`), exact assumption text `"Converted 22000 ml PostBoil to 20499.9999996 ml IntoFermenter by subtracting 1500.0000004 ml KettleLossMl."`, `ExplicitInput`, and exact `OriginalTargetVolumeMl` / `KettleLossMl` passed to batch recalculation.
- `docs/superpowers/reports/2026-12-27-forecast-precision-antigravity.md` (this report)

## Verification Evidence (`.artifacts/forecast-precision-705/`, CPU=16, `MaxCpuCount=0 xUnit.MaxParallelThreads=0`)
- **Behavioral RED (`red/`, before production edit):**
  - Build exit `0` (`15.7s`), test exit `1` (`2.78s`), TRX `2 total / 0 passed / 2 failed / 0 skipped`:
    - `PostBoil_normalization_assumption_preserves_full_decimal_precision_invariantly`: `Expected: "...20499.9999996 ml..." | Actual: "...20500 ml..."`
    - `Explicit_gravity_assumptions_preserve_full_decimal_precision_and_compact_zeros_invariantly`: `Expected: "1.0500001 SG" | Actual: "1.05 SG"`
- **Focused (`focused/`, filter `BrewSessionForecast|BrewSessionActualForecast|BrewSessionAnalysisRead`):**
  - `dotnet build server/BrewBotApp.slnx -c Release -m`: exit `0` (`23.87s`, 0W/0E)
  - Concurrent `Application.Tests`: exit `0` (`2.72s`), TRX `76 total / 76 passed / 0 failed / 0 skipped`
  - Concurrent `Infrastructure.Tests`: exit `0` (`9.99s`), TRX `12 total / 12 passed / 0 failed / 0 skipped`
- **Style & Diff (`style/`, wall `76.83s`):**
  - `dotnet tool restore`: exit `0` (`0.47s`)
  - `dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore`: exit `0` (`33.54s`)
  - `dotnet csharpier format .`: exit `0` (`1.38s`)
  - `./scripts/check-code-style.ps1`: exit `0` (`41.24s`)
  - `git diff --check`: exit `0`; `git status --short`: exit `0` (only allowlist files modified); `git diff --numstat`: exit `0`
- **Final (`final/`):**
  - `dotnet build server/BrewBotApp.slnx -c Release -m`: exit `0` (`2.58s`, 0W/0E)
  - Concurrent full `Application.Tests`: exit `0` (`3.77s`), TRX `1296 total / 1296 passed / 0 failed / 0 skipped`
  - Concurrent full `Infrastructure.Tests`: exit `0` (`195.7s`), TRX `3173 total / 3173 passed / 0 failed / 0 skipped`

## Gaps / Cleanup / Retained Evidence
- **Unselected / out of scope:** Integration tests and live DB migrations were not run (offline unit-test task per plan).
- **Cleanup:** Temporary lock/replace files cleaned in `finally`. Pre-existing untracked docs/assets untouched.
- **Retained evidence:** `.artifacts/forecast-precision-705/` (`red`, `focused`, `style`, `final`). `.artifacts/phase2-705-prep/` untouched.
- **Commands / writes:** All task writes and commands are stopped before publishing `RESULT`.

## Codex acceptance 708
Reviewed three formatting-only changes during independent verification.
Both RED mismatches reproduced by executor. Confirmed invariant compact
text tracks unrounded request values and override conversion under ru-RU;
tests restore original culture. No math or validation changes.
Independent restore/style/CSharpier/style script/diff check and Release -m
build passed (0 warnings/errors). Parallel offline runs (16 CPUs,
MaxCpuCount=0, MaxParallelThreads=0), both exit 0, TRX passed/failed/skipped:
Application 1296/0/0 (4.01s), Infrastructure 3173/0/0 (203.4s).
Removed scoped forecast-precision-705 and forecast-precision-708 evidence after review.
