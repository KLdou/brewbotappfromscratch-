# P2-FORECAST-PARTIAL-OG — Antigravity Report

- Task ID: `P2-FORECAST-PARTIAL-OG` (mailbox `693` → `694` → `695`)
- Session ID: `cc8ffed1-c995-4960-a96a-1085f478f736`
- Worktree / Branch / Base HEAD: `D:\Projects\brewbotappfromscratch` / `feat/application` / `5a9c366`
- Plan: `docs/superpowers/plans/2026-12-27-forecast-partial-og.md`
- Date (UTC): `2026-12-27`

## Changed Files (exact allowlist)

- `server/src/BrewBotApp.Application/BrewSessions/BrewSessionActualForecastCalculator.cs` (`+13 / -2`):
  - Tracked `hasSkippedFermentableMass = true` only when a fermentable usage is skipped before summary due to missing or non-positive resolved mass (`!massG.HasValue || massG.Value <= 0m`).
  - Passed `PreBoilVolumeMl: hasSkippedFermentableMass ? null : resolvedInputs.PreBoilVolumeMl` into `RecipeSummaryRequest`, preventing `DerivedBoilGravitySg` from being derived off a silently reduced grain bill while preserving resolved direct gravity (`BoilGravitySg` / `BoilGravityBrix`) and existing input provenance.
  - Gated `predictedFgSg`, `predictedFgBrix`, and `predictedAbv` on `!hasSkippedFermentableMass && summaryData.OriginalGravity?.OriginalGravitySg.Status == MetricStatus.Calculated`.
  - No changes to shared math, batch volume policy, hop/unrelated exclusions, persistence, or public contracts.
- `server/tests/BrewBotApp.Application.Tests/BrewSessions/BrewSessionForecastInputsTests.cs` (`+176 / -0`):
  - Added `Forecast_with_partial_og_from_missing_malt_extract_withholds_fg_and_abv_but_keeps_direct_gravity_ibu` (partial OG withholds FG/ABV, keeps `MissingFermentableExtract`, excludes actual usage once, preserves positive complete IBU from direct SG 1.050; restoring extract restores FG/ABV).
  - Added `Forecast_with_skipped_fermentable_mass_withholds_derived_gravity_and_fg_abv_until_direct_gravity_or_mass_present` (500 ml fermentable Adjunct without density: withholds `PreBoilVolumeMl`/derived gravity/IBU/FG/ABV and emits `MissingBoilGravity` with no direct gravity; retains IBU without incomplete under direct SG 1.050 or Brix 12.4 while still withholding FG/ABV; restoring density restores derived gravity and all metrics).
- `docs/superpowers/reports/2026-12-27-forecast-partial-og-antigravity.md` (this report).

## Verification Evidence

Environment: `CPU=16`; unit tests ran with `RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`; `Application.Tests` and `Infrastructure.Tests` executed concurrently after a single `Release -m` build.

- **RED** (`.artifacts/forecast-partial-og-693/red/`):
  - `dotnet build server/tests/BrewBotApp.Application.Tests/BrewBotApp.Application.Tests.csproj -c Release -m` → exit `0` (`15.76s`).
  - `dotnet test ... --filter FullyQualifiedName~BrewSessionForecastInputsTests` → exit `1` (`2.83s`), TRX `total=18 passed=16 failed=2 notExecuted=0`.
  - Failures: partial OG leaked `PredictedFgSg = 1.01158` (`Expected: null`); skipped fermentable mass still forwarded `PreBoilVolumeMl = 25000` (`Expected: null`).
- **Focused** (`.artifacts/forecast-partial-og-693/focused/`, filter `BrewSessionForecast|BrewSessionActualForecast|BrewSessionAnalysisRead`):
  - `dotnet build server/BrewBotApp.slnx -c Release -m` → exit `0` (`23.25s`, `0 Warning(s)`, `0 Error(s)`).
  - `Application.Tests` → exit `0` (`2.66s`), TRX `total=70 passed=70 failed=0 notExecuted=0`.
  - `Infrastructure.Tests` → exit `0` (`9.98s`), TRX `total=12 passed=12 failed=0 notExecuted=0`.
- **Style & diff** (`.artifacts/forecast-partial-og-693/style/`, wall `77.02s`):
  - `dotnet tool restore` → exit `0` (`0.36s`).
  - `dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore` → exit `0` (`34.14s`).
  - `dotnet csharpier format .` → exit `0` (`1.53s`).
  - `./scripts/check-code-style.ps1` → exit `0` (`40.83s`).
  - `git diff --check` → exit `0`; `git status --short` → exit `0` (only allowlist source files modified).
- **Final** (`.artifacts/forecast-partial-og-693/final/`):
  - `dotnet build server/BrewBotApp.slnx -c Release -m` → exit `0` (`5.23s`, `0 Warning(s)`, `0 Error(s)`).
  - `Application.Tests` (full, `--no-build`) → exit `0` (`3.77s`), TRX `total=1290 passed=1290 failed=0 notExecuted=0`.
  - `Infrastructure.Tests` (full, `--no-build`) → exit `0` (`200.55s`), TRX `total=3173 passed=3173 failed=0 notExecuted=0`.

## Limitations, Gaps, Cleanup & Retained Evidence

- Offline unit verification only: no PostgreSQL, GET, or RoundTrip integration suites executed per plan.
- No commits, pushes, or edits outside allowlist; `.artifacts/phase2-693-prep/` untouched.
- Retained evidence: `.artifacts/forecast-partial-og-693/{red,focused,style,final}/` (logs and TRX files).
- Cleanup: none performed on retained evidence (Codex handles cleanup after acceptance).
- **All task writes and commands are stopped** before publishing `RESULT`.

## Codex acceptance 696
Reviewed both query regressions and production changes during independent
verification. RED exposed FG 1.01158 and forwarding 25000 ml despite skipped
mass. The new guard is fermentable-specific, keeps direct SG/Brix IBU and
restores derivation with density. No change to batch volume or shared math.
Independent restore/style/CSharpier/style script/diff check and Release -m
build passed (0 warnings/errors). Parallel offline runs (16 CPUs,
MaxCpuCount=0, MaxParallelThreads=0), both exit 0, TRX passed/failed/skipped:
Application 1290/0/0 (4.16s), Infrastructure 3173/0/0 (196.54s).
Removed scoped forecast-partial-og-693 and forecast-partial-og-696 evidence after review.
