# P2-FORECAST-INPUTS — Antigravity/Gemini Report

- **Task ID:** `P2-FORECAST-INPUTS`
- **Plan:** `D:\Projects\brewbotappfromscratch\docs\superpowers\plans\2026-12-26-forecast-inputs.md`
- **Branch / Base HEAD:** `feat/application` @ `4cc3870fffca2adfdc64f96c8ec6000aaee6471e`
- **Session ID:** `3110c073-c8d0-4493-bd8e-632cfea610d5`
- **Mailbox Claim:** sequence `567 -> 568` (`READY -> RUNNING`)
- **Outcome:** `completed` (awaiting Codex independent acceptance and commit; no commit, merge, or push performed)
- **Authoritative references read:** `AGENTS.md`, `GEMINI.md`, `docs/agent-file-protocol.md`, `docs/decisions/2026-10-07-product-clarifications.md` (128–141), `docs/superpowers/specs/2026-12-14-brew-session-usage-forecast-timeline-design.md`, `docs/superpowers/reports/2026-12-24-forecast-sources-audit-acceptance-codex.md`, `docs/agent-tools/sessions/usage-and-analysis.md`.

## Summary of Changes

1. [`BrewSessionActualForecastQuery.cs`](file:///D:/Projects/brewbotappfromscratch/server/src/BrewBotApp.Application/BrewSessions/Models/Queries/BrewSessionActualForecastQuery.cs)
   - Appended optional parameters after `IncludeArchived`: `decimal? PreBoilVolumeMl = null`, `decimal? BoilGravitySg = null`, `decimal? BoilGravityBrix = null`, `decimal? YeastApparentAttenuationPercent = null`.
   - No actor input added; positional compatibility with existing callers preserved.

2. [`BrewSessionAnalysisQueries.cs`](file:///D:/Projects/brewbotappfromscratch/server/src/BrewBotApp.Application/BrewSessions/Queries/BrewSessionAnalysisQueries.cs)
   - Kept existing access, ID, archive, `EfficiencyPercentOverride`, `EfficiencyBasisOverride`, `KettleLossMlOverride`, and `IbuMethod` validation/normalization precedence before new validations and before repository access.
   - Reused `BrewPlanValidation.TryNormalizeNumeric` (rounding to 6 decimals `AwayFromZero` without mutating caller query) for `PreBoilVolumeMl` (`0.000001..999999999999.999999`) and `YeastApparentAttenuationPercent` (`0..110`).
   - Enforced mutual exclusivity for `BoilGravitySg` and `BoilGravityBrix` (both supplied -> `InvalidRequest`, `Field = "BoilGravityBrix"`).
   - Validated `BoilGravitySg` (`0.980..1.250`) and `BoilGravityBrix` (`-5..50`) before repository access, returning `InvalidRequest` with the offending property name.
   - Passed normalized `PreBoilVolumeMl` and `YeastApparentAttenuationPercent` in `normalizedQuery` to the calculator.

3. [`BrewSessionActualForecastCalculator.cs`](file:///D:/Projects/brewbotappfromscratch/server/src/BrewBotApp.Application/BrewSessions/BrewSessionActualForecastCalculator.cs)
   - Passed `BoilGravitySg`, `BoilGravityBrix`, `PreBoilVolumeMl`, and `effectiveAttenuation = query.YeastApparentAttenuationPercent ?? source.YeastApparentAttenuationPercent` (explicit `0` overrides source) into `IBrewRecipeAndBatchCalculator.CalculateRecipeSummary`.
   - Did not introduce any new formula, did not touch shared formulas, persistence, schema, timing (#10), or mapping (#12).
   - Preserved finding #11 volume normalization, raw `PlannedTargets`, empty-usage early return (`NoActualIngredients`), and explicit option precedence.
   - Exposed applied inputs and provenance as invariant-culture (`CultureInfo.InvariantCulture`) `BrewSessionForecastAssumption` entries (`BoilGravitySg`, `BoilGravityBrix`, `PreBoilVolumeMl`, `YeastApparentAttenuationPercent` with `ExplicitInput` / `BrewPlanSnapshot` source labels; notes indicate when explicit boil gravity supersedes `PreBoilVolumeMl` or overrides source attenuation). Avoided duplicating `YeastApparentAttenuationPercent` from `summary.Assumptions` when already emitted with accurate provenance.
   - Preserved `batchRecalc.Assumptions` and `summary.Assumptions`, and collected stable, case-sensitive `Ordinal`-deduplicated diagnostic codes from `Errors`, `MissingInputs`, and `Warnings` of both `batchRecalc` and `summary` even when `Data` is `null`.
   - Tracked `actualUsageIds` and `hasRelevantHops` so:
     - Missing hop mass emits `MissingHopMass:{usageId}`, adds `usageId` once to `ExcludedUsageIds`, sets `IsBitternessIncomplete = true`, and withholds partial `PredictedIbu`.
     - Missing AA, missing timing, missing boil gravity, excluded hops from `CalculateBitterness`, missing `Bitterness` data, `TotalIbu.Status != MetricStatus.Calculated`, or skipped/null-data summary calculation when relevant hops exist all set `IsBitternessIncomplete = true` and withhold `PredictedIbu`.
     - `ExcludedUsageIds` deduplicates actual usage IDs only (never recipe/plan line IDs).
     - Missing attenuation alone or absence of hops does not falsely set `IsBitternessIncomplete`. Independent valid metrics remain populated.

4. [`BrewSessionForecastInputsTests.cs`](file:///D:/Projects/brewbotappfromscratch/server/tests/BrewBotApp.Application.Tests/BrewSessions/BrewSessionForecastInputsTests.cs) (new)
   - Added 10 behavioral tests through the public query (and one direct `Compute` error-preservation test) using the real `BrewRecipeAndBatchCalculator`, plus targeted spy/stub calculators for request capture and null-data diagnostic merging:
     - Derived boil gravity with 25000.5 ml pre-boil + 76.5% attenuation (invariant formatting under `ru-RU`), positive IBU/FG/ABV.
     - Omitting boil gravity/pre-boil -> `MissingBoilGravity`, null IBU, `IsBitternessIncomplete = true`, actual hop `UsageId` excluded once, FG/ABV/OG/color/volume preserved.
     - Omitting attenuation -> `MissingYeastAttenuation`, null FG/ABV, `IsBitternessIncomplete = false`, positive IBU and derived gravity preserved.
     - Direct SG and Brix precedence over `PreBoilVolumeMl` derivation.
     - Explicit attenuation (including `0%`) overriding source (`BrewPlanSnapshot` -> `ExplicitInput`).
     - No hops + missing attenuation -> `IsBitternessIncomplete = false`, `PredictedIbu = 0m`.
     - Missing hop mass, form, AA, timing, and unavailable calculation (`MashExtraction` without `KettleLossMl`) -> incomplete, null partial IBU, actual usage IDs deduplicated and no plan line IDs leaked.
     - Preservation of batch/summary assumptions and distinct `Ordinal` diagnostic codes (`ErrA`, `MissA`, `WarnA`, `ErrB`, `MissB`, `warnA`) when `Data = null`.
     - Direct `Compute` preserving `OutOfRangeGravity` when real calculator returns `Data = null`.
     - Input validation ranges, exclusivity (`BoilGravityBrix`), normalization (`AwayFromZero` 6 decimals without mutating caller query), and boundary acceptance before repository load.
     - Authentication denial, cross-owner `NotFound`, read-only viewer access, and raw `PostBoil` `PlannedTargets` preservation (#11).

5. [`usage-and-analysis.md`](file:///D:/Projects/brewbotappfromscratch/docs/agent-tools/sessions/usage-and-analysis.md)
   - Updated the `brew_session_forecast_actual` tool card with the 4 new inputs, ranges/normalization/exclusivity, provenance assumptions, diagnostic preservation, incomplete-bitterness contract, and explicit note that automatic pre-boil measurement selection belongs to the next repository slice.

`BrewSessionForecastOptionsTests.cs` required no edits; all existing option tests passed unchanged.

## Environment & Concurrency

- **Logical CPUs:** `16`
- **Test parallelism:** `RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`
- **Solution build:** `-c Release -m`
- **Test projects:** `BrewBotApp.Application.Tests` and `BrewBotApp.Infrastructure.Tests` executed concurrently with `--no-build` and separate unique TRX directories.

## TDD RED Evidence (before implementation edits)

An initial RED build failed due to a typo in the new test stub (`Formulas:` instead of `FormulasUsed:`). After fixing the stub constructor parameter name:

- **Build:** `dotnet build server/BrewBotApp.slnx -c Release -m` -> `exit=0`, `4784 ms`, `16 CPUs` (`.artifacts/forecast-inputs-567/red-build-2.log`)
- **Filtered RED run:** `dotnet test server/tests/BrewBotApp.Application.Tests/BrewBotApp.Application.Tests.csproj -c Release --no-build --filter "FullyQualifiedName~BrewSessionForecastInputsTests" --logger trx --results-directory .artifacts/forecast-inputs-567/red-trx-f5521e4b -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`
- **Result:** `executed=11 passed=0 failed=11 skipped=0`, `elapsed=2979 ms`, `exit=1` (`.artifacts/forecast-inputs-567/red-test.log`, `.artifacts/forecast-inputs-567/red-trx-f5521e4b/Kanstantsin_DESKTOP-GC5CBVH_2026-12-26_14_57_07_net10.0.trx`).
- **Actual behavioral RED failures:**
  - `Forecast_validates_new_input_ranges_exclusivity_and_normalization_before_repository`: `Expected PreBoilVolumeMl=0 to fail`
  - `Forecast_explicit_attenuation_including_zero_overrides_source_attenuation`: `Expected: "BrewPlanSnapshot", Actual: "ExplicitInput"`
  - `Forecast_explicit_boil_gravity_sg_and_brix_take_precedence_over_preboil_derivation`: `DerivedBoilGravitySg` assumption missing
  - `Forecast_omitting_attenuation_reports_MissingYeastAttenuation_without_marking_bitterness_incomplete`: `MissingYeastAttenuation` missing from `Diagnostics`
  - `Direct_compute_preserves_real_calculator_error_codes_when_summary_data_is_null`: `OutOfRangeGravity` missing from `Diagnostics`
  - `Forecast_with_preboil_volume_and_attenuation_derives_gravity_and_computes_ibu_fg_abv_invariantly`: `LastSummaryRequest.PreBoilVolumeMl` was `null`
  - `Forecast_preserves_assumptions_and_distinct_ordinal_diagnostics_when_calculator_returns_no_data`: `IsBitternessIncomplete` was `false`
  - `Forecast_enforces_auth_owner_denial_raw_plan_preservation_and_read_only_access`: `PredictedIbu > 0` was `false`
  - `Forecast_omitting_boil_gravity_and_preboil_volume_reports_MissingBoilGravity_and_keeps_fg_abv`: `MissingBoilGravity` missing from `Diagnostics`
  - `Forecast_without_hops_and_without_attenuation_does_not_flag_bitterness_incomplete`: `MissingYeastAttenuation` missing from `Diagnostics`
  - `Forecast_missing_hop_data_marks_incomplete_withholds_partial_ibu_and_reports_actual_usage_ids_once`: `IsBitternessIncomplete` was `false`

Note: Discovering the `Expected: "BrewPlanSnapshot", Actual: "ExplicitInput"` mismatch in RED revealed that `BrewRecipeAndBatchCalculator.CalculateFermentationAndAlcohol` emits `YeastApparentAttenuationPercent` with `AssumptionSource.ExplicitInput` regardless of origin, so the calculator adapter suppresses that duplicate entry and emits the accurate provenance label.

## Verification Gates (GREEN)

### Formatting & Static Checks

| Command | Exit | Elapsed | Log |
| --- | ---: | ---: | --- |
| `dotnet tool restore` | 0 | 471 ms | `.artifacts/forecast-inputs-567/tool-restore.log` |
| `dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore` | 0 | 33553 ms | `.artifacts/forecast-inputs-567/format-style.log` |
| `dotnet csharpier format .` | 0 | 1374 ms | `.artifacts/forecast-inputs-567/csharpier.log` |
| `./scripts/check-code-style.ps1` | 0 | 40522 ms | `.artifacts/forecast-inputs-567/check-style.log` |
| `git diff --check` | 0 | — | `.artifacts/forecast-inputs-567/diff-check.log` |

### Focused GREEN Run (before formatting pass; no logic edits after)

- `dotnet build server/BrewBotApp.slnx -c Release -m` -> `exit=0`, `4215 ms`, `16 CPUs` (`.artifacts/forecast-inputs-567/green-focus-build.log`)
- `BrewSessionForecast` filter (`BrewSessionForecastInputsTests` + `BrewSessionForecastOptionsTests` + `BrewSessionForecastVolumeTests`): `status=PASS passed=27 failed=0 skipped=0 executed=27 elapsed=2728 ms exit=0` (`.artifacts/forecast-inputs-567/green-focus-78f05a11/`)

### Final Build & Concurrent Test Suites (after final formatting)

- `dotnet build server/BrewBotApp.slnx -c Release -m` -> `exit=0`, `4104 ms`, `16 CPUs` (`.artifacts/forecast-inputs-567/final-build.log`)
- Initial `Start-Process` parallel run completed with `1248/1248` and `3054/3054` passing and `outcome=Completed`, but PowerShell's `Start-Process -PassThru` returned `$null` for `ExitCode`. Superseded and re-run cleanly via `System.Diagnostics.Process` to capture verified integer exit codes:
  - Wall time (parallel): `159036 ms` (`16 CPUs`)
  - `BrewBotApp.Application.Tests` (`--no-build`, `-c Release`): `status=PASS passed=1248 failed=0 skipped=0 executed=1248 elapsed=3859 ms exit=0` (`.artifacts/forecast-inputs-567/verify-app-a0df8255/Kanstantsin_DESKTOP-GC5CBVH_2026-12-26_15_02_48_net10.0.trx`, `.artifacts/forecast-inputs-567/verify-app.stdout.log`, `.artifacts/forecast-inputs-567/verify-app.stderr.log`)
  - `BrewBotApp.Infrastructure.Tests` (`--no-build`, `-c Release`): `status=PASS passed=3054 failed=0 skipped=0 executed=3054 elapsed=158848 ms exit=0` (`.artifacts/forecast-inputs-567/verify-infra-15c8542c/Kanstantsin_DESKTOP-GC5CBVH_2026-12-26_15_02_49_net10.0.trx`, `.artifacts/forecast-inputs-567/verify-infra.stdout.log`, `.artifacts/forecast-inputs-567/verify-infra.stderr.log`)

### Unselected / Deferred Checks

- No SQL, database read path, persistence, or schema changes were made; therefore no GET integration tests, PostgreSQL database tests, or round-trip suites were run per the targeted integration policy.

## Scope & Git Status

Modified / added task files (strictly within allowlist):
- `docs/agent-tools/sessions/usage-and-analysis.md`
- `server/src/BrewBotApp.Application/BrewSessions/BrewSessionActualForecastCalculator.cs`
- `server/src/BrewBotApp.Application/BrewSessions/Models/Queries/BrewSessionActualForecastQuery.cs`
- `server/src/BrewBotApp.Application/BrewSessions/Queries/BrewSessionAnalysisQueries.cs`
- `server/tests/BrewBotApp.Application.Tests/BrewSessions/BrewSessionForecastInputsTests.cs`
- `docs/superpowers/reports/2026-12-26-forecast-inputs-antigravity.md`

Pre-existing untracked files outside this task were left untouched.

## Limitations & Follow-Up

- Automatic selection of current session pre-boil measurements is intentionally out of scope for this Application slice and belongs to the next repository slice.
- Timing handling (#10) and canonical mapping (#12) remain unchanged.
- Existing `BrewSessionForecastAssumption` for `Extract:{usage.UsageId}` was left untouched outside the new input assumptions.

## Cleanup & Retained Evidence

- **Deleted (superseded temporary outputs):** `.artifacts/forecast-inputs-567/red-build.log`, `red-trx/`, `app-tests.{stdout,stderr}.log`, `infra-tests.{stdout,stderr}.log`, `green-app-*`, `green-infra-*`.
- **Retained under `.artifacts/forecast-inputs-567/` for Codex acceptance:**
  - `red-build-2.log`, `red-test.log`, `red-trx-f5521e4b/` (RED behavioral evidence)
  - `tool-restore.log`, `format-style.log`, `csharpier.log`, `check-style.log`, `diff-check.log`
  - `green-focus-build.log`, `green-focus-test.log`, `green-focus-78f05a11/`
  - `final-build.log`, `verify-app.stdout.log`, `verify-app.stderr.log`, `verify-app-a0df8255/`, `verify-infra.stdout.log`, `verify-infra.stderr.log`, `verify-infra-15c8542c/`
- **Cleanup failures:** none.

## Stop Confirmation

All task commands, builds, tests, and file writes for `P2-FORECAST-INPUTS` have stopped before publishing `RESULT`.

## Codex acceptance — sequence 570
Reviewed source, tests, card and RED/ GREEN evidence. Corrected card field names and
report test count/example. No persistence read change; no integration selected.
16 CPUs, Release, same commands and parallel settings as above. Restore/style/format/
check/diff/build exit 0 (0.52/35.86/1.19/43.78/0.05/2.61 s).
Application PASS 1248/0/0 4.02s exit=0
Infrastructure PASS 3054/0/0 173.16s exit=0
Removed scoped logs and TRX for 567 and 570 after verification; report retained.
Automatic selection remains separate.
