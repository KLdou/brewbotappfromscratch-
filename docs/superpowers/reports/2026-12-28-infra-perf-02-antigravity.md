# INFRA-PERF-02 — Antigravity Report

- **Task:** `INFRA-PERF-02` (`sequence: 816 -> 817 -> 818`), branch `feat/application` (base `ed26ada`)
- **Outcome:** `completed` | `tests_final: true` | `commands_stopped: true` | **Stopped after this task per assignment**
- **Environment:** SDK `10.0.401`, `CPU_COUNT=16`, `CONFIG=Release`, `RunConfiguration.MaxCpuCount=0`, `xUnit.MaxParallelThreads=0`
- **Changed files (allowlist only; preexisting local edit in `docs/agent-rules/verification.md` preserved untouched):**
  - `server/tests/BrewBotApp.Infrastructure.Tests/Postgres/ReadFixtureSourceDriftTests.cs`
  - `server/tests/BrewBotApp.Infrastructure.Tests/Postgres/BrewPlanFixtureReaderGateTests.cs`
  - `server/tests/BrewBotApp.Infrastructure.Tests/Postgres/ActualResultGetSelectionTests.cs`
  - `server/tests/BrewBotApp.Infrastructure.Tests/Postgres/ActualResultGetRecoveryTests.cs`
  - `server/tests/BrewBotApp.Infrastructure.Tests/Postgres/SessionAnalysisGetMaintenanceTests.cs`
  - `server/tests/BrewBotApp.TestSupport/Program.cs`
  - `server/tests/BrewBotApp.TestSupport/Postgres/Reads/BrewPlanFixtureReaderGate.cs`
  - `server/tests/BrewBotApp.TestSupport/Postgres/Reads/ActualResultGetSnapshot.cs`
  - `docs/superpowers/reports/2026-12-28-infra-perf-02-antigravity.md`

## Isolated Before vs After Comparison (Release, `--no-build`, no competing runs)

| Набор | До (`ed26ada`), с | После (`full-1` / `full-2`), с | До/после | Кейсы до/после | Ошибки/пропуски |
| --- | ---: | ---: | ---: | --- | --- |
| Infrastructure.Tests (run 1) | 157.952 | **53.029** | **2.98×** | 3245 / 3245 | 0 / 0 |
| Infrastructure.Tests (run 2) | 157.952 | **56.923** | **2.77×** | 3245 / 3245 | 0 / 0 |
| Drift + Loader + Path (`drift`) | 117.314 | **10.881** | **10.78×** | 135 / 135 | 0 / 0 |
| Остальные (`rest`) | 68.009 | **42.983** | **1.58×** | 3110 / 3110 | 0 / 0 |

- **Multiset verification:** `full-1` vs `full-2` diff `0`; `full-1` vs `drift + rest` union diff `0`; normalized method+parameter multiset vs `baseline` (`ed26ada`) diff `0` (`3245 == 3245`). The only 38 class-prefix renames are the 30 drift cases and 8 profile-loader cases moved out of `ReadFixtureSourceDriftTests` into 11 dedicated parallel xUnit classes in the same file (`BrewPlanSourceDriftTests`, `BrewPlanResourcesSourceDriftTests`, `BrewSessionDetailSourceDriftTests`, `BrewMeasurementSourceDriftTests`, `InventoryHistorySourceDriftTests`, `ActualResultsSourceDriftTests`, `SessionAnalysisSourceDriftTests`, `MeasurementProfileLoaderDriftTests`, `InventoryHistoryProfileLoaderDriftTests`, `ActualResultsProfileLoaderDriftTests`, `SessionAnalysisProfileLoaderDriftTests`).

## Optimizations Implemented (zero hashed files touched, zero coverage weakened)

1. **`ReadFixtureSourceDriftTests.cs` + `Program.cs` (`117.314s → 10.881s`):**
   - Replaced `File.Copy` of `AppContext.BaseDirectory` (`bin/`) in `SourceMirror` with NTFS hard links (`CreateHardLinkW` on Windows, automatic `File.Copy` fallback; non-reparse-point, keeping `ReparsePoint` cleanup guard intact).
   - Replaced 16 nested `dotnet test` (`vstest.console` + 3,245-test discovery) launches and 30 cold-start drift `dotnet` launches with 11 parallel `IClassFixture<SourceMirrorFixture>` classes using a warm `drift-worker` subcommand in `BrewBotApp.TestSupport/Program.cs` (`generate` via `ManifestGenerationCommand.Execute`, `verify` via real `ReadFixtureProfiles.Resolve(profileId).LoadExpectedManifest()`, restoring exact original source bytes in `finally`). Total mirrors reduced `40 → 13`, child `dotnet` processes `62 → 13`, nested `dotnet test` `16 → 0`. Both real end-to-end CLI smokes (`Baseline_generator_preserves_legacy_explicit_output_path` and `Generate_manifest_cli_smoke_refuses_protected_target_and_preserves_marker`) and all 94 in-process path tests remain intact.
2. **`BrewPlanFixtureReaderGate.cs` + `BrewPlanFixtureReaderGateTests.cs` (`20.044s → <0.05s`):**
   - Added optional `TimeProvider? timeProvider = null` (default `TimeProvider.System`) to `BrewPlanFixtureReaderGate.RunAsync`, keeping both exact `TimeSpan.FromSeconds(20)` protective deadlines unchanged. Updated `Primary_cleanup_deadline_leaves_a_fresh_bounded_attempt_for_fallback` to drive `ManualDeadlineTimeProvider` and assert non-cancellation at `19.999s` and fallback activation at exact `20.000s`.
3. **Manifest verification & test fixture seeding (`ActualResultGetSnapshot.cs`, `ActualResultGetSelectionTests.cs`, `ActualResultGetRecoveryTests.cs`, `SessionAnalysisGetMaintenanceTests.cs`):**
   - Removed the redundant second `ReadFixtureProfiles.GenerateExpectedManifest(profileId)` call in `ActualResultGetSnapshot.LoadAndVerifyManifest` (`LoadExpectedManifest()` already generates and checks freshness).
   - Cached immutable seed manifests via `static readonly Lazy<ReadDatabaseManifest>` in the 3 test classes' fixture setup (production SUT verification remains uncached).

## Verification & Retained Evidence

- **Final gates (`gates-3`):** `./scripts/run-task-gates.ps1 -OutDir .artifacts/infra-perf-02/gates-3 -Phase final -Format -FocusedFilter 'FullyQualifiedName~SourceDriftTests|FullyQualifiedName~ProfileLoaderDriftTests|FullyQualifiedName~BrewPlanFixtureReaderGateTests|FullyQualifiedName~ActualResultGetSelectionTests|FullyQualifiedName~SessionAnalysisGetMaintenanceTests|FullyQualifiedName~ActualResultGetRecoveryTests'`
  - Style & build: `tool-restore` exit `0` (`0.4s`), `dotnet-format` exit `0` (`34.62s`), `csharpier` exit `0` (`1.55s`), `check-style` exit `0` (`43.25s`), `diff-check` exit `0` (`0.18s`), `git-status` exit `0` (`0.07s`), `build` exit `0` (`23.2s`, `0` warnings, `0` errors).
  - `focused`: `Passed` | `254/0/0` (`23.32s`, exit `0`)
  - `app` (`BrewBotApp.Application.Tests`): `Passed` | `1304/0/0` (`4.03s`, exit `0`)
  - `infra` (`BrewBotApp.Infrastructure.Tests`): `Passed` | `3245/0/0` (`55.09s`, exit `0`; concurrent wall `57.17s`)
- **Isolated post-gates runs (`.artifacts/infra-perf-02/after/`):** `full-1` `53.029s` (`3245/0/0`, exit `0`), `full-2` `56.923s` (`3245/0/0`, exit `0`), `drift` `10.881s` (`135/0/0`, exit `0`), `rest` `42.983s` (`3110/0/0`, exit `0`).
- **Retained evidence:** `.artifacts/infra-perf-02/baseline/`, `.artifacts/infra-perf-02/gates-3/`, `.artifacts/infra-perf-02/after/` (plus intermediate `gates/`, `gates-2/`, `isolated/`).
- **Residual bottlenecks (full-1 TRX sum `576.3s`):** `BrewMeasurementRecoveryTests` (`38.9s`), `BrewSessionDetailRecoveryTests` (`32.5s`), `InventoryHistoryRecoveryTests` (`32.4s`), `ActualResultGetSelectionTests` (`27.9s`), `BrewSessionUsageAutoRecalculationTests` (`19.9s`), `BrewPlanFixtureRecoveryStoreTests` (`18.9s`) — primarily `Flush(true)` fsyncs in `BrewPlanFixtureRecoveryStore` and EF model builds.
- **Cleanup & stop:** No commits, staging, DB/integration runs, or edits after `gates-3` (`tests_final=true`). All task writes and commands have stopped.

## Codex acceptance (2026-12-28)

Reviewed mirror isolation, worker protocol, timeout and manifest checks. Verified final
step exits, TRX and elapsed files. Both isolated runs (53.029 s and 56.923 s) met the target.
All 3,245 original cases matched both runs and final Infrastructure gates after normalizing
the 38 drift class moves. No tests rerun. Temporary evidence paths above describe handoff
state; the task-owned infra-perf-02 directory was removed after verification.
