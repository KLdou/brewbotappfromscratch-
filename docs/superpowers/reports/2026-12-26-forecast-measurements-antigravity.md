# P2-FORECAST-MEASUREMENTS — Antigravity/Gemini Report

- **Task ID:** `P2-FORECAST-MEASUREMENTS`
- **Plan:** `D:\Projects\brewbotappfromscratch\docs\superpowers\plans\2026-12-26-forecast-measurements.md`
- **Branch / Base HEAD:** `feat/application` @ `45bc9038e2c8f566049580207f1d58c36cc55dd8`
- **Session ID:** `3110c073-c8d0-4493-bd8e-632cfea610d5`
- **Mailbox Claim:** sequence `571 -> 572` (`READY -> RUNNING`)
- **Outcome:** `completed` (awaiting Codex independent acceptance and commit; no commit, merge, or push performed)
- **Authoritative references read:** `AGENTS.md`, `GEMINI.md`, `docs/agent-file-protocol.md`, `docs/decisions/2026-10-07-product-clarifications.md` (128–141), `docs/superpowers/specs/2026-12-14-brew-session-usage-forecast-timeline-design.md`, `docs/superpowers/reports/2026-12-24-forecast-sources-audit-acceptance-codex.md`, `docs/agent-tools/sessions/usage-and-analysis.md`, `BrewMeasurementRoleRules.cs` (lines 43–49), `BrewActualResultWriter.Measurements.cs` (reference only, never invoked).

## Summary of Changes

1. [`BrewSessionForecastMeasurement.cs`](../../../server/src/BrewBotApp.Application/BrewSessions/Models/Results/BrewSessionForecastMeasurement.cs) (new)
   - Added typed `BrewSessionForecastMeasurement(Guid MeasurementId, Guid RevisionId, BrewMeasurementCorrectionInput Input)`.

2. [`BrewSessionForecastSourceContext.cs`](../../../server/src/BrewBotApp.Application/BrewSessions/Models/Results/BrewSessionForecastSourceContext.cs)
   - Appended optional trailing fields `SelectedPreBoilGravity = null`, `SelectedPreBoilVolume = null`, and `MeasurementDiagnostics = null` (preserving positional compatibility for existing callers).

3. [`BrewSessionAnalysisQueries.cs`](../../../server/src/BrewBotApp.Application/BrewSessions/Queries/BrewSessionAnalysisQueries.cs)
   - Constructor-injected required `IBrewMeasurementCorrectionService` (already registered in `DependencyInjection.cs`, guarded against `null`).
   - Passed `this.measurementCorrectionService` into `BrewSessionActualForecastCalculator.Compute`.

4. [`BrewSessionActualForecastCalculator.cs`](../../../server/src/BrewBotApp.Application/BrewSessions/BrewSessionActualForecastCalculator.cs)
   - Added optional trailing parameter `IBrewMeasurementCorrectionService? measurementCorrectionService = null` to `Compute` (preserving existing 3-argument direct test callers).
   - Appended `source.MeasurementDiagnostics` (when non-empty) immediately so unusable selections surface even on empty-usage sessions or skipped summaries.
   - Implemented exact pre-boil input precedence when running summary:
     1. Explicit `BoilGravitySg` / `BoilGravityBrix`
     2. Otherwise corrected selected `PreBoilGravity` via `IBrewMeasurementCorrectionService.ComputeCorrection(input, selectedOg: null)`
     3. Otherwise shared extract/volume derivation using explicit `PreBoilVolumeMl` before corrected/normalized selected `PreBoilVolume`
   - Enforced strict validation before using any correction outcome: identity (`MeasurementId`, `RevisionId`, `Input.RevisionId`), `BrewMeasurementRoleRules.IsCompatible`, non-null correction service, `outcome.MeasurementRevisionId == selected.RevisionId`, `State == "Calculated"`, supported units (`"SG"` `0.980..1.250`, `"Brix"` `-5..50`, `"ml"` `0.000001..999999999999.999999` rounded to 6 decimals `AwayFromZero`).
   - Never falls back to raw refractometer/hydrometer/volume values; emits stable diagnostics (`SelectedMeasurementInvalid:*`, `SelectedMeasurementIncompatible:*`, `SelectedMeasurementCorrectionServiceUnavailable:*`, `SelectedMeasurementCorrectionUnavailable:*`, `SelectedMeasurementCorrectionReason:*`, `SelectedMeasurementUnsupportedUnit:*`, `SelectedMeasurementOutOfRange:*`).
   - Emits invariant-culture provenance assumptions with `Source = "SelectedMeasurement"` (never `"ExplicitInput"`), embedding `MeasurementId`, `RevisionId`, `FormulaKey@FormulaVersion`, and raw reading details.
   - Updated `PreBoilVolumeMl` superseded note to distinguish explicit boil gravity vs selected pre-boil gravity.
   - Preserved attenuation, finding #11 normalization/raw `PlannedTargets`, empty usage behavior, and zero writes; never invokes FG or `selectedOg`.

5. [`BrewSessionAnalysisReadRepository.cs`](../../../server/src/BrewBotApp.Infrastructure/Repositories/BrewSessionAnalysisReadRepository.cs) & [`BrewSessionAnalysisReadRepository.Measurements.cs`](../../../server/src/BrewBotApp.Infrastructure/Repositories/BrewSessionAnalysisReadRepository.Measurements.cs) (new partial)
   - Made repository `partial` and called `LoadPreBoilMeasurementsAsync(ownerId, session.Id, cancellationToken)` inside `LoadForecastSourceAsync`.
   - Projected both `PreBoilGravity` and `PreBoilVolume` roles in **one** bounded owner/session-scoped `AsNoTracking()` left-join query (`BuildPreBoilMeasurementsQuery`, `internal static` for direct Npgsql `ToQueryString()` verification) against `BrewMeasurementSelectionRow`, `BrewMeasurementRow`, and current `MeasurementRevisionRow` (`m.CurrentRevisionId`).
   - Never picks unselected latest measurements by time, superseded revisions, void revisions, foreign owners, other sessions, FG, post-boil, or current recipe.
   - Emits stable diagnostics for unusable selections: `SelectedMeasurementDuplicate:{role}`, `SelectedMeasurementUnavailable:{role}`, `SelectedMeasurementRevisionUnavailable:{role}`, `SelectedMeasurementVoid:{role}`, `SelectedMeasurementInvalid:{role}`, `SelectedMeasurementIncompatible:{role}`.

6. Tests updated / added:
   - [`BrewSessionForecastOptionsTests.cs`](../../../server/tests/BrewBotApp.Application.Tests/BrewSessions/BrewSessionForecastOptionsTests.cs) — updated `CreateSut` to pass `BrewMeasurementCorrectionService`; existing tests unchanged.
   - [`BrewSessionAnalysisQueriesTests.cs`](../../../server/tests/BrewBotApp.Application.Tests/BrewSessions/BrewSessionAnalysisQueriesTests.cs) — updated `CreateSut` and added test verifying required `IBrewMeasurementCorrectionService` constructor guard and `ComputeCorrection` called with `selectedOg = null`.
   - [`BrewSessionForecastInputsTests.cs`](../../../server/tests/BrewBotApp.Application.Tests/BrewSessions/BrewSessionForecastInputsTests.cs) — added tests for real hydrometer temperature correction vs raw (invariant `ru-RU`), real refractometer `BeforeAlcohol` WCF Brix + `25 L -> 25000 ml` volume conversion, field-by-field override precedence, unusable measurements (refractometer missing WCF, fallback to valid selected volume, unsupported unit, out-of-range, incompatible role, null correction service), and source `MeasurementDiagnostics` + finding #11 preservation.
   - [`BrewSessionAnalysisReadRepositoryTests.cs`](../../../server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewSessionAnalysisReadRepositoryTests.cs) — added Npgsql `ToQueryString()` verification for `BuildPreBoilMeasurementsQuery`, full selection/exclusion/archive/owner/single selection table access (`CountingUnitOfWork`, not a SQL execution counter) test, and void/incompatible/foreign-revision/duplicate diagnostic tests.

7. [`usage-and-analysis.md`](../../../docs/agent-tools/sessions/usage-and-analysis.md)
   - Updated `brew_session_forecast_actual` tool card with the full precedence chain, single-query selection rules, Application correction constraints, `SelectedMeasurement` provenance, diagnostics, and removal of the deferred-slice note.

`BrewSessionAnalysisReadTests.cs` required no edits; existing `GetScenario=sessions.forecast` test passed unchanged against live PostgreSQL.

## Environment & Concurrency

- **Logical CPUs:** `16`
- **Test parallelism:** `RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`
- **Build:** `dotnet build server/BrewBotApp.slnx -c Release -m`
- **Execution:** `BrewBotApp.Application.Tests`, `BrewBotApp.Infrastructure.Tests`, and `BrewBotApp.Get.IntegrationTests` (`GetScenario=sessions.forecast`) executed concurrently via `System.Diagnostics.Process` with `--no-build`, separate unique TRX directories, and captured stdout/stderr/exit codes.

## TDD RED Evidence (before implementation edits)

An initial RED build failed on `CountingUnitOfWork` interface signatures in `BrewSessionAnalysisReadRepositoryTests.cs` (`SaveChangesAsync` return type and `ExecuteAsync`). After fixing those two signatures:

- **Build:** `dotnet build server/BrewBotApp.slnx -c Release -m` -> `exit=0`, `11141 ms`, `16 CPUs` (`.artifacts/forecast-measurements-571/red-build-2.log`)
- **Filter:** `FullyQualifiedName~BrewSessionForecastInputsTests|FullyQualifiedName~BrewSessionAnalysisReadRepositoryTests|FullyQualifiedName~BrewSessionAnalysisQueriesTests`
- **RED_APP:** `executed=17 passed=12 failed=5 skipped=0`, `elapsed=3852 ms`, `exit=1` (`.artifacts/forecast-measurements-571/red-app-26387a06/Kanstantsin_DESKTOP-GC5CBVH_2026-12-26_15_15_06_net10.0.trx`, `red-app.stdout.log`)
  - `Forecast_preserves_source_measurement_diagnostics_and_raw_postboil_plan_finding_11`: `SelectedMeasurementVoid:PreBoilGravity` missing
  - `Forecast_uses_corrected_hydrometer_preboil_gravity_over_raw_with_selected_measurement_provenance`: expected `1.05580`, actual `null`
  - `Forecast_never_falls_back_to_raw_unusable_measurement_and_emits_diagnostics`: `SelectedMeasurementCorrectionUnavailable:PreBoilGravity` missing
  - `Forecast_requires_correction_service_and_invokes_it_without_selected_og_for_preboil_measurement`: expected `1` call, actual `0`
  - `Forecast_uses_corrected_refractometer_brix_and_converted_selected_volume_with_field_precedence`: expected `11.538`, actual `null`
- **RED_INFRA:** `executed=4 passed=2 failed=2 skipped=0`, `elapsed=10856 ms`, `exit=1` (`.artifacts/forecast-measurements-571/red-infra-eff97c1d/Kanstantsin_DESKTOP-GC5CBVH_2026-12-26_15_15_08_net10.0.trx`, `red-infra.stdout.log`)
  - `LoadForecastSourceAsync_projects_both_selected_preboil_roles_in_one_query_and_excludes_unselected_superseded_fg_and_foreign`: expected query count `1`, actual `0`
  - `LoadForecastSourceAsync_rejects_void_incompatible_foreign_revision_and_duplicate_selections_with_diagnostics`: `MeasurementDiagnostics` was `null`

## Verification Gates (GREEN)

### Formatting & Static Checks

| Command | Exit | Elapsed | Log |
| --- | ---: | ---: | --- |
| `dotnet tool restore` | 0 | 482 ms | `.artifacts/forecast-measurements-571/tool-restore.log` |
| `dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore` | 0 | 34613 ms | `.artifacts/forecast-measurements-571/format-style.log` |
| `dotnet csharpier format .` | 0 | 1385 ms | `.artifacts/forecast-measurements-571/csharpier.log` |
| `./scripts/check-code-style.ps1` | 0 | 42502 ms | `.artifacts/forecast-measurements-571/check-style.log` |
| `git diff --check` | 0 | — | `.artifacts/forecast-measurements-571/diff-check.log` |

### Final Build & Concurrent Test Suites

- `FINAL_BUILD`: `dotnet build server/BrewBotApp.slnx -c Release -m` -> `exit=0`, `13981 ms`, `16 CPUs` (`.artifacts/forecast-measurements-571/final-build.log`)
- Parallel wall time: `163806 ms` (`16 CPUs`)
- `APP_TESTS`: `status=PASS passed=1253 failed=0 skipped=0 executed=1253 elapsed_ms=4199 exit=0` (`.artifacts/forecast-measurements-571/green-app-c5c3c5c1/Kanstantsin_DESKTOP-GC5CBVH_2026-12-26_15_17_54_net10.0.trx`, `green-app.stdout.log`, `green-app.stderr.log`)
- `INFRA_TESTS`: `status=PASS passed=3056 failed=0 skipped=0 executed=3056 elapsed_ms=163719 exit=0` (`.artifacts/forecast-measurements-571/green-infra-2b3b0aac/Kanstantsin_DESKTOP-GC5CBVH_2026-12-26_15_17_56_net10.0.trx`, `green-infra.stdout.log`, `green-infra.stderr.log`)
- `GET_FORECAST` (`GetScenario=sessions.forecast`): `status=PASS passed=1 failed=0 skipped=0 executed=1 elapsed_ms=16767 exit=0` (`.artifacts/forecast-measurements-571/green-get-7e828cdb/Kanstantsin_DESKTOP-GC5CBVH_2026-12-26_15_18_08_net10.0.trx`, `green-get.stdout.log`, `green-get.stderr.log`)

### Unselected / Deferred Checks

- No migrations, schema changes, grant changes, fixture changes, or write paths were changed; no mutating/round-trip/other GET integration suites were run per the targeted integration policy.

## Fixture Coverage Gaps & Limitations

- The live SELECT-only `sessions.forecast` test confirms PostgreSQL schema translation, `SELECT` grants on `brew_measurement_selection` / `brew_measurement` / `measurement_revision`, owner/archival enforcement, zero mutations, and empty `ChangeTracker`.
- However, in the existing `actual-results-v1` fixture (unmodified per plan), `session1Id` (`00000013-0000-0000-0000-000000000001`) has no `PreBoilGravity` or `PreBoilVolume` selections seeded (`ActualResultFixtureData` places `PreBoilGravity` on its own session, and `BrewMeasurementFixtureData` places `PreBoilVolume` on `BrewPlanFixtureIds.Session2`). Populated pre-boil selection/correction paths are verified via Application and Infrastructure unit/repository tests rather than live fixture rows.
- Timing (#10), canonical references (#12), history (#15), shared formulas, schema, grants, and fixtures were intentionally untouched.

## Scope & Git Status

Modified / added task files (strictly within allowlist):
- `server/src/BrewBotApp.Application/BrewSessions/Models/Results/BrewSessionForecastMeasurement.cs` (new)
- `server/src/BrewBotApp.Application/BrewSessions/Models/Results/BrewSessionForecastSourceContext.cs`
- `server/src/BrewBotApp.Application/BrewSessions/Queries/BrewSessionAnalysisQueries.cs`
- `server/src/BrewBotApp.Application/BrewSessions/BrewSessionActualForecastCalculator.cs`
- `server/src/BrewBotApp.Infrastructure/Repositories/BrewSessionAnalysisReadRepository.cs`
- `server/src/BrewBotApp.Infrastructure/Repositories/BrewSessionAnalysisReadRepository.Measurements.cs` (new)
- `server/tests/BrewBotApp.Application.Tests/BrewSessions/BrewSessionAnalysisQueriesTests.cs`
- `server/tests/BrewBotApp.Application.Tests/BrewSessions/BrewSessionForecastInputsTests.cs`
- `server/tests/BrewBotApp.Application.Tests/BrewSessions/BrewSessionForecastOptionsTests.cs`
- `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewSessionAnalysisReadRepositoryTests.cs`
- `docs/agent-tools/sessions/usage-and-analysis.md`
- `docs/superpowers/reports/2026-12-26-forecast-measurements-antigravity.md`

Pre-existing untracked files outside this task were left untouched.

## Cleanup & Retained Evidence

- **Deleted (superseded temporary outputs):** `.artifacts/forecast-measurements-571/red-build.log` and empty `red-*` directories from the initial compile typo.
- **Retained under `.artifacts/forecast-measurements-571/` for Codex acceptance:**
  - `red-build-2.log`, `red-app.stdout.log`, `red-app.stderr.log`, `red-app-26387a06/`, `red-infra.stdout.log`, `red-infra.stderr.log`, `red-infra-eff97c1d/`
  - `tool-restore.log`, `format-style.log`, `csharpier.log`, `check-style.log`, `diff-check.log`
  - `final-build.log`, `green-app.stdout.log`, `green-app.stderr.log`, `green-app-c5c3c5c1/`, `green-infra.stdout.log`, `green-infra.stderr.log`, `green-infra-2b3b0aac/`, `green-get.stdout.log`, `green-get.stderr.log`, `green-get-7e828cdb/`
- **Cleanup failures:** none.

## Stop Confirmation

All task commands, builds, tests, and file writes for `P2-FORECAST-MEASUREMENTS` have stopped before publishing `RESULT`.

## Independent Codex acceptance — REVIEWING 574
Compared implementation and tests against #9, checked RED failures and corrected
profile name and query counter description. One composed query with one ToListAsync;
the populated cases use repository and Application tests, not the empty live selection.
16 CPUs, Release, same commands above, concurrent projects. Restore/style/format/check/
diff/build exit 0, 0.49/35.75/1.35/44.95/0.06/2.73 s.
Application PASS 1253/0/0 4.40s exit=0
Infrastructure PASS 3056/0/0 166.29s exit=0
PostgreSQL sessions.forecast PASS 1/0/0 11.46s exit=0
Removed 571 and 574 temporary logs/TRX after review. No write integration.
