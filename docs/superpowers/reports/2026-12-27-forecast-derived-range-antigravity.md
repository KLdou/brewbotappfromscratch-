# P2-FORECAST-DERIVED-RANGE — Antigravity Report

- **Task:** `P2-FORECAST-DERIVED-RANGE` (BRE-12 e05ba21cddac P2 #1)
- **Session / seq:** `cc8ffed1-c995-4960-a96a-1085f478f736` / claimed `721 -> 722`, result `723`
- **Branch / base HEAD:** `feat/application` / `c3d7790` (no commits or pushes)

## Changed files (`git diff --numstat`)
- `65 / 17` `server/src/BrewBotApp.Application/BrewSessions/BrewSessionActualForecastCalculator.cs`
- `404 / 0` `server/tests/BrewBotApp.Application.Tests/BrewSessions/BrewSessionForecastInputsTests.cs`
- Added this report: `docs/superpowers/reports/2026-12-27-forecast-derived-range-antigravity.md`

## Implementation summary
- Extracted `summaryRequest` in `BrewSessionActualForecastCalculator.Compute` when `fermentables.Count > 0`.
- Added `ShouldRetryWithoutDerivedBoilGravity(summary, summaryRequest)`: returns `true` only when `summary.Data is null`, no direct `BoilGravitySg`/`BoilGravityBrix`, `request.PreBoilVolumeMl.HasValue` (retaining the partial-grist guard that sets `PreBoilVolumeMl` to `null`), `summary.Errors.Count > 0`, and every error is `DiagnosticCodes.OutOfRangeGravity` on `nameof(RecipeSummaryRequest.BoilGravitySg)`.
- On match, retains original `summary.Errors` codes in `diagnostics`, drops first-call `summary.Assumptions` (avoiding rejected `DerivedBoilGravitySg` and duplicates), and retries `CalculateRecipeSummary` once with `summaryRequest with { PreBoilVolumeMl = null }`. Retry feeds existing assumption, diagnostic, metric, no-hop, and exclusion handling. Selected/explicit `PreBoilVolumeMl` provenance stays intact via `AppendAppliedInputAssumptions`.
- Added 2 tests in `BrewSessionForecastInputsTests.cs` using real calculators and `BrewSessionForecastCalculatorSpy` (plus narrow `SummaryErrorStubCalculator`): selected 3.75 L `Volumetric` pre-boil vs no-measurement baseline, explicit 3750 ml, positive control selected 25 L, direct SG winning without retry, no-hop preservation, query-level and direct-`Compute` rejection of explicit out-of-range SG, and stubbed unrelated/mixed errors without retry.

## Verification evidence (`.artifacts/forecast-derived-range-721/`, CPU=16, `RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`)
- **RED (initial compile/fix):** first run hit `CS1061` (`Basis` → `Notes`), second run hit query validation rejecting explicit `BoilGravitySg: 1.300m` before calculator (`InvalidRequest`); corrected to assert query rejection plus direct `Compute` / stub no-retry.
- **RED2 (`red2/`):** `dotnet build server/BrewBotApp.slnx -c Release -m` exit `0` (`4.4s`); targeted `Application.Tests` exit `1` (`2.65s`), TRX `2 total / 2 executed / 1 passed / 1 failed / 0 skipped` (`SummaryCallCount`: expected `2`, actual `1`).
- **Focused (`focused/` & `focused2/`):**
  - `dotnet build server/BrewBotApp.slnx -c Release -m` exit `0`, `0W/0E` (`4.29s`).
  - `Infrastructure.Tests` filter `FullyQualifiedName~BrewSessionForecast|FullyQualifiedName~BrewSessionActualForecast|FullyQualifiedName~BrewSessionAnalysisRead`: exit `0` (`10.06s`), TRX `12/12 passed`.
  - `Application.Tests` initial focused run failed `1/83` on our `Distinct()` check (`7` vs `6`) due to pre-existing `EfficiencyPercent` emission in both `RecalculateBatchForGrainBillChange` and `CalculateRecipeSummary`. Updated assertions to compare `selected.Assumptions.Where(a => a.Key != "PreBoilVolumeMl")` against baseline `noMeas.Assumptions` (proving zero duplicates added by retry). Rebuilt `Application.Tests` (`3.6s`, exit `0`); focused `Application.Tests` exit `0` (`2.78s`), TRX `83/83 passed`.
- **Style & diff (`style/`, `80.93s` total):** `dotnet tool restore` exit `0`; `dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore` exit `0`; `dotnet csharpier format .` exit `0`; `./scripts/check-code-style.ps1` exit `0`; `git diff --check` exit `0`.
- **Final build & concurrent full unit suites (`final/`):**
  - `dotnet build server/BrewBotApp.slnx -c Release -m` exit `0`, `0W/0E` (`2.63s`).
  - `Application.Tests` (`--no-build`): exit `0` (`3.82s`), TRX `1303 total / 1303 executed / 1303 passed / 0 failed / 0 skipped`.
  - `Infrastructure.Tests` (`--no-build`): exit `0` (`211.98s`), TRX `3173 total / 3173 executed / 3173 passed / 0 failed / 0 skipped`.

## Limitations & unselected checks
- Out-of-scope pre-existing observation: `EfficiencyPercent` assumption appears twice in normal forecasts (once from `RecalculateBatchForGrainBillChange`, once from `CalculateRecipeSummary`); untouched per scope.
- Integration suites, live DBs, and shared math/persistence/contracts were not modified or run (offline unit-only task).
- Untracked pre-existing repo files and `.artifacts/phase2-*-prep/` were left untouched.

## Cleanup & stop status
- Retained logs and TRX files under `.artifacts/forecast-derived-range-721/` for Codex inspection; no stray temporary files created.
- `.agent-exchange/STOP` absent. All task writes and commands are stopped before publishing `RESULT`.

## Codex acceptance 724
Reviewed during gates: the single retry clears only volume and preserves
the original diagnostic. Direct input, partial grist and mixed/unrelated
errors cannot trigger it. Checked no-hop status, safe volume control and
equality to baseline excluding only volume provenance (pre-existing
efficiency duplication, no extra retry assumptions). RED2 expected 2 vs
1; focused 83 + 12 green after correcting the baseline assertion.
Independent restore/style/CSharpier/style script/diff check and Release -m
build passed (0 warnings/errors). Parallel offline runs (16 CPUs,
MaxCpuCount=0, MaxParallelThreads=0), both exit 0, TRX passed/failed/skipped:
Application 1303/0/0 (4.06s), Infrastructure 3173/0/0 (194.24s).
Removed scoped forecast-derived-range-721 and forecast-derived-range-724 evidence after review.
