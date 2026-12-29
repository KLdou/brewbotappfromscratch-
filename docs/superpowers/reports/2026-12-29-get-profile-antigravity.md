# P2-GET-PROFILE — Antigravity Report

- **Task:** `P2-GET-PROFILE` (positive GET proof on profile B `session-analysis-v1`)
- **Session:** `f42561e0-2648-4cfc-9950-6dfb299687af`
- **Outcome:** `completed`
- **tests_final:** `true`

## Changed Files

- `server/tests/BrewBotApp.Get.IntegrationTests/Queries/BrewSessionAnalysisReadTests.cs`
- `docs/superpowers/reports/2026-12-29-get-profile-antigravity.md`
- Preserved Codex's `server/tests/BrewBotApp.Get.IntegrationTests/PersistentGetFixture.cs` intact. No staging, commits, config edits, or DB mutations.

## Reconciliation Summary

- **Frozen RED:** `.artifacts/getdi-c79c0f8f7f2a4485bb1a89fe84e96d36/session-analysis-v1.trx` failed at `BrewSessionAnalysisReadTests.cs:101` (`Assert.Single` on `Extract:{UsageNullCanonical}` returned empty `Assumptions` on unchanged live `session1Id`).
- **Root cause (expected behavior per `bb0ba1c`, `91548f4`, `846f6e3`):** Seeded `Saved Revision 5` has `TargetVolumeMl=0`, `TargetOgBrix=0`, `PlanEfficiencyPercent=0`. `BrewSessionActualForecastCalculator.Compute` now refuses to emit applied reference provenance when zero/missing targets prevent batch and summary evaluation.
- **Test update:**
  - On unchanged live `session1Id`, explicitly proved zero targets (`0m`), null predictions (`PredictedIntoFermenterMl`, `PredictedPostBoilMl`, `OgAtOriginalVolumeSg`, `OgAtOriginalVolumeBrix`, `PredictedColorEbc`), diagnostics (`TargetVolumeNotPositive`, `SummaryVolumeUnavailable`), and absence of inaccurate `Extract`/`Moisture`/`Color` reference assumptions.
  - On the existing positive probe (`lateOnlyForecast` from real B `source` with positive targets), preserved exact `CanonicalReference` provenance for `Extract` (`81.25% (DryBasis)`) and `Moisture` (`4.5%`) with `CanonicalIngredientId`, `ReferenceId`, and `ReferenceRevision=2`, preserved zero-color protection (no `Color` reference fallback, `PredictedColorEbc == 0m`), exact AsIs math (`77.59375%` vs rev1 `78.5%`), and archive/owner denials + zero-mutation/empty `ChangeTracker` assertions.

## `GetScenario` Mappings (`BrewSessionAnalysisReadTests`)

All 4 `[Fact]` methods were already tagged (no untagged analysis Facts; catalog untouched):

- `ForecastActualCompositionAsync_reads_live_postgresql_session_and_enforces_ownership_and_archival` -> `sessions.forecast`
- `Forecast_uses_latest_reference_for_late_mapped_usage_preserves_zero_color_and_enforces_isolation` -> `sessions.forecast.analysis`
- `Forecast_source_selects_owner_c_preboil_gravity_and_computes_selected_measurement_provenance` -> `sessions.forecast.analysis`
- `ListSessionTimelineAsync_reads_typed_correction_and_legacy_null_metadata_on_session_analysis_profile` -> `sessions.timeline`

## Verification & Retained Evidence

All commands ran on final unchanged inputs; child-only `BREWBOT_TEST_READ_ENV_FILE` and `BREWBOT_TEST_GET_ENV_FILE` pointed to `D:\Projects\brewbotappfromscratch\.artifacts\persistent-get-databases\session-analysis-v1\.env.get-tests.local` (SELECT-only).

1. **Release build:** `dotnet build server\BrewBotApp.slnx -c Release -m`
   - Exit: `0`, Elapsed: `23.59s`, Concurrency: `-m`
   - Log: `.artifacts/getprofile/build-release.log`
2. **Filtered GET tests:** `dotnet test server/tests/BrewBotApp.Get.IntegrationTests/BrewBotApp.Get.IntegrationTests.csproj -c Release --framework net10.0 --no-build --no-restore --filter FullyQualifiedName~BrewSessionAnalysisReadTests --logger "trx;LogFileName=brew-session-analysis-read-tests.trx" --results-directory .artifacts/getprofile -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`
   - Exit: `0`, Elapsed: `13.25s` (test execution `3 s`), Concurrency: `MaxCpuCount=0`, `MaxParallelThreads=0`
   - Result: `4 passed, 0 failed, 0 skipped`
   - Log: `.artifacts/getprofile/test-analysis.log`
   - TRX: `.artifacts/getprofile/brew-session-analysis-read-tests.trx`

## Cleanup, Limitations & Stop Confirmation

- No temporary files left in tracked directories; retained logs/TRX only in ignored `.artifacts/getprofile/`.
- Unselected checks: full A/B GET suites and unit suites were not run per bounded plan scope.
- **Confirmed:** All task writes and commands have stopped prior to publishing `RESULT`.

## Codex acceptance
16 logical CPUs; Release -m, MaxCpuCount=0, MaxParallelThreads=0.
Codex ran SELECT-only fixture.profile A 6/6 (21.05s exit 0), B 6/6 (15.93s exit 0).
Positive probes failed before SQL (13 A, 4 B): missing scoped reminder dependencies.
Codex restored registrations; build 45.93s exit 0. A excluding analysis 159/159,
22.96s exit 0; B 3/4, 10.51s exit 1 (frozen RED above). Reviewed Gemini final
B build and 4/4 TRX, no skipped tests. No further changes to A. Both readers
are current for their pinned profiles. User authorized refreshing the test GET
database if necessary; no refresh or data changes needed. Verified raw GET
evidence may be cleaned after review. No claim about newer schema coverage.
