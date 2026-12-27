# P2-FORECAST-OPTIONS-PROOF — Antigravity Report

- Task: `P2-FORECAST-OPTIONS-PROOF` (sequence `785 -> 786`, baseline `195fef2`, branch `feat/application`)
- Mode: Paired file mode (`tests_final: true`), test-only extension; no production, DB, integration, settings, Git index, or commit changes.
- Rules checked: `AGENTS.md`, `GEMINI.md`, `docs/agent-file-protocol.md`, `docs/agent-rules/verification.md` (unchanged from `7e2dead`).

## Files changed (exact allowlist)
- `server/tests/BrewBotApp.Application.Tests/BrewSessions/BrewSessionForecastOptionsTests.cs` (`+146/-38`):
  - Added `ExecuteWithFreshSpyAsync` helper creating a fresh `BrewSessionForecastCalculatorSpy` per call and asserting `LoadCallCount == 1`, `Assert.Single(spy.BatchRequests)`, and `Assert.Single(spy.SummaryRequests)`.
  - Verified malt usage (`source.Usages[0].UsageId`, `DryBasis` + `4%` moisture) is not in `ExcludedUsageIds`, `PredictedIntoFermenterMl` is non-null and equal between padded and canonical `MashExtraction`/`Rager`, and `IntoFermenter` predicts exactly `1000m` ml more into fermenter than `MashExtraction` on the same source (`PlanKettleLossMl = 1000m`).
  - Documented and asserted why `ExcludedUsageIds` contains only the hop usage (`[hopUsageId]`) and `PredictedIbu` is `null` (`CreateValidSource` omits `SelectedPreBoilGravity`/`SelectedPreBoilVolume`, so `CalculateBitterness` lacks boil gravity), proving actual `IbuMethod` via the real `RecipeSummaryRequest.IbuMethod` enum instead of comparing `null == null`.
  - Added `Forecast_distinguishes_single_option_overrides_from_plan_defaults` covering: plan `IntoFermenter` + padded `MashExtraction` only -> `MashExtraction`/`Tinseth`; plan `MashExtraction` + padded `Rager` only -> `MashExtraction`/`Rager`; plan `MashExtraction` without overrides -> `MashExtraction`/`Tinseth` (both calculator requests and both canonical DTO labels per case).
  - Preserved null-plan defaults, validation before repo (also asserting `BatchCallCount == 0` and `SummaryCallCount == 0`), query immutability, and empty usages (asserting `BatchCallCount == 0` and `SummaryCallCount == 0`).
- `docs/superpowers/reports/2026-12-27-forecast-options-proof-antigravity.md` (this report).

## Verification (logical CPUs: `16`, concurrency: `MaxCpuCount=0 xUnit.MaxParallelThreads=0`)
- Initial run (retained in `.artifacts/forecast-options-proof-785/final/`): `style` exit `0` (`80.06s`), `build` exit `0` (`15.17s`, `0W/0E`), `focused` exit `1` (`2.89s`, `1/2/0`): initial `Assert.Empty(ExcludedUsageIds)` failed because the hop usage (not malt) is excluded when `CreateValidSource` has no boil gravity/pre-boil volume. Updated assertions to `Assert.DoesNotContain(maltUsageId, ...)`, `Assert.Equal([hopUsageId], ...)`, and `Assert.Null(PredictedIbu)`.
- Final run (`.artifacts/forecast-options-proof-785/final-v2/`):
  - Style/format (`tool restore`, `dotnet format style --diagnostics IDE0011 IDE0009 IDE1006`, `dotnet csharpier format .`, `./scripts/check-code-style.ps1`, `git diff --check`, `git status --short`): exit `0`, `79.55s`, `style.log` / `style.exit`.
  - Build (`dotnet build server/BrewBotApp.slnx -c Release -m`): exit `0`, `3.77s`, `0 Warning(s) | 0 Error(s)`, `build.log` / `build.exit`.
  - Focused (`Application.Tests`, `--filter "FullyQualifiedName~BrewSessionForecastOptions"`): exit `0`, `2.56s`, `total=3 executed=3 passed=3 failed=0 error=0 notExecuted=0`, `focused.log` / `focused.exit` / `trx-focused/Kanstantsin_DESKTOP-GC5CBVH_2026-12-27_22_21_05_net10.0.trx`.
  - Concurrent `Application.Tests`: exit `0`, `4.01s`, `total=1304 executed=1304 passed=1304 failed=0 error=0 notExecuted=0`, `app.log` / `app.exit` / `trx-app/Kanstantsin_DESKTOP-GC5CBVH_2026-12-27_22_21_09_net10.0.trx`.
  - Concurrent `Infrastructure.Tests`: exit `0`, `210.87s`, `total=3228 executed=3228 passed=3228 failed=0 error=0 notExecuted=0`, `infra.log` / `infra.exit` / `trx-infra/Kanstantsin_DESKTOP-GC5CBVH_2026-12-27_22_21_11_net10.0.trx`.
  - Concurrent wall time: `212.93s` (`concurrent.wall`, via `Start-Job` with explicit `$LASTEXITCODE` files).

## Notes, cleanup & handoff
- `tests_final`: `true` (all final assigned checks passed with explicit exit `0` on unchanged final inputs).
- No artificial RED performed per plan; no production defects found.
- Limitations / unselected checks: offline unit tests only; PostgreSQL/integration suites not selected.
- Evidence retained under `.artifacts/forecast-options-proof-785/` (`final/` and `final-v2/`) through review; no pre-existing untracked files touched.
- Confirmation: all task writes and commands have stopped.

## Codex acceptance 788
Verified fresh spies with single requests, isolated options and plan fallback, retained DryBasis malt vs excluded hop, non-null volume and 1000 ml differential. Gemini tests_final=true final-v2 build/runner exits 0, focused 3/0/0, App 1304/0/0, Infra 3228/0/0. No Codex rerun.
Removed scoped forecast-options-proof-785 evidence after review.
