# P2-FORECAST-TIMING — Antigravity/Gemini Report

- **Task ID:** `P2-FORECAST-TIMING`
- **Plan:** `D:\Projects\brewbotappfromscratch\docs\superpowers\plans\2026-12-26-forecast-timing.md`
- **Branch / Base HEAD:** `feat/application` @ `1d132e871a49b0978dfa9ad68320ca8eaec271a8`
- **Session ID:** `3110c073-c8d0-4493-bd8e-632cfea610d5`
- **Mailbox Claim:** sequence `575 -> 576` (`READY -> RUNNING`)
- **Outcome:** `completed` (awaiting Codex independent acceptance and commit; no commit, merge, or push performed)
- **Authoritative references read:** `AGENTS.md`, `GEMINI.md`, `docs/agent-file-protocol.md`, `docs/decisions/2026-10-07-product-clarifications.md` (128–141), `docs/superpowers/specs/2026-12-14-brew-session-usage-forecast-timeline-design.md`, `docs/superpowers/reports/2026-12-24-forecast-sources-audit-acceptance-codex.md`, `docs/agent-tools/sessions/usage-and-analysis.md`, `BrewPlanAdaptationQueries.cs` (1630–1760, 1991–2029), `BrewPlanValidation.cs` (`AllowedStages`), `HopStepTiming.cs`.

## Summary of Changes

1. [`HopStepTiming.cs`](../../../server/src/BrewBotApp.Application/Recipes/HopStepTiming.cs)
   - Changed visibility from `internal static class` to `public static class` so `BrewSessionAnalysisReadRepository` reuses the exact same pure timing and temperature rules as `BrewPlanAdaptationQueries` with zero behavior change.

2. [`BrewSessionAnalysisReadRepository.cs`](../../../server/src/BrewBotApp.Infrastructure/Repositories/BrewSessionAnalysisReadRepository.cs)
   - Kept the exact same query count (no per-usage SQL), strictly scoped to `UserId == ownerId && BrewPlanId == session.BrewPlanId && PlanRevisionId == session.PlanRevisionId`.
   - Removed the global guessed `totalBoilSeconds` (`Timed` + `Name.Contains("Boil")`) lookup and unordered `First()`.
   - Projected `Id`, `ParentStepId`, `Position`, `IngredientId`, `DurationSeconds`, `RelativeOffsetSeconds`, `TemperatureMinC`, `TemperatureMaxC` ordered by `(Position, Id)`.
   - Resolved `(plannedDuration, wpTemp)` per linked `PlanIngredientId` across ordered `(Position, Id)` candidates using each candidate's **own** `ParentStepId` via `HopStepTiming.ResolveDurationSeconds` and `HopStepTiming.ResolveTemperatureC` (guarding self-parent and negative durations/offsets). Unresolved candidates (e.g., `offset > parent`) continue to the next candidate without leaking temperature from failed candidates.
   - Populated `PlannedDurationSeconds` with the already-resolved duration and set `PlannedRelativeOffsetSeconds = null` and `PlannedTotalBoilDurationSeconds = null` to prevent double subtraction or guessed parents.

3. [`BrewSessionActualForecastCalculator.cs`](../../../server/src/BrewBotApp.Application/BrewSessions/BrewSessionActualForecastCalculator.cs)
   - Enforced strict stage classification (`StringComparer.Ordinal`, `BrewPlanValidation.AllowedStages` — no new `DryHop` token):
     - `Fermentation` and `Packaging`: known cold-side stages; skipped for hot-side IBU without setting `IsBitternessIncomplete`, without exclusion, and without requiring mass/AA/timing/gravity.
     - `Boil` and `Whirlpool`: hot-side stages; checked for mass, AA, and timing via `HopStepTiming.ResolveDurationSeconds` (guarding negative inputs; explicit `0` wins over `parent - offset`; `offset > parent` is unresolved, never clamped to `0`).
     - Any other stage (`Mash`, `WaterTreatment`, `Other`, `null`, empty, `"DryHop"`, unrecognized): treated as unresolved (never boil), emits `UnresolvedHopStage:{usageId}`, adds actual `UsageId` once to `ExcludedUsageIds`, sets `IsBitternessIncomplete = true`, and withholds `PredictedIbu` while preserving independent metrics.
   - `Boil`: explicit `0 s` is valid (emits `FlameoutHopNotModeledWarning` via shared calculator); `null` or `< 0` emits `MissingHopTiming:{usageId}`, excludes `UsageId` once, sets `IsBitternessIncomplete = true`, and omits hop from `CalculateRecipeSummary`.
   - `Whirlpool`: duration must be strictly `> 0 s` (`null` or `<= 0` emits `MissingHopTiming:{usageId}`, excludes `UsageId` once, sets `IsBitternessIncomplete = true`, and omits hop). Removed inferred `?? 85m` temperature default: passes `PlannedWhirlpoolTemperatureC` (including `null`) to `CalculateBitterness`; when `null`, emits shared `DiagnosticCodes.MissingWhirlpoolTemperature`, excludes `UsageId` once, and sets `IsBitternessIncomplete = true`.
   - Added invariant-culture (`CultureInfo.InvariantCulture`) usage-keyed provenance assumptions `HopTiming:{usage.UsageId}` with `Source = "BrewPlanSnapshot"` containing planned seconds (and temperature for `Whirlpool` when present), explicitly noting timing is planned and not measured.

4. Tests updated / added:
   - [`BrewSessionActualForecastCalculatorTests.cs`](../../../server/tests/BrewBotApp.Application.Tests/BrewSessions/BrewSessionActualForecastCalculatorTests.cs) — added tests covering `Fermentation`/`Packaging` cold-side alone, each unsupported/missing/unrecognized stage (`Mash`, `WaterTreatment`, `Other`, `null`, `""`, `"DryHop"`, `"boil"`), explicit `Boil` `0 s` vs excess offset unresolved, `Whirlpool` missing temp (captured `WhirlpoolTemperatureC == null`, no `85 C`, `MissingWhirlpoolTemperature`), `Whirlpool` zero time, invariant `ru-RU` `HopTiming:{usageId}` assumption, and mixed `Boil` + `Fermentation`.
   - [`BrewSessionForecastInputsTests.cs`](../../../server/tests/BrewBotApp.Application.Tests/BrewSessions/BrewSessionForecastInputsTests.cs) — added `ExcludedUsageIds` assertion for missing timing and test capturing `HopAdditionInput` separately to verify identical `600 s` timing and IBU for Russian vs English labels with `HopTiming:{usageId}` plan provenance.
   - [`BrewSessionAnalysisReadRepositoryTests.cs`](../../../server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewSessionAnalysisReadRepositoryTests.cs) — added test covering Russian `"Кипячение"` (`3600 s`, offset `3000 s` => `600 s`) vs English `"Boil"` alongside an unrelated decoy `"Boil"` (`5400 s`), ordered candidate fallback skipping unusable first candidate without leaking its `90 C` temperature to the winning candidate (which inherits own parent mean `78 C`), excess offset unresolved, foreign plan/revision parent exclusion, no-offset parent inheritance, and explicit `0` overriding `parent - offset`.

5. [`usage-and-analysis.md`](../../../docs/agent-tools/sessions/usage-and-analysis.md)
   - Updated `brew_session_forecast_actual` tool card with stage rules, `HopStepTiming` ordered `(Position, Id)` / own `ParentStepId` resolution, no inferred `85 C`, `MissingWhirlpoolTemperature`, `UnresolvedHopStage:<usageId>`, cold-side exclusion, and `HopTiming:<usageId>` provenance assumption.

`BrewSessionForecastSourceContext.cs` and `BrewSessionAnalysisReadTests.cs` required no edits.

## Environment & Concurrency

- **Logical CPUs:** `16`
- **Test parallelism:** `RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`
- **Build:** `dotnet build server/BrewBotApp.slnx -c Release -m`
- **Execution:** `BrewBotApp.Application.Tests`, `BrewBotApp.Infrastructure.Tests`, and `BrewBotApp.Get.IntegrationTests` (`GetScenario=sessions.forecast`) executed concurrently via `System.Diagnostics.Process` with `--no-build`, separate unique TRX directories, and captured stdout/stderr/exit codes.

## TDD RED Evidence (before implementation edits)

- **Build:** `dotnet build server/BrewBotApp.slnx -c Release -m` -> `exit=0`, `42418 ms`, `16 CPUs` (`.artifacts/forecast-timing-575/red-build.log`)
- **Filter:** `FullyQualifiedName~BrewSessionForecastInputsTests|FullyQualifiedName~BrewSessionAnalysisReadRepositoryTests|FullyQualifiedName~BrewSessionActualForecastCalculatorTests`
- **RED_APP:** `executed=30 passed=16 failed=14 skipped=0`, `elapsed=3227 ms`, `exit=1` (`.artifacts/forecast-timing-575/red-app-2018bc16/Kanstantsin_DESKTOP-GC5CBVH_2026-12-26_15_29_02_net10.0.trx`, `red-app.stdout.log`)
  - `Cold_side_hop_stages_alone_do_not_flag_bitterness_incomplete_even_without_gravity_aa_or_timing` (`Fermentation`, `Packaging`): expected `False`, actual `True`
  - `Mixed_boil_and_cold_side_hops_compute_only_boil_ibu_without_incomplete_flag`: expected `False`, actual `True`
  - `Unsupported_missing_or_unrecognized_hop_stage_is_unresolved_not_boil_even_with_positive_duration` (`Mash`, `WaterTreatment`, `Other`, `null`, `""`, `DryHop`, `boil`): expected `True`, actual `False`
  - `Forecast_missing_hop_data_marks_incomplete_withholds_partial_ibu_and_reports_actual_usage_ids_once`: `ExcludedUsageIds` was empty for missing timing
  - `Boil_explicit_zero_is_valid_while_offset_excess_is_unresolved_and_never_clamped_to_zero`: expected `00:00:00`, actual `00:10:00`
  - `Forecast_captures_identical_hop_timing_for_russian_and_english_parent_outputs_and_preserves_plan_provenance`: `HopTiming:{usageId}` assumption missing
  - `Whirlpool_missing_temperature_never_infers_85c_and_zero_time_is_missing_timing`: expected `null`, actual `85`
- **RED_INFRA:** `executed=5 passed=4 failed=1 skipped=0`, `elapsed=10177 ms`, `exit=1` (`.artifacts/forecast-timing-575/red-infra-7691fb27/Kanstantsin_DESKTOP-GC5CBVH_2026-12-26_15_29_04_net10.0.trx`, `red-infra.stdout.log`)
  - `LoadForecastSourceAsync_resolves_hop_timing_and_temp_by_ordered_candidates_and_own_parent_without_name_guessing`: expected `600`, actual `null`

## Verification Gates (GREEN)

### Formatting & Static Checks

| Command | Exit | Elapsed | Log |
| --- | ---: | ---: | --- |
| `dotnet tool restore` | 0 | 461 ms | `.artifacts/forecast-timing-575/tool-restore.log` |
| `dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore` | 0 | 33246 ms | `.artifacts/forecast-timing-575/format-style.log` |
| `dotnet csharpier format .` | 0 | 1374 ms | `.artifacts/forecast-timing-575/csharpier.log` |
| `./scripts/check-code-style.ps1` | 0 | 41160 ms | `.artifacts/forecast-timing-575/check-style.log` |
| `git diff --check` | 0 | — | `.artifacts/forecast-timing-575/diff-check.log` |

### Final Build & Concurrent Test Suites

- `FINAL_BUILD`: `dotnet build server/BrewBotApp.slnx -c Release -m` -> `exit=0`, `21826 ms`, `16 CPUs` (`.artifacts/forecast-timing-575/final-build.log`)
- Parallel wall time: `168215 ms` (`16 CPUs`)
- `APP_TESTS`: `status=PASS passed=1266 failed=0 skipped=0 executed=1266 elapsed_ms=4233 exit=0` (`.artifacts/forecast-timing-575/green-app-10dd06af/Kanstantsin_DESKTOP-GC5CBVH_2026-12-26_15_31_33_net10.0.trx`, `green-app.stdout.log`, `green-app.stderr.log`)
- `INFRA_TESTS`: `status=PASS passed=3057 failed=0 skipped=0 executed=3057 elapsed_ms=168136 exit=0` (`.artifacts/forecast-timing-575/green-infra-3faeb381/Kanstantsin_DESKTOP-GC5CBVH_2026-12-26_15_31_34_net10.0.trx`, `green-infra.stdout.log`, `green-infra.stderr.log`)
- `GET_FORECAST` (`GetScenario=sessions.forecast`): `status=PASS passed=1 failed=0 skipped=0 executed=1 elapsed_ms=11613 exit=0` (`.artifacts/forecast-timing-575/green-get-82885793/Kanstantsin_DESKTOP-GC5CBVH_2026-12-26_15_31_41_net10.0.trx`, `green-get.stdout.log`, `green-get.stderr.log`)

### Unselected / Deferred Checks

- No schema, fixture, grant, or write-path changes; no mutating/round-trip/other GET integration suites were run per the targeted integration policy.

## Fixture Coverage Gaps & Limitations

- The live SELECT-only `sessions.forecast` test confirms PostgreSQL query translation for the updated `BrewPlanStep` projection (`Id`, `ParentStepId`, `Position`, `IngredientId`, `DurationSeconds`, `RelativeOffsetSeconds`, `TemperatureMinC`, `TemperatureMaxC`), owner/archival enforcement, and zero mutations.
- No `Whirlpool` steps or non-English `BrewPlanStep` parent rows are seeded for `session1Id` (`00000013-0000-0000-0000-000000000001`) in `actual-results-v1` (fixtures were left untouched per plan); `Whirlpool` timing/temp rules and multi-parent/fallback/Russian-label resolution are verified by the Application and Infrastructure unit/repository tests.
- Canonical references (#12), history (#15), actual-result writer, form parser, and recipe/plan adaptation behavior were untouched.

## Scope & Git Status

Modified files (strictly within allowlist):
- `server/src/BrewBotApp.Application/Recipes/HopStepTiming.cs`
- `server/src/BrewBotApp.Application/BrewSessions/BrewSessionActualForecastCalculator.cs`
- `server/src/BrewBotApp.Infrastructure/Repositories/BrewSessionAnalysisReadRepository.cs`
- `server/tests/BrewBotApp.Application.Tests/BrewSessions/BrewSessionActualForecastCalculatorTests.cs`
- `server/tests/BrewBotApp.Application.Tests/BrewSessions/BrewSessionForecastInputsTests.cs`
- `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewSessionAnalysisReadRepositoryTests.cs`
- `docs/agent-tools/sessions/usage-and-analysis.md`
- `docs/superpowers/reports/2026-12-26-forecast-timing-antigravity.md`

Pre-existing untracked files outside this task were left untouched.

## Cleanup & Retained Evidence

- **Deleted:** none (no superseded runs).
- **Retained under `.artifacts/forecast-timing-575/` for Codex acceptance:**
  - `red-build.log`, `red-app.stdout.log`, `red-app.stderr.log`, `red-app-2018bc16/`, `red-infra.stdout.log`, `red-infra.stderr.log`, `red-infra-7691fb27/`
  - `tool-restore.log`, `format-style.log`, `csharpier.log`, `check-style.log`, `diff-check.log`
  - `final-build.log`, `green-app.stdout.log`, `green-app.stderr.log`, `green-app-10dd06af/`, `green-infra.stdout.log`, `green-infra.stderr.log`, `green-infra-3faeb381/`, `green-get.stdout.log`, `green-get.stderr.log`, `green-get-82885793/`
- **Cleanup failures:** none.

## Stop Confirmation

All task commands, builds, tests, and file writes for `P2-FORECAST-TIMING` have stopped before publishing `RESULT`.

## Codex acceptance — 2026-12-26

Reviewed #10 against plan, actual changes, tests and tool card. Corrected fixture
profile name and links above. Added two missing assertions after stopped handoff:
offset exactly equal to parent yields zero; a single child endpoint (81.5 C)
overrides parent mean (78 C). No production changes by Codex.
Reran plan formatting/style, diff and Release -m build (16 logical CPUs, exit 0).
Independent parallel --no-build, MaxCpuCount=0, MaxParallelThreads=0; current TRX:
- Application PASS 1266/0/0 4.15s exit 0
- Infrastructure PASS 3057/0/0 162.38s exit 0
- PostgreSQL GET sessions.forecast PASS 1/0/0 11s exit 0

Only this affected GET selected. Fixture coverage limits as above. Removed verified
step logs/TRX/status and directories forecast-timing-{575,578,578b}; no failures.
