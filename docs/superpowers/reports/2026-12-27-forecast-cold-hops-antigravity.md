# P2-FORECAST-COLD-HOPS — Antigravity Report

- Task ID: `P2-FORECAST-COLD-HOPS` (mailbox `681` → `682` → `683`)
- Session ID: `cc8ffed1-c995-4960-a96a-1085f478f736`
- Worktree / Branch / Base HEAD: `D:\Projects\brewbotappfromscratch` / `feat/application` / `76e4ecb`
- Plan: `docs/superpowers/plans/2026-12-27-forecast-cold-hops.md`
- Date (UTC): `2026-12-27`

## Changed Files (exact allowlist)

- `server/src/BrewBotApp.Application/BrewSessions/BrewSessionActualForecastCalculator.cs` (`+15 / -0`):
  - Tracked `allUsagesAreColdSideHops = source.Usages.Count > 0` during the existing single iteration; clears it on fermentables, non-cold hops, and non-hop/non-fermentable rows (`else`).
  - Added `else if (allUsagesAreColdSideHops && !isMashExtractionMissingLoss && summaryVolumeMl is > 0m)` after the `fermentables.Count > 0 || hops.Count > 0` block to set `predictedIbu = 0m` without calling `CalculateRecipeSummary` or inventing any other metrics.
  - Preserves empty-usages, missing/unsafe-volume, `MashExtraction` missing-loss, mixed unresolved/unusable hot hop, malt+cold, and hot+cold behavior. No public shape, persistence, shared math, or dependency changes.
- `server/tests/BrewBotApp.Application.Tests/BrewSessions/BrewSessionActualForecastCalculatorTests.cs` (`+233 / -0`):
  - Added `Cold_hop_only_without_aa_timing_or_gravity_reports_zero_ibu_without_summary_call` (`Fermentation`, `Packaging`, `Fermentation+Packaging`).
  - Added `Cold_hop_only_with_safe_converted_post_boil_target_reports_zero_ibu_without_summary_call`.
  - Added `Empty_usages_and_cold_hop_only_with_missing_or_unsafe_volume_keep_null_ibu` (empty, null target, zero target, `PostBoil` without kettle loss, `MashExtraction` without kettle loss).
  - Added `Cold_hop_mixed_with_unresolved_or_unusable_hot_hop_keeps_null_incomplete_ibu_with_exact_exclusion` (`DryHop`, `Boil` missing timing).
  - Added `Cold_hop_mixed_with_non_hop_usage_without_fermentables_keeps_null_ibu` (`Packaging` + `Yeast`).
- `docs/superpowers/reports/2026-12-27-forecast-cold-hops-antigravity.md` (this report).

## Verification Evidence

Environment: `CPU=16`; unit tests ran with `RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`; `Application.Tests` and `Infrastructure.Tests` executed concurrently after a single `Release -m` build.

- **RED** (`.artifacts/forecast-cold-hops-681/red/`):
  - `dotnet build server/tests/BrewBotApp.Application.Tests/BrewBotApp.Application.Tests.csproj -c Release -m` → exit `0` (`15.71s`).
  - `dotnet test ... --filter FullyQualifiedName~BrewSessionActualForecastCalculatorTests` → exit `1` (`2.87s`), TRX `total=31 passed=27 failed=4 notExecuted=0`.
  - All 4 failures were exact behavioral `Expected: 0 | Actual: null` (`Fermentation`, `Packaging`, `Fermentation+Packaging`, and safe converted `PostBoil` target).
- **Focused** (`.artifacts/forecast-cold-hops-681/focused/`, filter `BrewSessionForecast|BrewSessionActualForecast|BrewSessionAnalysisRead`):
  - `dotnet build server/BrewBotApp.slnx -c Release -m` → exit `0` (`22.16s`, `0 Warning(s)`, `0 Error(s)`).
  - `Application.Tests` → exit `0` (`2.66s`), TRX `total=67 passed=67 failed=0 notExecuted=0`.
  - `Infrastructure.Tests` → exit `0` (`9.88s`), TRX `total=12 passed=12 failed=0 notExecuted=0`.
- **Style & diff** (`.artifacts/forecast-cold-hops-681/style/`, wall `76.52s`):
  - `dotnet tool restore` → exit `0` (`0.36s`).
  - `dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore` → exit `0` (`33.68s`).
  - `dotnet csharpier format .` → exit `0` (`1.46s`).
  - `./scripts/check-code-style.ps1` → exit `0` (`40.89s`).
  - `git diff --check` → exit `0`; `git status --short` → exit `0` (only allowlist source files modified).
- **Final** (`.artifacts/forecast-cold-hops-681/final/`):
  - `dotnet build server/BrewBotApp.slnx -c Release -m` → exit `0` (`3.66s`, `0 Warning(s)`, `0 Error(s)`).
  - `Application.Tests` (full, `--no-build`) → exit `0` (`3.67s`), TRX `total=1287 passed=1287 failed=0 notExecuted=0`.
  - `Infrastructure.Tests` (full, `--no-build`) → exit `0` (`195.53s`), TRX `total=3173 passed=3173 failed=0 notExecuted=0`.

## Limitations, Gaps, Cleanup & Retained Evidence

- Offline unit verification only: no PostgreSQL, GET, or RoundTrip integration suites executed per plan.
- No commits, pushes, or edits outside allowlist; `.artifacts/phase2-681-prep/` untouched.
- Retained evidence: `.artifacts/forecast-cold-hops-681/{red,focused,style,final}/` (logs and TRX files).
- Cleanup: none performed on retained evidence (Codex handles cleanup after acceptance).
- Protocol note: `RESULT` uses `result.outcome="completed"`, `result.message`, `result.commands_stopped=true`, and exact `result.report_path` (fixing the `679` schema mistake).
- **All task writes and commands are stopped** before publishing `RESULT`.

## Codex acceptance 684
Reviewed code and tests during independent verification. Only nonempty
all-cold hop lists with a safe positive volume reach the zero fallback;
mixed inputs, missing loss and unknown stages do not. No invented gravity,
volume or summary call. Verified four expected RED failures and green runs.
Independent restore/style/CSharpier/style script/diff check and Release -m
build passed (0 warnings/errors). Parallel offline runs (16 CPUs,
MaxCpuCount=0, MaxParallelThreads=0), both exit 0, TRX passed/failed/skipped:
Application 1287/0/0 (4.06s), Infrastructure 3173/0/0 (190.76s).
Removed scoped forecast-cold-hops-681 and forecast-cold-hops-684 evidence after review.
