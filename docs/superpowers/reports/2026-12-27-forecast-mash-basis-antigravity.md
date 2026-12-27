# P2-FORECAST-MASH-BASIS — Antigravity Report

- Task ID: `P2-FORECAST-MASH-BASIS` (mailbox `689` → `690` → `691`)
- Session ID: `cc8ffed1-c995-4960-a96a-1085f478f736`
- Worktree / Branch / Base HEAD: `D:\Projects\brewbotappfromscratch` / `feat/application` / `8f00753`
- Plan: `docs/superpowers/plans/2026-12-27-forecast-mash-basis.md`
- Date (UTC): `2026-12-27`

## Changed Files (exact allowlist)

- `server/src/BrewBotApp.Application/BrewSessions/BrewSessionActualForecastCalculator.cs` (`+5 / -1`):
  - Passed `skipParameterName: isMashExtractionMissingLoss ? "MashExtractionVolumeBasis" : null` to the existing `AppendAssumptions(batchRecalc.Assumptions, assumptions, ...)` call.
  - Shared calculator, diagnostics, unrelated assumptions, summary policy, public contracts, and persistence untouched.
- `server/tests/BrewBotApp.Application.Tests/BrewSessions/BrewSessionForecastVolumeTests.cs` (`+51 / -0`):
  - Strengthened `MashExtraction_with_missing_kettle_loss_retains_post_boil_and_withholds_aliased_fermenter_metrics_and_summary` to require no `MashExtractionVolumeBasis` key and no `"PredictedIntoFermenterMl equals post-boil"` text, while keeping unrelated real assumptions (`Efficiency...`), missing-loss diagnostic, `PredictedPostBoilMl`, `TargetOgSg`, withheld fermenter metrics, and zero summary calls.
  - Added `MashExtraction_with_explicit_zero_kettle_loss_computes_fermenter_volume_and_runs_summary` (explicit `0m` loss yields `PredictedIntoFermenterMl == PredictedPostBoilMl`, runs summary once, no missing-loss diagnostic, no `MashExtractionVolumeBasis`).
- `docs/superpowers/reports/2026-12-27-forecast-mash-basis-antigravity.md` (this report).

## Verification Evidence

Environment: `CPU=16`; unit tests ran with `RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`; `Application.Tests` and `Infrastructure.Tests` executed concurrently after a single `Release -m` build.

- **RED** (`.artifacts/forecast-mash-basis-689/red/`):
  - `dotnet build server/tests/BrewBotApp.Application.Tests/BrewBotApp.Application.Tests.csproj -c Release -m` → exit `0` (`5.76s`).
  - `dotnet test ... --filter FullyQualifiedName~BrewSessionForecastVolumeTests` → exit `1` (`2.63s`), TRX `total=19 passed=18 failed=1 notExecuted=0`.
  - Failure: `MashExtraction_with_missing_kettle_loss_retains_post_boil_and_withholds_aliased_fermenter_metrics_and_summary` failed on `Assert.DoesNotContain` matching `MashExtractionVolumeBasis`.
- **Focused** (`.artifacts/forecast-mash-basis-689/focused/`, filter `BrewSessionForecast|BrewSessionActualForecast|BrewSessionAnalysisRead`):
  - `dotnet build server/BrewBotApp.slnx -c Release -m` → exit `0` (`12.04s`, `0 Warning(s)`, `0 Error(s)`).
  - `Application.Tests` → exit `0` (`2.6s`), TRX `total=68 passed=68 failed=0 notExecuted=0`.
  - `Infrastructure.Tests` → exit `0` (`9.86s`), TRX `total=12 passed=12 failed=0 notExecuted=0`.
- **Style & diff** (`.artifacts/forecast-mash-basis-689/style/`, wall `75.64s`):
  - `dotnet tool restore` → exit `0` (`0.36s`).
  - `dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore` → exit `0` (`33.43s`).
  - `dotnet csharpier format .` → exit `0` (`1.39s`).
  - `./scripts/check-code-style.ps1` → exit `0` (`40.34s`).
  - `git diff --check` → exit `0`; `git status --short` → exit `0` (only allowlist source files modified).
- **Final** (`.artifacts/forecast-mash-basis-689/final/`):
  - `dotnet build server/BrewBotApp.slnx -c Release -m` → exit `0` (`5.03s`, `0 Warning(s)`, `0 Error(s)`).
  - `Application.Tests` (full, `--no-build`) → exit `0` (`3.86s`), TRX `total=1288 passed=1288 failed=0 notExecuted=0`.
  - `Infrastructure.Tests` (full, `--no-build`) → exit `0` (`194.94s`), TRX `total=3173 passed=3173 failed=0 notExecuted=0`.

## Limitations, Gaps, Cleanup & Retained Evidence

- Offline unit verification only: no PostgreSQL, GET, or RoundTrip integration suites executed per plan.
- No commits, pushes, or edits outside allowlist; `.artifacts/phase2-689-prep/` untouched.
- Retained evidence: `.artifacts/forecast-mash-basis-689/{red,focused,style,final}/` (logs and TRX files).
- Cleanup: none performed on retained evidence (Codex handles cleanup after acceptance).
- **All task writes and commands are stopped** before publishing `RESULT`.

## Codex acceptance 692
Reviewed code and tests during independent verification. Exact ordinal
filter applies only to batch assumptions for MashExtraction without loss.
Verified RED against real batch, missing-loss diagnostic and retained
efficiency assumption. Explicit zero still allows prediction and summary.
Independent restore/style/CSharpier/style script/diff check and Release -m
build passed (0 warnings/errors). Parallel offline runs (16 CPUs,
MaxCpuCount=0, MaxParallelThreads=0), both exit 0, TRX passed/failed/skipped:
Application 1288/0/0 (4.04s), Infrastructure 3173/0/0 (197.83s).
Removed scoped forecast-mash-basis-689 and forecast-mash-basis-692 evidence after review.
