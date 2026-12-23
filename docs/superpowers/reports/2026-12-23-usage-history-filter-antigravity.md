# ER-USAGE-HISTORY · Implementer Report (Antigravity)

- **Task ID:** `ER-USAGE-HISTORY`
- **Plan:** `docs/superpowers/plans/2026-12-23-usage-history-filter.md`
- **Branch / Base HEAD:** `feat/application` / `c26831f558b0b5c9a985c811317ee52a96def6f5`
- **Host / Concurrency:** `16` logical processors (`[Environment]::ProcessorCount`); `dotnet build -m`; `RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`
- **Targeted Integration Policy:** No production, GET read paths, or DB schema/migrations were touched; no PostgreSQL integration suites were selected or run (`docs/decisions/2026-10-11-targeted-integration-tests.md`).

---

## 1. Summary of Changes (Allowlist Only)

1. **Instance-Local Projection Element Observer (`BrewActualResultWriterTestData.cs`):**
   - Extended `CountingUnitOfWork` with an optional instance-local `Action<object?>? OnObservedElement` hook propagated through `CountingAsyncQueryable<T>` / `ObservingEnumerator<T>` / `ObservingAsyncEnumerator<T>`.
   - Allows observing every projected element materialized by a real `BrewActualResultWriter` query directly during enumeration (before in-memory `activePairs` filtering) with **zero additional queries** and **zero production changes**.
2. **Usage Event Projection Regression & Sensitivity Control (`BrewActualResultWriterInputsTests.cs`):**
   - Added `Usage_event_projection_materializes_only_current_active_revisions_before_in_memory_filtering`:
     - Exercises the real `BrewActualResultWriter.StageAsync` with two current non-void revisions (`U1/opA`, rev 2; `U2/opB`, rev 2) and two historical revisions with swapped operations (`U1/opB`, rev 1; `U2/opA`, rev 1), all with distinct revision IDs, same owner/session, and four matching `BrewEventRow`s with distinct non-empty IDs.
     - Observes `BrewActualResultWriter.UsageEventProjection` items directly from the single `BrewEventRow` query (`MaterializationCounts[typeof(BrewEventRow)] == 1`) before `activePairs` filtering: confirms **exactly 2** event IDs (`evtU1Current.Id`, `evtU2Current.Id`), preserving multiplicity and excluding both historical IDs (`evtU1Old.Id`, `evtU2Old.Id`).
     - Retains writer behavior assertions (`Ibu == 41.52m`, single `CalculationUsageInputRow` for `hop1Current.Revision.Id`) as well as all existing corrupt cross-pair, bad active event, query count, and SQL translation tests.
     - **Sensitivity control (test-only negative control):** runs the same four `BrewEventRow`s and four `BrewUsageRevisionRow`s through real `BrewActualResultWriter.BuildUsageEventsBatchQueryable` passing all four revision IDs, proving it yields **all 4** event IDs (`Count == 4`, containing both current and both historical IDs) vs **2** in the actual writer run.
   - No artificial RED or production mutations were performed (current production is already correct).

### Changed Paths
- `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewActualResultWriterTestData.cs` (modified)
- `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewActualResultWriterInputsTests.cs` (modified)
- `docs/superpowers/reports/2026-12-23-usage-history-filter-antigravity.md` (added)

---

## 2. Verification & Gate Results

| Gate | Command | Exit | Elapsed | Evidence / Counters |
| --- | --- | --- | --- | --- |
| Focused Writer tests | `dotnet test server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj -c Release --filter "FullyQualifiedName~BrewActualResultWriter" --logger trx --results-directory .artifacts/er-usage-460/focused -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0` | `0` | `43.66s` | `outcome=Completed total=35 executed=35 passed=35 failed=0 skipped=0` (`Kanstantsin_DESKTOP-GC5CBVH_2026-12-23_15_35_20_net10.0.trx`) |
| Tool restore | `dotnet tool restore` | `0` | `0.46s` | `.artifacts/er-usage-460/gates/tool-restore.log` |
| Format style | `dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore` | `0` | `32.47s` | `.artifacts/er-usage-460/gates/format-style.log` |
| CSharpier | `dotnet csharpier format .` | `0` | `1.51s` | `.artifacts/er-usage-460/gates/csharpier.log` |
| Style check | `powershell -NoProfile -NonInteractive -File scripts/check-code-style.ps1` | `0` | `39.89s` | `.artifacts/er-usage-460/gates/style-check.log` |
| Diff check | `git diff --check` | `0` | `0.05s` | `.artifacts/er-usage-460/gates/diff-check.log` |
| Final build | `dotnet build server/BrewBotApp.slnx -c Release -m` | `0` | `19.81s` | `.artifacts/er-usage-460/final/build.log` |
| Full Infra tests | `dotnet test server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj -c Release --no-build --logger trx --results-directory .artifacts/er-usage-460/final -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0` | `0` | `158.41s` | `outcome=Completed total=2979 executed=2979 passed=2979 failed=0 skipped=0` (`Kanstantsin_DESKTOP-GC5CBVH_2026-12-23_15_37_17_net10.0.trx`) |

### Control Evidence Summary
- **Actual writer enumeration (before `activePairs`):** `2` `UsageEventProjection` items (`evtU1Current.Id`, `evtU2Current.Id`), `0` historical items, `1` `BrewEventRow` materialization.
- **Negative sensitivity control (`BuildUsageEventsBatchQueryable` with all 4 revision IDs):** `4` `UsageEventProjection` items (`evtU1Current.Id`, `evtU2Current.Id`, `evtU1Old.Id`, `evtU2Old.Id`).

---

## 3. Limitations, Cleanup & Stop Confirmation

- **Limitations:** In-memory LINQ provider execution of `BuildUsageEventsBatchQueryable` complements (and does not replace) existing Npgsql `.ToQueryString()` SQL translation tests; no live PostgreSQL server was queried per plan.
- **Cleanup & Retained Evidence:** All `.artifacts/er-usage-460/{focused,gates,final}` logs and TRX files are retained under ignored `.artifacts/` for Codex acceptance review.
- **Stop Confirmation:** No commits, pushes, or merges were performed. All task commands and writes have stopped before publishing `RESULT`.
