# P2-FORECAST-CORRECTION-MAPPING — Antigravity Report

- **Task:** `P2-FORECAST-CORRECTION-MAPPING` (BRE-12 e05ba21cddac P2 #4)
- **Session / seq:** `cc8ffed1-c995-4960-a96a-1085f478f736` / claimed `725 -> 726`, result `727`
- **Branch / base HEAD:** `feat/application` / `da41d08` (test-only; no production changes, commits, or pushes)

## Changed files (`git diff --numstat`)
- `209 / 34` `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewSessionAnalysisReadRepositoryTests.cs`
- `3 / 3` `server/tests/BrewBotApp.Application.Tests/BrewSessions/BrewSessionForecastInputsTests.cs`
- Added this report: `docs/superpowers/reports/2026-12-27-forecast-correction-mapping-antigravity.md`

## Implementation summary
- Converted `LoadForecastSourceAsync_projects_both_selected_preboil_roles_in_one_query_and_excludes_unselected_superseded_fg_and_foreign` to a `[Theory]` with `Hydrometer` and `Refractometer` variants, retaining superseded, unselected, FG, PostBoilVolume, archived, cross-owner, selection table access count, and no-write checks.
- Extended private `MakeRev` with optional defaulted parameters (`timePrecision`, `temperatureC`, `calibrationTemperatureC`, `instrumentOffset`, `instrumentOffsetUnit`, `wortCorrectionFactor`) so other tests in the file remain unchanged.
- Set `TimePrecision = "Instant"` (matching `ck_measurement_revision_value_time_precision` / `ck_measurement_revision_precision`) and `Method = "Volumetric"` (matching `ck_measurement_revision_value_method`) on all timestamped/volume rows in this test.
- Verified both selected roles through real `LoadForecastSourceAsync` and real `BrewMeasurementCorrectionService(new MeasurementCorrectionCalculator(), new UnitConversionCalculator())`:
  - `SelectedPreBoilVolume`: `25 L Volumetric PreBoil BeforeAlcohol` -> exact IDs/metadata/nulls, `Calculated`, `unit_conversion_volume` `1.0.0`, `25000 ml`.
  - `Hydrometer`: `1.046 SG`, `TemperatureC = 60m`, `CalibrationTemperatureC = 20m`, `InstrumentOffset = 0.002m`, `InstrumentOffsetUnit = "SG"` -> exact IDs/metadata, `Calculated`, `hydrometer_temp_lyons` `1.0.0`, unit `SG`, matches independent literal input, non-identical to raw, swapped temperatures (`20/60`), and missing offset.
  - `Refractometer`: `12.48 Brix BeforeAlcohol`, `WortCorrectionFactor = 1.04m` -> exact IDs/metadata, `Calculated`, `refractometer_wcf` `1.0.0`, unit `Brix`, `CorrectedValue == 12m`, `DerivedExtractBrix == 12m`, non-identical to raw (`12.48m`) and missing WCF.
- Replaced invalid volume methods (`KettleSightGlass`, `SightGlass`, `KettleScale`) in the 3 positive examples in `BrewSessionForecastInputsTests.cs` with `Volumetric`.

## Verification evidence (`.artifacts/forecast-correction-mapping-725/`, CPU=16, `RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`)
- Coverage gap task (not a production bug); no artificial production RED performed.
- **Initial compile:** `focused/build.log` failed `CS8858` (used `with` on EF entity class `MeasurementRevisionRow`); switched to optional parameters on `MakeRev`.
- **Focused (`focused/`):**
  - `dotnet build server/BrewBotApp.slnx -c Release -m` (`build2.log`): exit `0`, `0W/0E` (`9.81s`).
  - `Application.Tests` filter `FullyQualifiedName~BrewSessionForecast|FullyQualifiedName~BrewSessionActualForecast|FullyQualifiedName~BrewSessionAnalysisRead`: exit `0` (`3.15s`), TRX `83/83 passed`.
  - `Infrastructure.Tests` same filter: exit `0` (`10.9s`), TRX `13/13 passed` (both theory variants green).
- **Style & diff (`style/`, `79.47s` total):** `dotnet tool restore` exit `0`; `dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore` exit `0`; `dotnet csharpier format .` exit `0`; `./scripts/check-code-style.ps1` exit `0`; `git diff --check` exit `0`.
- **Final build & concurrent full unit suites (`final/`):**
  - `dotnet build server/BrewBotApp.slnx -c Release -m` exit `0`, `0W/0E` (`2.54s`).
  - `Application.Tests` (`--no-build`): exit `0` (`3.91s`), TRX `1303 total / 1303 executed / 1303 passed / 0 failed / 0 skipped`.
  - `Infrastructure.Tests` (`--no-build`): exit `0` (`195.67s`), TRX `3174 total / 3174 executed / 3174 passed / 0 failed / 0 skipped`.

## Limitations & unselected checks
- Offline unit/repository fixture only; no live PostgreSQL DB claim or integration test runs.
- Existing `MakeRev` default `timePrecision = "Exact"` was left unchanged for unrelated tests outside this task's scope; this test explicitly passes `"Instant"`.
- Untracked pre-existing repo files and `.artifacts/phase2-*-prep/` were left untouched.

## Cleanup & stop status
- Retained logs and TRX files under `.artifacts/forecast-correction-mapping-725/` for Codex inspection; no stray temporary files created.
- `.agent-exchange/STOP` absent. All task writes and commands are stopped before publishing `RESULT`.

## Codex acceptance 728
Reviewed during gates: positive fixtures match method/time constraints,
both IDs and correction metadata reach the real service; the controls
distinguish swapped temperatures, absent offset and missing WCF. Focused
83 + 13 passed. Clarified report: current counter observes GetTable, not
SQL execution. No PostgreSQL execution claimed or production changes.
Independent restore/style/CSharpier/style script/diff check and Release -m
build passed (0 warnings/errors). Parallel offline runs (16 CPUs,
MaxCpuCount=0, MaxParallelThreads=0), both exit 0, TRX passed/failed/skipped:
Application 1303/0/0 (4.1s), Infrastructure 3174/0/0 (204.03s).
Removed scoped forecast-correction-mapping-725 and forecast-correction-mapping-728 evidence after review.
