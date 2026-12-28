# P2-ACTUAL-CALIBRATION-23 — Implementer Report (Antigravity)

- **Branch / Base:** `feat/application` at `26135d4` (no stage/commit/push, no production/migration/manifest/seed/fixture edits)
- **Plan:** `docs/superpowers/plans/2026-12-28-actual-calibration-coverage.md`
- **CPU / Concurrency:** `16` logical CPUs; `run-task-gates.ps1` (`-m`, `RunConfiguration.MaxCpuCount=0`, `xUnit.MaxParallelThreads=0`, concurrent `Application.Tests` + `Infrastructure.Tests`)
- **Final status:** `outcome=completed`, `tests_final=true`, `commands_stopped=true`

## Independent Audit & Verdicts (Reviewed SHA & Current HEAD `26135d4`)

1. **`23.1` (`ExternalReview/brewbot-review-e8eb984ebbcf.md:9`) — Confirmed boundary & coverage gap (no product defect):**
   - At `e8eb984ebbcf` the plan proposed adding calibration and temperature (the fixture did not yet assign them). At `26135d4`, `ActualResultFixtureData.cs:410-455,845-875` sets `CalibrationTemperatureC = 20m` manually on OwnerC's hydrometer density revisions (`RevOg1`, `RevFg1`, `RevFg2`, `RevPreBoil1`, `RevOldPreBoil1`, `RevLegacy1`) with `DeviceId = null`, while `EquipmentReadFixtureData.cs:336-375` has only 3 devices (owners A/B).
   - `BrewMeasurementWriteRepository.cs:805-832` copies `CalibrationTemperatureC` only from an active owned `MeasurementDeviceRow`; explicit `Method = "Hydrometer"` without `DeviceId` leaves `CalibrationTemperatureC = null`, yielding `Unavailable` / `MissingCalibrationTemperature`.
   - **Edits:**
     - `server/tests/BrewBotApp.TestSupport/Postgres/Reads/ActualResultGetMaintenance.md`: documented the explicit calibration write-path boundary for `actual-results-v1` while preserving all frozen identities.
     - `server/tests/BrewBotApp.Postgres.IntegrationTests/Commands/BrewMeasurementSlice8BDatabaseTests.cs`: added `Slice8B_owned_hydrometer_persists_calibration_snapshot_and_calculated_correction_while_deviceless_hydrometer_is_unavailable` reusing the seeded owner/session + owned 20 °C hydrometer equipment/device, verifying `RecordAsync -> ChangeSelectionAsync` and fresh-context `MeasurementRevisionRow` (`DeviceId`, `DeviceNameSnapshot`, `Method`, `TemperatureC`, `CalibrationTemperatureC`) and `MeasurementCorrectionRow` (`Calculated`/`hydrometer_temp_lyons`/`1.0.0`/`1.05000 SG` vs explicit `Hydrometer` without device -> `null` calibration and `Unavailable`/`MissingCalibrationTemperature`).
     - `server/tests/BrewBotApp.Application.Tests/BrewMeasurements/BrewMeasurementCorrectionServiceTests.cs`: added `Hydrometer_20C_with_calibration_calculates_and_without_calibration_returns_MissingCalibrationTemperature` offline positive/negative contrast asserting `DiagnosticCodes.MissingCalibrationTemperature`.

2. **`23.2` (`ExternalReview/brewbot-review-e8eb984ebbcf.md:15`) — Confirmed historical plan mismatch; no repo edit needed:**
   - Historical plan `docs/superpowers/plans/2026-12-17-brew-actual-results-get-profile-fix.md:94-99,115,126-130` restricted temp paths to `.artifacts/APP-MES-08C-GET-PROFILE-FIX/` + GET runner output and inherited broad workspace formatting from `2026-12-16-brew-actual-results-get-provision.md:156-169`, even though `ActualResultReadFixtureProfileTests.cs:261-263,332-334` writes GUID temp dirs under `.artifacts/actual-results-profile-registration/{regeneration-tests,settings-tests}` and `ActualResultGetSeedTests.cs:207-236` writes under `.artifacts/actual-results-get-seed-tests/` (each deleted in `finally`).
   - Historical plans were left untouched. Current scope distinguishes authorized repo source edits from Git-ignored build/test outputs and per-test temp roots, and formats only touched C# files.

3. **`10.5` (`ExternalReview/brewbot-review-0257bd5181e3.md:43`) — Confirmed implemented; added missing mixed-metric coverage:**
   - At `0257bd5181e3` only docs existed; at `26135d4`, `BrewActualResultCalculator.Measurements.cs:56-90` already guards each volume via `BrewMeasurementNumeric.FitsNumeric18_6(value)` and `BrewActualResultVolumeTests.cs` already covered `999_999_999_999.99 ml`, `1_000_000_000_000 ml`, `0 ml`, `0.001 ml`, and 7th-decimal rejection.
   - **Edit:** `server/tests/BrewBotApp.Application.Tests/BrewMeasurements/BrewActualResultVolumeTests.cs`: added `Unrepresentable_1e12_ml_volume_preserves_valid_correction_and_independent_og_fg_abv` proving valid OG/FG `AbvPercent` (`5.32%`, `asbc_balling_abv` `1.0.0`) is retained independently when `PostBoilVolume` at `1_000_000_000_000 ml` has a valid `Calculated` correction but is `null` with `POST_BOIL_VOLUME_UNREPRESENTABLE`.

## Verification Evidence (Coverage-Only Baseline & Final Offline Gates)

- **Baseline (`26135d4`, pre-edit):**
  - `./scripts/run-task-gates.ps1 -OutDir .artifacts/cal23/baseline -Phase baseline -SkipFull -FocusedProject app -FocusedFilter 'FullyQualifiedName~BrewActualResultVolume|FullyQualifiedName~BrewMeasurementCorrection'`
  - Exit `0`, `ALL_PASSED=True`: `diff-check` `0.1s`, `git-status` `0.09s`, `build` `0W/0E` `40.77s`, `focused` `18/18` `2.93s` (`.artifacts/cal23/baseline/summary.json`, `.artifacts/cal23/baseline/trx-focused/focused.trx`).
- **Formatting (touched C# files only):**
  - `dotnet csharpier format server/tests/BrewBotApp.Application.Tests/BrewMeasurements/BrewMeasurementCorrectionServiceTests.cs server/tests/BrewBotApp.Application.Tests/BrewMeasurements/BrewActualResultVolumeTests.cs server/tests/BrewBotApp.Postgres.IntegrationTests/Commands/BrewMeasurementSlice8BDatabaseTests.cs` -> exit `0` (`Formatted 3 files in 964ms`).
- **Final (post-edit, no subsequent edits):**
  - `./scripts/run-task-gates.ps1 -OutDir .artifacts/cal23/final -Phase final -FocusedProject app -FocusedFilter 'FullyQualifiedName~BrewActualResultVolume|FullyQualifiedName~BrewMeasurementCorrection'`
  - Exit `0`, `ALL_PASSED=True`: `diff-check` `0.08s`, `git-status` `0.08s`, `build` `0W/0E` `11.65s` (builds `BrewBotApp.Postgres.IntegrationTests`), `focused` `20/20` `2.54s`, `app` `1309/1309` `3.83s`, `infra` `3557/3557` `54.69s`, `CONCURRENT_WALL=56.71s`.
  - Retained evidence: `.artifacts/cal23/final/summary.json`, `.artifacts/cal23/final/trx-focused/focused.trx`, `.artifacts/cal23/final/trx-app/app.trx`, `.artifacts/cal23/final/trx-infra/infra.trx`.

## Cleanup, Limitations & Deferred PG Boundary

- **Diff:** 4 allowlisted files modified (`+288/-0`), `git diff --check` exit `0`; no untracked files removed, no manifests/seeds/fixtures/production code modified.
- **Deferred / unselected checks:** `BrewBotApp.Postgres.IntegrationTests` (including the new Slice 8B hydrometer test) was compiled in Release (`0W/0E`) and **not** executed against PostgreSQL per task boundary.
- **Stop confirmation:** All task writes and verification commands have stopped before `RESULT` publication.
