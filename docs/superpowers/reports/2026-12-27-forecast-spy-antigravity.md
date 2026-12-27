# P2-FORECAST-SPY — Antigravity Report

- **Task:** `P2-FORECAST-SPY` (seq `713` -> `714` -> `715`), session `cc8ffed1-c995-4960-a96a-1085f478f736`
- **Branch / Base HEAD:** `feat/application` @ `8bd35d8` (test-only; no production edits, commits, or pushes)
- **Outcome:** `completed`

## Files Changed (exact allowlist, `git diff --numstat`)
- Added `server/tests/BrewBotApp.Application.Tests/BrewSessions/BrewSessionForecastCalculatorSpy.cs` (`internal sealed class BrewSessionForecastCalculatorSpy : IBrewRecipeAndBatchCalculator`)
  - Records incoming `BatchRecalculationRequest`, `RecipeSummaryRequest`, and direct `BitternessRequest` calls in instance-only ordered `List<T>`s exposed via `ReadOnlyCollection<T>` (`BatchRequests`, `SummaryRequests`, `BitternessRequests`).
  - Derives `BatchCallCount`, `SummaryCallCount`, `BitternessCallCount`, `LastBatchRequest`, `LastSummaryRequest`, and `LastBitternessRequest` directly from the lists (no manually synced counters).
  - Delegates all calculator operations to `new BrewRecipeAndBatchCalculator()` unchanged.
- `25	72	server/tests/BrewBotApp.Application.Tests/BrewSessions/BrewSessionActualForecastCalculatorTests.cs` (replaced local `SpyRecipeCalculator`, 25 usages)
- `20	75	server/tests/BrewBotApp.Application.Tests/BrewSessions/BrewSessionForecastInputsTests.cs` (replaced local `SpyRecipeCalculator`, 20 usages; kept `NullDataDiagnosticStubCalculator` untouched)
- `8	75	server/tests/BrewBotApp.Application.Tests/BrewSessions/BrewSessionForecastOptionsTests.cs` (replaced local `SpyRecipeCalculator`, 3 usages; standardized `LastBatchRecalcRequest` -> `LastBatchRequest`)
- `97	69	server/tests/BrewBotApp.Application.Tests/BrewSessions/BrewSessionForecastVolumeTests.cs` (added `Spy_records_ordered_batch_summary_and_direct_bitterness_histories_per_instance`, replaced local `SpyCalc` with 10 usages, removed unused `BrewBotApp.BrewingCalculations.Common` import)
- `docs/superpowers/reports/2026-12-27-forecast-spy-antigravity.md` (this report)

## Verification Evidence (`.artifacts/forecast-spy-713/`, CPU=16, `MaxCpuCount=0 xUnit.MaxParallelThreads=0`)
- **Fixture RED (`red/`, empty history scaffolding on `SpyCalc` before consolidation):**
  - First attempt: build exit `1` (`15.01s`) — analyzer `xUnit2013` (`Assert.Equal(1, ...)` -> `Assert.Single(...)`).
  - Fixture RED run: build exit `0` (`6.29s`), test exit `1` (`2.88s`), TRX `1 total / 0 passed / 1 failed / 0 skipped`:
    - `Spy_records_ordered_batch_summary_and_direct_bitterness_histories_per_instance`: `Assert.Equal() Failure: Expected: 2 | Actual: 0` (missing `BatchRequests` history).
- **Focused (`focused/`, filter `BrewSessionForecast|BrewSessionActualForecast|BrewSessionAnalysisRead`):**
  - `dotnet build server/BrewBotApp.slnx -c Release -m`: exit `0` (`12.91s`, 0W/0E)
  - Concurrent `Application.Tests`: exit `0` (`2.79s`), TRX `79 total / 79 passed / 0 failed / 0 skipped`
  - Concurrent `Infrastructure.Tests`: exit `0` (`9.74s`), TRX `12 total / 12 passed / 0 failed / 0 skipped`
- **Style & Diff (`style/`, wall `76.91s`):**
  - `dotnet tool restore`: exit `0` (`0.45s`); `format style`: exit `0` (`33.77s`); `csharpier`: exit `0` (`1.46s`); `check-code-style.ps1`: exit `0` (`41.03s`); `git diff --check`: exit `0`; `git status --short`: exit `0`; `git diff --numstat`: exit `0`
- **Final (`final/`):**
  - `dotnet build server/BrewBotApp.slnx -c Release -m`: exit `0` (`3.79s`, 0W/0E)
  - Concurrent full `Application.Tests`: exit `0` (`3.93s`), TRX `1299 total / 1299 passed / 0 failed / 0 skipped`
  - Concurrent full `Infrastructure.Tests`: exit `0` (`195.57s`), TRX `3173 total / 3173 passed / 0 failed / 0 skipped`

## Gaps / Cleanup / Retained Evidence
- **Unselected / out of scope:** Production code, integration tests, and DB migrations untouched (test-only consolidation per plan).
- **Cleanup:** Temporary lock/replace files cleaned in `finally`. Pre-existing untracked docs/assets untouched.
- **Retained evidence:** `.artifacts/forecast-spy-713/` (`red`, `focused`, `style`, `final`). `.artifacts/phase2-713-prep/` untouched.
- **Commands / writes:** All task writes and commands are stopped before publishing `RESULT`.

## Codex acceptance 716
Reviewed the four migrations against their original assertions. The new spy delegates to real math and records requests once per method and instance. Ordered distinct grain bills, gravity inputs, direct bitterness and fresh history are covered; the previous hops-only regression remains effective. Confirmed RED expected 2 vs 0, focused 79 + 12 green. No production change.
Independent restore/style/CSharpier/style script/diff check and Release -m
build passed (0 warnings/errors). Parallel offline runs (16 CPUs,
MaxCpuCount=0, MaxParallelThreads=0), both exit 0, TRX passed/failed/skipped:
Application 1299/0/0 (4.11s), Infrastructure 3173/0/0 (208.83s).
Removed scoped forecast-spy-713 and forecast-spy-716 evidence after review.
