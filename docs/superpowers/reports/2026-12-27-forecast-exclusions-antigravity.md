# P2-FORECAST-EXCLUSIONS — Antigravity Report

- **Task:** `P2-FORECAST-EXCLUSIONS` (seq `709` -> `710` -> `711`), session `cc8ffed1-c995-4960-a96a-1085f478f736`
- **Branch / Base HEAD:** `feat/application` @ `8567cb2` (no commits/pushes made)
- **Outcome:** `completed`

## Files Changed (exact allowlist, `git diff --numstat`)
- `15	11	server/src/BrewBotApp.Application/BrewSessions/BrewSessionActualForecastCalculator.cs`
  - Added `excludedIdSet = new HashSet<Guid>()` alongside the single ordered `excludedIds = new List<Guid>()` per forecast.
  - Updated `AddUniqueId(List<Guid> ids, HashSet<Guid> idSet, Guid id)` to append only when `idSet.Add(id)` returns `true` (eliminating `List.Contains` scans while never relying on `HashSet` enumeration order).
  - Updated all 9 call sites including local loop, batch recalculation, and `ApplyBitternessResult` (shared across summary and hops-only paths). Kept `actualUsageIds` filtering intact. No public API changes or new packages.
- `151	0	server/tests/BrewBotApp.Application.Tests/BrewSessions/BrewSessionForecastInputsTests.cs`
  - Added `Excluded_usage_ids_preserve_first_seen_order_across_local_and_calculator_exclusions_without_plan_ids` (non-sorted GUIDs across skipped mass, missing boil timing, missing whirlpool temp also excluded by shared calculator, missing hop mass, missing malt extract from batch, and missing AA from summary bitterness; asserts exact order, uniqueness, no plan IDs, valid items retained, diagnostics, incomplete flag, and `SummaryCallCount == 1` / `BitternessCallCount == 0`).
  - Added `Excluded_usage_ids_for_10k_distinct_missing_mass_usages_preserve_exact_order` (10,000 deterministic `Random(42)` non-sorted missing-mass malt IDs; exact sequence, zero calculator calls, no wall-clock assertions).
- `docs/superpowers/reports/2026-12-27-forecast-exclusions-antigravity.md` (this report)

## Performance RED / AFTER Evidence (uncommitted scratch harness under `.artifacts/forecast-exclusions-709/bench/`)
- **Environment:** Windows `10.0.26100` X64, `.NET 10.0.12`, CPU=16, `SERVER_GC=False`, Release `--no-incremental`, `warmup=3/2`, `iters=9`, setup excluded, deterministic `Random(42)` GUIDs (`distinctHashCodes`: `1000/1000` and `10000/10000`), zero batch/summary/bitterness calls (throwing stub).
- **Theoretical work:** Prior `List<Guid>.Contains` scanned `n(n-1)/2` IDs (`499,500` at `n=1,000`, `49,995,000` at `n=10,000`, ratio `100.09x`) vs `O(n)` hash-set insertions (`10x` growth).
- **Measured clean medians (`before-clean.log` vs `after-clean.log`, SHA256 verified on restore):**
  - `EXCL_1K`: `0.3689 ms` (min `0.3614`, max `28.4712`) -> `0.1260 ms` (min `0.1220`, max `27.0992`) (`2.93x` faster)
  - `EXCL_10K`: `21.2619 ms` (min `20.9130`, max `24.8236`) -> `1.1854 ms` (min `0.8659`, max `2.9459`) (`17.94x` faster)
  - Measured growth `10K / 1K`: **`57.64x`** -> **`9.41x`** (linear)
- **Superseded scratch runs (noted honestly):** Initial `before.log`/`after.log` used a synthetic GUID formula where `scrambled ^ scrambled == 0` forced 100% hash collisions; initial `after-v2.log` hit a stale incremental DLL timestamp. Both were superseded by the clean `--no-incremental` `before-clean.log`/`after-clean.log` runs above.

## Verification Evidence (`.artifacts/forecast-exclusions-709/`, CPU=16, `MaxCpuCount=0 xUnit.MaxParallelThreads=0`)
- **Pre-edit tests (`pre-tests/`, existing code):** First build exit `1` (`PlanIngredientId` nullable fix); first test run `1/2` (missing timing resolved to `parentDurationSeconds` -> set `PlannedTotalBoilDurationSeconds = null`); rerun build exit `0` (`3.86s`), test exit `0` (`2.87s`), TRX `2 total / 2 passed / 0 failed / 0 skipped` (no fake functional RED).
- **Focused (`focused/`, filter `BrewSessionForecast|BrewSessionActualForecast|BrewSessionAnalysisRead`):**
  - `dotnet build server/BrewBotApp.slnx -c Release -m`: exit `0` (`12.57s`, 0W/0E)
  - Concurrent `Application.Tests`: exit `0` (`3.16s`), TRX `78 total / 78 passed / 0 failed / 0 skipped`
  - Concurrent `Infrastructure.Tests`: exit `0` (`9.57s`), TRX `12 total / 12 passed / 0 failed / 0 skipped`
- **Style & Diff (`style/`, wall `78.87s`):**
  - `dotnet tool restore`: exit `0` (`0.45s`); `format style`: exit `0` (`34.84s`); `csharpier`: exit `0` (`1.43s`); `check-code-style.ps1`: exit `0` (`41.96s`); `git diff --check`: exit `0`; `git status --short`: exit `0`; `git diff --numstat`: exit `0`
- **Final (`final/`):**
  - `dotnet build server/BrewBotApp.slnx -c Release -m`: exit `0` (`2.56s`, 0W/0E)
  - Concurrent full `Application.Tests`: exit `0` (`3.7s`), TRX `1298 total / 1298 passed / 0 failed / 0 skipped`
  - Concurrent full `Infrastructure.Tests`: exit `0` (`196.1s`), TRX `3173 total / 3173 passed / 0 failed / 0 skipped`

## Gaps / Cleanup / Retained Evidence
- **Unselected / out of scope:** Integration tests and live DB migrations not run (offline unit-test task per plan).
- **Cleanup:** Temporary lock/replace files and backup `after-calc.cs` removed; no benchmark harness committed (lives only in ignored `.artifacts/forecast-exclusions-709/bench/`).
- **Retained evidence:** `.artifacts/forecast-exclusions-709/` (`bench`, `pre-tests`, `focused`, `style`, `final`). `.artifacts/phase2-709-prep/` untouched.
- **Commands / writes:** All task writes and commands are stopped before publishing `RESULT`.

## Codex acceptance 712
Reviewed all exclusion paths during independent verification. The set
only tests membership; the list retains first-seen order across stages.
Checked pre-edit green controls, benchmark harness and both clean logs.
10k median improved from 21.2619 to 1.1854 ms for this local fixture;
hash insertion is expected constant time, not a worst-case guarantee.
Independent restore/style/CSharpier/style script/diff check and Release -m
build passed (0 warnings/errors). Parallel offline runs (16 CPUs,
MaxCpuCount=0, MaxParallelThreads=0), both exit 0, TRX passed/failed/skipped:
Application 1298/0/0 (4.06s), Infrastructure 3173/0/0 (196s).
Removed scoped forecast-exclusions-709 and forecast-exclusions-712 evidence after review.
