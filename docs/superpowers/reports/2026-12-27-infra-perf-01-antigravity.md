# INFRA-PERF-01 — Antigravity Report

- **Task:** `INFRA-PERF-01` (`sequence: 811 -> 812 -> 813`), branch `feat/application` (base `c5b291f96fe1330dd5f778d6c7fbf85b9ccc1875`)
- **Outcome:** `completed` | `tests_final: true` | `commands_stopped: true` | **Stop after this one task (no next task authorized)**
- **Environment:** SDK `10.0.401`, `CPU_COUNT=16`, `CONFIG=Release`, `RunConfiguration.MaxCpuCount=0`, `xUnit.MaxParallelThreads=0`, isolated sequential timing runs (no competing builds/tests)
- **Changed files (allowlist only):**
  - `server/tests/BrewBotApp.TestSupport/ManifestGenerationCommand.cs` (new)
  - `server/tests/BrewBotApp.TestSupport/Program.cs`
  - `server/tests/BrewBotApp.Infrastructure.Tests/Postgres/ReadFixtureSourceDriftTests.cs`
  - `docs/superpowers/reports/2026-12-27-infra-perf-01-antigravity.md`

## Isolated Before vs After Wall-Clock Comparison

| Набор | До, с | После, с | До/после | Кейсы до/после | Ошибки/пропуски |
| --- | ---: | ---: | ---: | --- | --- |
| Infrastructure.Tests | 209.295 | 155.649 | 1.34× | 3243 / 3245 | 0 / 0 |
| ReadFixtureSourceDriftTests | 171.136 | 117.314 | 1.46× | 133 / 135 | 0 / 0 |
| Остальные | 64.719 | 68.009 | 0.95× | 3110 / 3110 | 0 / 0 |

- **Multiset verification:** `baseline` (`3243 == 133 + 3110`, diff `0`), `after` (`3245 == 135 + 3110`, diff `0`).
- **Baseline vs After case diff:** `0` removed/renamed cases; `+2` added `[Fact]`s: `Generate_manifest_cli_smoke_refuses_protected_target_and_preserves_marker` (real CLI rejection smoke) and `In_process_manifest_generator_preserves_command_forms_relative_paths_encoding_and_argument_errors`.
- **Target 4 theory families (94 rows, full TRX duration sum):** `55.943s` (`28.9%` of `ReadFixtureSourceDriftTests`) → `0.219s` (`0.18%`, `max=0.004s`), eliminating `94` `bin` copies and `94` child `dotnet` spawns (`+1` real CLI smoke added ⇒ net `-93` `SourceMirror`/`bin` copies: `133 → 40`; net `-93` child `dotnet generate-manifest`: `155 → 62`; nested `dotnet test` unchanged at `16`).

## Baseline Profile (Full TRX, `sum=787.785s`, wall `209.295s`)

- **Top-15 classes (count | sum | max):** `ReadFixtureSourceDriftTests` (133 | 193.536s | 9.095s), `ActualResultGetSelectionTests` (52 | 41.778s | 3.284s), `SessionAnalysisGetMaintenanceTests` (35 | 32.408s | 2.173s), `InventoryHistoryRecoveryTests` (45 | 27.627s | 1.512s), `BrewMeasurementRecoveryTests` (45 | 27.338s | 1.451s), `QueryFaultObservationTests` (15 | 26.651s | 17.379s), `BrewSessionUsageAutoRecalculationTests` (56 | 22.858s | 2.091s), `BrewSessionDetailRecoveryTests` (37 | 20.482s | 1.19s), `BrewPlanFixtureReaderGateTests` (9 | 20.066s | 20.021s), `BrewPlanFixtureRecoveryStoreTests` (25 | 17.704s | 1.363s), `EfSourceSchemaContractTests` (3 | 17.631s | 8.868s), `InventoryHistoryTransitionTests` (77 | 13.579s | 0.843s), `BrewMeasurementTransitionTests` (103 | 13.272s | 0.76s), `BrewMeasurementWriteAutoRecalculationTests` (5 | 12.042s | 8.92s), `BrewMeasurementWritePreBoilGravityTests` (5 | 11.401s | 9.304s).
- **Top-5 individual cases:** `BrewPlanFixtureReaderGateTests.Primary_cleanup_deadline_...` (20.021s), `QueryFaultObservationTests.Di_scopes_receive_independent_fault_state_...` (17.379s), `ActualResultFixtureProjectionTests.Explicit_projection_...(usage-inputs)` (9.855s), `BrewMeasurementWritePreBoilGravityTests.ChangeSelectionAsync_and_ReviseAsync_...` (9.304s), `BrewSessionUsageSaveConflictTests.Mapped_save_conflicts_...(void)` (9.19s). Full Top-15 saved in `.artifacts/infra-perf-01/baseline/profile.txt`.

## Preserved Checks & Architecture

- Extracted `ManifestGenerationCommand` (`IsGenerateManifestInvocation`, `Execute`, `ExecuteCore`) in `BrewBotApp.TestSupport` and delegated `Program.cs` to it without altering CLI exit codes (`0`/`1`), both command forms (`generate-manifest` / `--generate-manifest`), error order/messages, CRLF UTF-8 no-BOM encoding for `ActualResults`/`SessionAnalysis`, or global `Console`/`CWD`/env.
- Migrated all 94 rows of the 4 path-validation theories to `ManifestGenerationCommand.Execute(..., workDir.Directory)` with `IsolatedWorkingDirectory` (unique owned directory, no `bin`/source copy, reparse-point-guarded cleanup), preserving relative/absolute paths, casing, Windows trailing-dot/space aliases, platform branch, marker immutability, and asserting zero side-effect files.
- Preserved 2 real CLI `dotnet BrewBotApp.TestSupport.dll generate-manifest` smokes (`Baseline_generator_preserves_legacy_explicit_output_path` for allowed write + `Generate_manifest_cli_smoke_refuses_protected_target_and_preserves_marker` for refusal/marker preservation), plus all 30 drift cases and 8 fresh/stale loader cases unchanged.

## Verification & Retained Evidence

- **Final gates (`gates-2`):** `./scripts/run-task-gates.ps1 -OutDir .artifacts/infra-perf-01/gates-2 -Phase final -Format -FocusedFilter 'FullyQualifiedName~ReadFixtureSourceDriftTests'` (prior `gates` failed 95 in-process assertions due to unnormalized `/` vs `\` in `IsolatedWorkingDirectory`, fixed before `gates-2`).
  - Style & build: `tool-restore` exit `0` (`0.37s`), `dotnet-format` exit `0` (`36.41s`), `csharpier` exit `0` (`1.54s`), `check-style` exit `0` (`44.52s`), `diff-check` exit `0` (`0.06s`), `git-status` exit `0` (`0.06s`), `build` exit `0` (`14.68s`, `0` warnings, `0` errors).
  - `focused` (`ReadFixtureSourceDriftTests`): `Passed` | `135/0/0` (executed `135`) | `118.23s` | exit `0`
  - `app` (`BrewBotApp.Application.Tests`): `Passed` | `1304/0/0` (executed `1304`) | `4.79s` | exit `0`
  - `infra` (`BrewBotApp.Infrastructure.Tests`): `Passed` | `3245/0/0` (executed `3245`) | `150.46s` | exit `0` (concurrent wall `152.58s`)
- **Retained paths:** `.artifacts/infra-perf-01/baseline/` (`env.txt`, `profile.txt`, `*.log`, `*.exit`, `*.elapsed`, `baseline.trx`, `drift.trx`, `rest.trx`), `.artifacts/infra-perf-01/gates-2/` (`summary.json`, `env.txt`, `git-status.txt`, logs/TRX), `.artifacts/infra-perf-01/after/` (`env.txt`, `profile.txt`, `*.log`, `*.exit`, `*.elapsed`, `after.trx`, `drift.trx`, `rest.trx`).
- **Residual bottlenecks (next slices, out of scope here):** Remaining `ReadFixtureSourceDriftTests` (`117.3s` wall, `122.6s` sum: `30` drift cases × `SourceMirror` + 2 `dotnet` spawns and `8` loader cases × `SourceMirror` + 2 nested `dotnet test` spawns), followed by `ActualResultGetSelectionTests` (`41.8s`), `BrewSessionUsageAutoRecalculationTests` (`31.9s`), `SessionAnalysisGetMaintenanceTests` (`28.1s`), and 20s timeout/deadline cases (`BrewPlanFixtureReaderGateTests`, `QueryFaultObservationTests`).
- **Cleanup & stop:** Only allowlisted files + report edited; no commits, index changes, DB/integration runs, or edits after `gates-2` (`tests_final=true`). All task writes and commands have stopped.

## Codex acceptance (2026-12-28)

Reviewed the command extraction, marker assertions and retained CLI paths. Compared TRX test-name
multisets: no original Infrastructure case lost in either final run; all 3,245 passed in each.
Verified final exits and focused/Application counters above without rerunning the suite.
Artifact paths above describe evidence at handoff; the owned temporary directory was removed
after verification. No further optimization assigned.
