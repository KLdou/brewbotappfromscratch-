# P2-FORECAST-SELECTED-INPUTS — Antigravity Report

- **Task:** `P2-FORECAST-SELECTED-INPUTS` (seq `717` -> `718` -> `719`), session `cc8ffed1-c995-4960-a96a-1085f478f736`
- **Branch / Base HEAD:** `feat/application` @ `4b62e24` (no commits/pushes made)
- **Outcome:** `completed`

## Files Changed (exact allowlist, `git diff --numstat`)
- `1	1	server/src/BrewBotApp.Application/BrewSessions/BrewSessionActualForecastCalculator.cs`
  - Changed `FormatSelectedMeasurementNotes` raw value format from `:0.######` to `:0.############################` (full decimal precision without trailing zeros, invariant culture).
  - No changes to formulas, selection, normalization, database, or public contracts.
- `236	0	server/tests/BrewBotApp.Application.Tests/BrewSessions/BrewSessionForecastInputsTests.cs`
  - Added `Selected_gravity_notes_preserve_full_raw_decimal_precision_without_trailing_zeros_invariantly` (under `ru-RU` restored in `finally`, real `BrewMeasurementCorrectionService` + `BrewSessionForecastCalculatorSpy`): compares `1.0450004m` vs `1.0450000m` SG hydrometer readings, asserting exact `Notes` (`Raw=1.0450004 SG (Hydrometer)` vs `Raw=1.045 SG (Hydrometer)`), `MeasurementId`, `RevisionId`, `Formula`, `Source == "SelectedMeasurement"`, distinct notes, no `,`, and unchanged corrected SG at summary request.
  - Added `Selected_preboil_volume_with_skipped_fermentable_mass_withholds_derived_bitterness_until_selected_gravity_present` (4500 g malt, 30 g 6.5% 60 m boil hop, 1000 ml `AsIs 80%` adjunct without density, 20 L target, selected 25 L `Volumetric` pre-boil volume, then adding selected corrected 1.045 SG hydrometer reading): verifies existing mass guard suppresses derived gravity/IBU with exact exclusion and withheld FG/ABV until selected gravity arrives, then completes IBU with provenance while keeping FG/ABV withheld.
- `docs/superpowers/reports/2026-12-27-forecast-selected-inputs-antigravity.md` (this report)

## Verification Evidence (`.artifacts/forecast-selected-inputs-717/`, CPU=16, `MaxCpuCount=0 xUnit.MaxParallelThreads=0`)
- **Pre-edit / RED (`red/`, before production edit):**
  - Build exit `0` (`17.53s`), test exit `1` (`3.03s`), TRX `2 total / 1 passed / 1 failed / 0 skipped`:
    - `Selected_preboil_volume_with_skipped_fermentable_mass_withholds_derived_bitterness_until_selected_gravity_present`: **Passed** (existing mass guard already held for selected volume, reported honestly).
    - `Selected_gravity_notes_preserve_full_raw_decimal_precision_without_trailing_zeros_invariantly`: **Failed** — `Expected: "...Raw=1.0450004 SG (Hydrometer)" | Actual: "...Raw=1.045 SG (Hydrometer)"`.
- **Focused (`focused/`, filter `BrewSessionForecast|BrewSessionActualForecast|BrewSessionAnalysisRead`):**
  - `dotnet build server/BrewBotApp.slnx -c Release -m`: exit `0` (`26.65s`, 0W/0E)
  - Concurrent `Application.Tests`: exit `0` (`3.15s`), TRX `81 total / 81 passed / 0 failed / 0 skipped`
  - Concurrent `Infrastructure.Tests`: exit `0` (`10.78s`), TRX `12 total / 12 passed / 0 failed / 0 skipped`
- **Style & Diff (`style/`, wall `77.84s`):**
  - `dotnet tool restore`: exit `0` (`0.48s`); `format style`: exit `0` (`34.83s`); `csharpier`: exit `0` (`1.58s`); `check-code-style.ps1`: exit `0` (`40.75s`); `git diff --check`: exit `0`; `git status --short`: exit `0`; `git diff --numstat`: exit `0`
- **Final (`final/`):**
  - `dotnet build server/BrewBotApp.slnx -c Release -m`: exit `0` (`3.8s`, 0W/0E)
  - Concurrent full `Application.Tests`: exit `0` (`3.78s`), TRX `1301 total / 1301 passed / 0 failed / 0 skipped`
  - Concurrent full `Infrastructure.Tests`: exit `0` (`199.39s`), TRX `3173 total / 3173 passed / 0 failed / 0 skipped`

## Gaps / Cleanup / Retained Evidence
- **Unselected / out of scope:** Integration tests and live DB migrations not run (offline unit-test task per plan).
- **Cleanup:** Temporary lock/replace files cleaned in `finally`. Pre-existing untracked docs/assets untouched.
- **Retained evidence:** `.artifacts/forecast-selected-inputs-717/` (`red`, `focused`, `style`, `final`). `.artifacts/phase2-717-prep/` untouched.
- **Commands / writes:** All task writes and commands are stopped before publishing `RESULT`.

## Codex acceptance 720
Reviewed during gates: only invariant raw text changes (28 optional decimal
places); corrected SG and formula/IDs are independently checked. Confirmed
RED 1.045 vs 1.0450004, existing selected-volume partial mass guard green,
and focused 81 + 12. Both branches retain withheld FG/ABV; only selected
corrected gravity restores IBU. No read-path or DB change.
Independent restore/style/CSharpier/style script/diff check and Release -m
build passed (0 warnings/errors). Parallel offline runs (16 CPUs,
MaxCpuCount=0, MaxParallelThreads=0), both exit 0, TRX passed/failed/skipped:
Application 1301/0/0 (4.19s), Infrastructure 3173/0/0 (207.75s).
Removed scoped forecast-selected-inputs-717 and forecast-selected-inputs-720 evidence after review.
