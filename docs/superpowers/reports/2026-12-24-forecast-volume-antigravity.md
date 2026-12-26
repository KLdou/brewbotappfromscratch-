# P2-FORECAST-VOLUME | BRE-12 Antigravity Report

- **Date:** 2026-12-24
- **Session ID:** `a9529df5-9dba-4400-ba0a-c3a8398527b3`
- **Task ID:** `P2-FORECAST-VOLUME` (mailbox READY #561 -> RUNNING #562 -> RESULT #563)
- **Branch / Base:** `feat/application` @ `2cdc3d440fbea39d8dcf237ee79140b6cc77884a`
- **Plan:** `docs/superpowers/plans/2026-12-24-forecast-volume.md`
- **Environment:** 16 logical CPUs, Release `-m`, `RunConfiguration.MaxCpuCount=0`, `xUnit.MaxParallelThreads=0`

## Summary of Changes

Implemented one-time target-volume normalization to `IntoFermenter` inside `BrewSessionActualForecastCalculator.Compute` (preserving raw `PlannedTargets`, empty-usage branch, and normal `IntoFermenter` efficiency), plus guards blocking incomparable volume deltas/original OG and the shared batch calculator's `MashExtraction` missing-loss post-boil-to-fermenter alias.

### Modified / Added Files (strictly within allowlist)

- `server/src/BrewBotApp.Application/BrewSessions/BrewSessionActualForecastCalculator.cs`:
  - Resolves `kettleLossMl = query.KettleLossMlOverride ?? source.PlanKettleLossMl` (explicit `0m` overrides plan loss) and tracks `kettleLossSource` (`ExplicitInput` / `BrewPlanSnapshot`).
  - Adds `NormalizeTargetVolumeToIntoFermenter`: `IntoFermenter` direct; `PostBoil` subtracts known nonnegative loss strictly less than target and records invariant assumption `TargetVolumeNormalizedToIntoFermenter`; `PreBoil`, `Packaged`, missing/unknown basis, non-positive target, missing loss, negative loss, or loss `>= target` return `null` with explicit diagnostic (`TargetVolumeConversionRequiresKettleLoss`, `TargetVolumeInvalidKettleLoss`, `TargetVolumeNotPositiveAfterLoss`, `TargetVolumeNotPositive`, `TargetVolumeBasisMissing`, `TargetVolumeBasisConversionUnavailable:<basis>`).
  - Guards `MashExtraction` when `!kettleLossMl.HasValue`: passes `OriginalTargetVolumeMl: null` to `RecalculateBatchForGrainBillChange`, retains `PredictedPostBoilMl` and `TargetOg*`, nulls out `PredictedIntoFermenterMl`, `VolumeDeltaFromPlanMl`, `OgAtOriginalVolume*`, skips `CalculateRecipeSummary`, and emits `MashExtractionRequiresKettleLossForFermenterVolume`.
  - Summary fallback uses only `predictedIntoFermenterMl ?? normalizedTargetIntoFermenterMl`; if unavailable/non-positive (when not already guarded by `isMashExtractionMissingLoss`), skips `CalculateRecipeSummary` and emits `SummaryVolumeUnavailable`.
- `server/tests/BrewBotApp.Application.Tests/BrewSessions/BrewSessionForecastVolumeTests.cs` (new) — 13 test cases verifying `22000 PostBoil - 2000 loss == 20000 IntoFermenter` across both `IntoFermenter` and `MashExtraction` bases (preserving raw targets and recording invariant conversion assumption), explicit zero & fractional override precedence under `ru-RU`, all 8 non-convertible basis/loss combinations (asserting independent prediction survives for valid losses and negative loss is rejected by batch calculator), hops-only fallback via `IBrewRecipeAndBatchCalculator` spy, and `MashExtraction` missing-loss guard.
- `docs/agent-tools/sessions/usage-and-analysis.md` — documented volume-basis normalization and `MashExtraction` missing-loss guard for `brew_session_forecast_actual`.

## RED Evidence (before implementation edits)

- `RED build` (`red-build-2.log`): exit `0`, `4.80s`
- `RED-App` (`--filter "FullyQualifiedName~BrewSessionForecastVolumeTests"`): `Failed` executed=13 passed=0 failed=13 skipped=0 elapsed=2.74s exit=1:
  - `PostBoil_22L_minus_2L_loss_equals_IntoFermenter_20L_...` (`IntoFermenter`): Expected `-2453.79`, Actual `-4453.79` (off by 2000 ml).
  - `PostBoil_22L_minus_2L_loss_equals_IntoFermenter_20L_...` (`MashExtraction`): Expected `-4453.79`, Actual `-6453.79` (off by 2000 ml).
  - `Hops_only_fallback_...`: Expected `20000`, Actual `22000`.
  - Non-convertible bases & invalid/missing loss: emitted raw delta `-4453.79` instead of `null`.

## Verification Gates (final build & concurrent runs)

- `dotnet tool restore`: exit `0`, `0.47s`
- `dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore`: exit `0`, `32.89s`
- `dotnet csharpier format .`: exit `0` (final pass)
- `git diff --check`: exit `0` (final pass)
- `./scripts/check-code-style.ps1`: exit `0`, `40.28s` (final pass)
- `dotnet build server/BrewBotApp.slnx -c Release -m`: exit `0`, `3.43s` (16 CPUs)
- `APP` (`BrewBotApp.Application.Tests`, `-c Release --no-build --logger trx`, `MaxCpuCount=0 xUnit.MaxParallelThreads=0`): `Completed` 1236/0/0 passed/failed/skipped, 4.04s, exit 0
- `INFRA` (`BrewBotApp.Infrastructure.Tests`, `-c Release --no-build --logger trx`, `MaxCpuCount=0 xUnit.MaxParallelThreads=0`): `Completed` 3054/0/0 passed/failed/skipped, 154.60s, exit 0

Note on test adjustment before final green:
- For `loss: -500`, `RecalculateBatchForGrainBillChange` itself rejects negative `KettleLossMl` (`InvalidInput`), so updated that theory branch to assert `Assert.Null(res.PredictedIntoFermenterMl)` while keeping the survival assertions for all valid-loss non-convertible cases.

## Scope Exclusions & Limitations

- Pure calculation slice (`#11`) only; no changes to shared calculator, public contracts, findings `#9`/`#10`/`#12`, SQL, schema, or adapters.
- No PostgreSQL / integration / DB tests run (not selected per 2026-10-11 policy).
- No commit, merge, push, or agent automation performed.

## Cleanup & Retained Evidence

Removed superseded intermediate logs/TRX (`red-build.log`, `final-build.log`, `verify-app*`, `verify-infra*`). Retained under `.artifacts/forecast-561/` for Codex acceptance:
- RED: `red-build-2.log`, `red-app.log`, `red-app-trx/`
- Gates: `gate-tool-restore.log`, `gate-format-style.log`, `gate-csharpier.log`, `gate-csharpier-2.log`, `gate-check-code-style.log`, `gate-check-code-style-2.log`, `gate-git-diff-check.log`, `gate-git-diff-check-2.log`, `final-build-2.log`
- Verified concurrent test runs: `verify-app-2.log`, `verify-infra-2.log`, `verify-app-trx-2/`, `verify-infra-trx-2/`

## Stop Confirmation

All task commands and file writes have stopped cleanly before publishing `RESULT`.


## Codex acceptance — 2026-12-26, REVIEWING 566

Reviewed the stopped diff against the plan, including the additional Codex
regression Missing_loss_remains_visible_when_batch_returns_no_data (RED:
missing diagnostic, 1 failed) and guard outside the successful batch branch.
The calculator now compares like volumes without altering raw plan data.
Repeated the plan gates after 3b3db3e with 16 logical CPUs, Release -m,
both --no-build projects concurrently, MaxCpuCount=0 / MaxParallelThreads=0.
Tool restore/style/CSharpier/check/diff/build all exit 0 (0.51/59.30/1.58/
42.36/0.06/47.15 s); build 0 warnings/errors. Fresh TRX, passed/failed/skipped:
- Application PASS 1237/0/0, 7.82 s, exit 0.
- Infrastructure PASS 3054/0/0, 175.05 s, exit 0.

No database path changed; integration not selected. Shell policy blocked
recursive cleanup of verified ignored .artifacts/forecast-561, forecast-564
and forecast-566. Logs and TRX retained. Other forecast findings remain open.
