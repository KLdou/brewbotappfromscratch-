# P2-FORECAST-TIMING-INDEX — Antigravity Report

- **Task:** `P2-FORECAST-TIMING-INDEX` (BRE-12 29710d5dc2d7 P3 #2)
- **Session / seq:** `cc8ffed1-c995-4960-a96a-1085f478f736` / claimed `733 -> 734`, result `735`
- **Branch / base HEAD:** `feat/application` / `2564145` (no commits or pushes)

## Changed files (`git diff --numstat`)
- `29 / 12` `server/src/BrewBotApp.Infrastructure/Repositories/BrewSessionAnalysisReadRepository.cs`
- `382 / 0` `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewSessionAnalysisReadRepositoryTests.cs`
- Added this report: `docs/superpowers/reports/2026-12-27-forecast-timing-index-antigravity.md`

## Implementation summary
- Built `stepById` and `candidatesByPlanIngId` in a single pass over SQL-ordered `planSteps` (`OrderBy(ps => ps.Position).ThenBy(ps => ps.Id)`), eliminating the redundant `.GroupBy(...).OrderBy(...).ThenBy(...)` second sort per ingredient while preserving exact candidate order, SQL, and query count.
- Added a per-call `resolvedTimingByPlanIngId` dictionary in `LoadForecastSourceAsync` to resolve and memoize `(int? DurationSeconds, decimal? TemperatureC)` once per distinct used `PlanIngredientId` (including `(null, null)` misses). No global/cross-call cache and no step evaluation for unused ingredients.
- Characterized before refactoring via `LoadForecastSourceAsync_resolves_shared_plan_ingredient_timing_consistently_and_reflects_step_changes_between_calls` covering multiple usages sharing a late valid step after invalid steps (negative duration/offset, excess offset with bogus temp), repeated all-invalid misses, missing-steps misses, unused steps, and mutating `BrewPlanStepRow` between calls to prove all usages reflect updated timings.

## Cost evidence (`.artifacts/forecast-timing-index-733/bench/`, no production instrumentation)
- Scenario: `usages=500` (`250` sharing `piLateValid` with `400` invalid prefix steps + `1` late valid step; `250` sharing `piAllInvalid` with `400` invalid steps), plus `400` unused ingredient steps (`steps=1202`), Release `--no-incremental`, `warmup=3`, `iters=15`, `cpu=16`, `serverGc=False`:
  - **Deterministic candidate-step visits:** `250 * 401 + 250 * 400 = 200,250` → `1 * 401 + 1 * 400 = 801` (**250x** fewer visits; repeated miss `100,000 → 400`), plus `0` redundant candidate sorts per ingredient.
  - **End-to-end `LoadForecastSourceAsync` median** (dominated by in-memory `EnumerableQuery` usage/revision joins): `before=32.0142ms` (`p25=30.7076ms`, `p75=32.8470ms`) → `after=28.2224ms` (`p25=27.1768ms`, `p75=29.5766ms`, `-3.79ms`).

## Verification evidence (`.artifacts/forecast-timing-index-733/`, CPU=16, `RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`)
- **Baseline characterization (`baseline/`):** `dotnet build server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj -c Release -m` exit `0` (`34.94s`); targeted `Infrastructure.Tests` exit `0` (`3.83s`), TRX `2/2 passed` (no artificial RED for behavior-preserving refactor).
- **Focused (`focused/`):**
  - `dotnet build server/BrewBotApp.slnx -c Release -m` exit `0`, `0W/0E` (`5.35s`).
  - `Application.Tests` filter `FullyQualifiedName~BrewSessionForecast|FullyQualifiedName~BrewSessionActualForecast|FullyQualifiedName~BrewSessionAnalysisRead`: exit `0` (`3.21s`), TRX `83/83 passed`.
  - `Infrastructure.Tests` same filter: exit `0` (`12.67s`), TRX `15/15 passed`.
- **Style & diff (`style/`, `82.41s` total):** `dotnet tool restore` exit `0`; `dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore` exit `0`; `dotnet csharpier format .` exit `0`; `./scripts/check-code-style.ps1` exit `0`; `git diff --check` exit `0`.
- **Final build & concurrent suites (`final/`):**
  - `dotnet build server/BrewBotApp.slnx -c Release -m` exit `0`, `0W/0E` (`5.39s`).
  - `Application.Tests` (`--no-build`): exit `0` (`3.7s`), TRX `1303 total / 1303 executed / 1303 passed / 0 failed / 0 skipped`.
  - `Infrastructure.Tests` (`--no-build`): exit `0` (`199.42s`), TRX `3176 total / 3176 executed / 3176 passed / 0 failed / 0 skipped`.
  - `Get.IntegrationTests` (`--no-build`, `--filter "GetScenario=sessions.forecast|GetScenario=sessions.forecast.analysis"`, child-only `BREWBOT_TEST_READ_ENV_FILE` pointing to existing child B `.env.get-tests.local`): exit `0` (`17.39s`), TRX `3 total / 3 executed / 3 passed / 0 failed / 0 skipped`.

## Limitations & unselected checks
- Only SELECT-only GET scenarios `sessions.forecast` and `sessions.forecast.analysis` were run on existing child B (no secrets read/printed, no provisioning/seeding/writes). Other integration suites were not run.
- Scratch benchmark uses `RepositoryTestUnitOfWork` (`EnumerableQuery`), so wall-clock median includes in-memory join overhead; deterministic visit counts show the exact algorithmic reduction.
- Untracked pre-existing repo files and `.artifacts/phase2-*-prep/` were left untouched.

## Cleanup & stop status
- Retained logs, TRX files, and scratch benchmark under `.artifacts/forecast-timing-index-733/` for Codex inspection. First `Bench` build failed `IDE0011` (missing braces in scratch `Program.cs`) and was fixed before collecting `before.log` / `after.log`.
- `.agent-exchange/STOP` absent. All task writes and commands are stopped before publishing `RESULT`.

## Codex acceptance 736
Reviewed during gates: SQL still orders by position and ID; per-call
lookup caches duration and temperature together, including missing pairs.
Checked repeated hits and misses across two calls and baseline 2 green.
Verified benchmark setup and medians, analytical counts (not live SQL),
focused 83 + 15 and all three selected GET test names.
Independent restore/style/CSharpier/style script/diff check and Release -m
build passed (0 warnings/errors). Parallel runs (16 CPUs,
MaxCpuCount=0, MaxParallelThreads=0), all exit 0, TRX passed/failed/skipped:
Application 1303/0/0 (4.18s), Infrastructure 3176/0/0 (210.55s).
GET B sessions.forecast + sessions.forecast.analysis SELECT only: 3/0/0 (12.05s).
Removed scoped forecast-timing-index-733 and forecast-timing-index-736 evidence after review.
