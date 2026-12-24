# P2-FORECAST-OPTIONS | BRE-12 Antigravity Report

- **Date:** 2026-12-24
- **Session ID:** `a9529df5-9dba-4400-ba0a-c3a8398527b3`
- **Task ID:** `P2-FORECAST-OPTIONS` (mailbox READY #553 -> RUNNING #554 -> RESULT #555)
- **Branch / Base:** `feat/application` @ `1b9858c009cdc0cc58a806a95a06469eaf7ac368`
- **Plan:** `docs/superpowers/plans/2026-12-24-forecast-options.md`
- **Environment:** 16 logical CPUs, Release `-m`, `RunConfiguration.MaxCpuCount=0`, `xUnit.MaxParallelThreads=0`

## Summary of Changes

Normalized `EfficiencyBasisOverride` and `IbuMethod` once in `BrewSessionAnalysisQueries.ForecastActualCompositionAsync` using `Trim()`, preserving `Ordinal` case sensitivity, `null` fallback semantics, and caller query immutability via `query with { ... }`. Previously, validation compared the trimmed values while `BrewSessionActualForecastCalculator.Compute` received raw untrimmed strings, causing whitespace-padded `"MashExtraction"` / `"Rager"` to silently fall back to `IntoFermenter` / `Tinseth` while echoing the raw padded string in the DTO.

### Modified / Added Files (strictly within allowlist)

- `server/src/BrewBotApp.Application/BrewSessions/Queries/BrewSessionAnalysisQueries.cs` — trimmed and validated `EfficiencyBasisOverride` and `IbuMethod` once, passing an immutable copy (`query with { EfficiencyBasisOverride = normalizedEfficiencyBasis, IbuMethod = normalizedIbuMethod }`) to `BrewSessionActualForecastCalculator.Compute` (unchanged repository parameters and validation order).
- `server/tests/BrewBotApp.Application.Tests/BrewSessions/BrewSessionForecastOptionsTests.cs` (new) — 2 tests using an `IBrewRecipeAndBatchCalculator` spy delegating to the real `BrewRecipeAndBatchCalculator` to verify `BatchRecalculationRequest.EfficiencyBasis`, `RecipeSummaryRequest.EfficiencyBasis`, `RecipeSummaryRequest.IbuMethod`, canonical DTO labels, numeric parity vs unpadded baseline, query immutability, independent overrides (spaces and tabs), null plan/default fallback, empty-usage branch, and rejection of empty/whitespace/wrong-case/unsupported tokens before repository access.
- `docs/agent-tools/sessions/usage-and-analysis.md` — documented single-pass `Trim()` normalization and `Ordinal` validation for `efficiencyBasisOverride` and `ibuMethod`.

## RED Evidence (before implementation edits)

- `RED build` (`red-build-3.log`): exit `0`, `3.48s`
- `RED-App` (`--filter "FullyQualifiedName~BrewSessionForecastOptionsTests"`): `Failed` executed=2 passed=0 failed=2 skipped=0 elapsed=2.51s exit=1:
  - `Forecast_normalizes_whitespace_padded_options_...`: `Expected: MashExtraction Actual: IntoFermenter` (calculator silently fell back to `IntoFermenter` for padded `" \tMashExtraction\t "`).
  - `Forecast_rejects_empty_whitespace_wrong_case_...`: `Expected: "MashExtraction" Actual: " MashExtraction "` (empty-usage DTO echoed untrimmed string).

## Verification Gates (final build & concurrent runs)

- `dotnet tool restore`: exit `0`, `0.45s`
- `dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore`: exit `0`, `32.36s`
- `dotnet csharpier format .`: exit `0`, `1.35s`
- `./scripts/check-code-style.ps1`: exit `0`, `40.16s`
- `git diff --check`: exit `0`, `0.06s`
- `dotnet build server/BrewBotApp.slnx -c Release -m`: exit `0`, `12.67s` (16 CPUs)
- `APP` (`BrewBotApp.Application.Tests`, `-c Release --no-build --logger trx`, `MaxCpuCount=0 xUnit.MaxParallelThreads=0`): `Completed` 1223/0/0 passed/failed/skipped, 3.87s, exit 0
- `INFRA` (`BrewBotApp.Infrastructure.Tests`, `-c Release --no-build --logger trx`, `MaxCpuCount=0 xUnit.MaxParallelThreads=0`): `Completed` 3054/0/0 passed/failed/skipped, 168.20s, exit 0

## Scope Exclusions & Limitations

- Validation/normalization only; no changes to calculation algorithms, plan assumptions, public contracts, timeline, SQL, GET read paths, schema, adapters, or findings 9–12.
- No PostgreSQL / integration / DB tests run (not selected per 2026-10-11 policy).
- No commit, merge, push, or agent automation performed.

## Cleanup & Retained Evidence

Removed superseded intermediate test-draft build logs (`red-build.log`, `red-build-2.log`). Retained under `.artifacts/forecast-553/` for Codex acceptance:
- RED: `red-build-3.log`, `red-app.log`, `red-app-trx/`
- Gates: `gate-tool-restore.log`, `gate-format-style.log`, `gate-csharpier.log`, `gate-check-code-style.log`, `gate-git-diff-check.log`, `final-build.log`
- Verified concurrent test runs: `verify-app.log`, `verify-infra.log`, `verify-app-trx/`, `verify-infra-trx/`

## Stop Confirmation

All task commands and file writes have stopped cleanly before publishing `RESULT`.
