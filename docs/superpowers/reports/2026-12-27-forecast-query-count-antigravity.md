# P2-FORECAST-QUERY-COUNT — Antigravity Report

- **Task:** `P2-FORECAST-QUERY-COUNT` (BRE-12 e05ba21cddac P3 #2)
- **Session / seq:** `cc8ffed1-c995-4960-a96a-1085f478f736` / claimed `729 -> 730`, result `731`
- **Branch / base HEAD:** `feat/application` / `d6bab91` (test harness and tests only; no production changes, commits, or pushes)

## Changed files (`git diff --numstat`)
- `37 / 5` `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/TestAsyncQuery.cs`
- `118 / 4` `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewSessionAnalysisReadRepositoryTests.cs`
- Added this report: `docs/superpowers/reports/2026-12-27-forecast-query-count-antigravity.md`

## Implementation summary
- Added opt-in per-instance `Action? onExecute` overload `TestAsyncQuery.AsTestAsyncQueryable<T>(this IEnumerable<T>, Action?)` and corresponding constructors on `TestAsyncEnumerable<T>` and `TestAsyncQueryProvider<TEntity>`, preserving existing single-argument signatures and unobserved default behavior (no global/static mutable state).
- Propagated `this.onExecute` through `IQueryable.Provider`, non-generic `CreateQuery(Expression)`, and generic `CreateQuery<TElement>(Expression)`.
- Invoked `this.onExecute?.Invoke()` exactly once per top-level async materialization after `cancellationToken.ThrowIfCancellationRequested()` in `GetAsyncEnumerator` (list/stream paths) and `ExecuteAsync` (scalar paths, before the `Task<>` / fallback branch). Synchronous enumeration and joined inner `IEnumerable` evaluations are not counted, avoiding double-counting.
- Updated `CountingUnitOfWork.GetTable<T>()` to wrap `BrewMeasurementSelectionRow`, `BrewMeasurementRow`, and `MeasurementRevisionRow` with the same `MeasurementSelectionQueryCount` execution observer instead of incrementing eagerly on `GetTable`. Kept unrelated `ReferenceQueryCount` untouched.
- Tightened `Boundary_guards_and_sql_translation_succeed` to assert exact count `2` of `\bLEFT\s+JOIN\b` in generated Npgsql SQL for `BuildPreBoilMeasurementsQuery`.
- Added `CountingUnitOfWork_counts_async_measurement_executions_not_table_access_and_preserves_cancellation` verifying zero count on composition, `2` on double `ToListAsync`, propagation via non-generic `CreateQuery`, independent scalar (`CountAsync`) and list (`ToListAsync`) counts for `BrewMeasurementRow` and `MeasurementRevisionRow`, cancellation throwing without incrementing, and default unobserved isolation.

## Verification evidence (`.artifacts/forecast-query-count-729/`, CPU=16, `RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`)
- **RED (`red/`):** `dotnet build server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj -c Release -m` exit `0` (`35.03s`); targeted `Infrastructure.Tests` exit `1` (`8.9s`), TRX `2 total / 2 executed / 1 passed / 1 failed / 0 skipped` (`CountingUnitOfWork` test failed on `Expected: 0 | Actual: 1` right after composition; SQL 2-join check passed).
- **Focused (`focused/`):**
  - `dotnet build server/BrewBotApp.slnx -c Release -m` exit `0`, `0W/0E` (`13.34s`).
  - `Application.Tests` filter `FullyQualifiedName~BrewSessionForecast|FullyQualifiedName~BrewSessionActualForecast|FullyQualifiedName~BrewSessionAnalysisRead`: exit `0` (`3.42s`), TRX `83/83 passed`.
  - `Infrastructure.Tests` same filter: exit `0` (`10.45s`), TRX `14/14 passed` (includes `MeasurementSelectionQueryCount == 1` with both roles populated and `0` for foreign owner).
- **Style & diff (`style/`, `82.86s` total):** `dotnet tool restore` exit `0`; `dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore` exit `0`; `dotnet csharpier format .` exit `0`; `./scripts/check-code-style.ps1` exit `0`; `git diff --check` exit `0`.
- **Final build & concurrent full unit suites (`final/`):**
  - `dotnet build server/BrewBotApp.slnx -c Release -m` exit `0`, `0W/0E` (`6.97s`).
  - `Application.Tests` (`--no-build`): exit `0` (`3.71s`), TRX `1303 total / 1303 executed / 1303 passed / 0 failed / 0 skipped`.
  - `Infrastructure.Tests` (`--no-build`): exit `0` (`200.46s`), TRX `3175 total / 3175 executed / 3175 passed / 0 failed / 0 skipped`.

## Limitations & unselected checks
- Offline test-harness verification only: `TestAsyncQuery` observes EF-style top-level async materializations (`GetAsyncEnumerator` / `ExecuteAsync`), not synchronous `ToList()`/`Count()` or live PostgreSQL query execution.
- Generated SQL `LEFT JOIN` verification is translation-only (`ToQueryString()`), not live DB execution.
- `ReferenceQueryCount` and unrelated test doubles were intentionally left untouched.
- Untracked pre-existing repo files and `.artifacts/phase2-*-prep/` were left untouched.

## Cleanup & stop status
- Retained logs and TRX files under `.artifacts/forecast-query-count-729/` for Codex inspection; no stray temporary files created.
- `.agent-exchange/STOP` absent. All task writes and commands are stopped before publishing `RESULT`.

## Codex acceptance 732
Reviewed during gates: observer follows generic and non-generic projections,
counts async enumeration and scalar execution on all three roots without
counting joined inputs separately. Pre-canceled calls throw before counting.
Confirmed RED 0 vs 1 after composition and focused 83 + 14. SQL shape is
verified separately, not live PostgreSQL execution.
Independent restore/style/CSharpier/style script/diff check and Release -m
build passed (0 warnings/errors). Parallel offline runs (16 CPUs,
MaxCpuCount=0, MaxParallelThreads=0), both exit 0, TRX passed/failed/skipped:
Application 1303/0/0 (4.07s), Infrastructure 3175/0/0 (191.66s).
Removed scoped forecast-query-count-729 and forecast-query-count-732 evidence after review.
