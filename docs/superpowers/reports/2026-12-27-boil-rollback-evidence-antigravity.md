# P2-BOIL-ROLLBACK-EVIDENCE — Antigravity Report

- Task: `P2-BOIL-ROLLBACK-EVIDENCE` (sequence `777 -> 778`, baseline `4950dca`, branch `feat/application`)
- Mode: Paired file mode (`tests_final: true`), test-only extension; no production, DB, integration, settings, Git index, or commit changes.
- Rules checked: `AGENTS.md`, `GEMINI.md`, `docs/agent-file-protocol.md`, `docs/agent-rules/verification.md` (zero diff from `7e2dead` verified).

## Files changed (exact allowlist)
- `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewSessionBoilStepTestSession.cs` (`+2/-0`): added optional `OnFlush` callback invoked in `FlushAsync` before checking `FlushFailure`. Existing `DurableState`, `RecordInitialDurableState`, and durable snapshot APIs preserved unchanged.
- `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewSessionBoilStepRollbackProbe.cs` (new): fresh independent scalar value-snapshot reader over live session lists (`Sessions`, `Operations`, `Audits`, `Events`, `Calculations`, `CalculationMeasurementInputs`, `CalculationUsageInputs`, `MeasurementCorrections`, `Selections`) with no references to `committedSnapshot`, mutable rows, `byte[]`/`string[]`, or `JsonDocument`; copies raw `Details`/`Metadata` JSON strings, hex callback digests, and `MissingInputCodes` arrays; adds `AssertEqual` (element-by-element array comparison) and `SeedMatchingCalculationInputs` (nonempty `OG`, `FG`, `PreBoilGravity`, `PostBoilVolume` measurements/revisions/selections + `Cascade` hop usage/revision).
- `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewSessionBoilStepIntegrityTests.cs` (`+206/-61`): replaced cached `DurableState` oracle on rollback and success paths with `BrewSessionBoilStepRollbackProbe.Capture`/`AssertEqual`; kept existing test method name for flush-2 fault + success control + commit-unknown semantics (unchanged) and added `ChangeBoilStepAsync_final_pointer_flush_failure_restores_previous_rows_and_pointer` for flush-3 pointer fault. Both failures capture staged state before throwing and assert outside callbacks: exact exception identity (`Assert.Same`), new op/event/audit/calc IDs and links, audit JSON fields, exact nonempty measurement roles/revisions and hop usage revision, pointer state (`CalcId` on flush 2, `newCalc.Id` on flush 3), full post-rollback equality across all 9 live tables, and `CommitCount=0`/`RollbackCount=1`. Success control asserts `FlushCount=4` (1: domain flush, 2: calc/inputs flush, 3: pointer flush, 4: `EfUnitOfWork.CommitCoreAsync` pre-commit `SaveCoreAsync`), `CommitCount=1`, `RollbackCount=0`, pointer matching new calculation, version `5`, and exact nonempty inputs/side effects.
- `docs/superpowers/reports/2026-12-27-boil-rollback-evidence-antigravity.md` (this report).

## Verification (logical CPUs: `16`, concurrency: `MaxCpuCount=0 xUnit.MaxParallelThreads=0`)
- Initial run (retained in `.artifacts/boil-rollback-evidence-777/final/`): `style` exit `0` (`81.71s`), `build` exit `0` (`14.61s`, `0W/0E`), `focused` exit `1` (`9.85s`, `38/1/0`): only `tx-ok-control` expected `FlushCount=3` vs actual `4` (due to `EfUnitOfWork.CommitCoreAsync` line 404 calling `SaveCoreAsync` before `session.CommitAsync`). Fixed assertion to `4` with inline comment and re-ran all final gates.
- Final run (`.artifacts/boil-rollback-evidence-777/final-v2/`):
  - Style/format (`tool restore`, `dotnet format style --diagnostics IDE0011 IDE0009 IDE1006`, `dotnet csharpier format .`, `./scripts/check-code-style.ps1`, `git diff --check`, `git status --short`): exit `0`, `77.35s`, `style.log` / `style.exit`.
  - Build (`dotnet build server/BrewBotApp.slnx -c Release -m`): exit `0`, `6.1s`, `0 Warning(s) | 0 Error(s)`, `build.log` / `build.exit`.
  - Focused (`Infrastructure.Tests`, `--filter "FullyQualifiedName~BrewSessionBoilStep"`): exit `0`, `8.69s`, `total=39 executed=39 passed=39 failed=0 error=0 notExecuted=0`, `focused.log` / `focused.exit` / `trx-focused/Kanstantsin_DESKTOP-GC5CBVH_2026-12-27_22_02_57_net10.0.trx`.
  - Concurrent `Application.Tests`: exit `0`, `4.23s`, `total=1303 executed=1303 passed=1303 failed=0 error=0 notExecuted=0`, `app.log` / `app.exit` / `trx-app/Kanstantsin_DESKTOP-GC5CBVH_2026-12-27_22_03_08_net10.0.trx`.
  - Concurrent `Infrastructure.Tests`: exit `0`, `205.6s`, `total=3225 executed=3225 passed=3225 failed=0 error=0 notExecuted=0`, `infra.log` / `infra.exit` / `trx-infra/Kanstantsin_DESKTOP-GC5CBVH_2026-12-27_22_03_09_net10.0.trx`.
  - Concurrent wall time: `207.66s` (`concurrent.wall`, via `Start-Job` with explicit `$LASTEXITCODE` files).

## Notes, cleanup & handoff
- `tests_final`: `true` (all final assigned checks passed with explicit exit `0` on unchanged final inputs).
- No production defects found; no artificial RED performed per plan.
- Limitations / unselected checks: offline fake-session tests only; PostgreSQL/integration suites not selected.
- Evidence retained under `.artifacts/boil-rollback-evidence-777/` (`final/` and `final-v2/` logs, `.exit`, `.elapsed`, `concurrent.wall`, and TRX files) through review; no pre-existing untracked files touched.
- Confirmation: all task writes and commands have stopped.

## Codex acceptance 780
Reviewed fresh projections over live fake tables, cloned values, fault identity, exact audit and links, nonempty seeded revisions and pointer at flush 2 vs 3. Confirmed fourth save in EfUnitOfWork.CommitCoreAsync. Verified Gemini tests_final=true final-v2 runner/build exits 0, focused 39/0/0, App 1303/0/0 and Infra 3225/0/0. Offline fake only; no Codex rerun.
Removed scoped boil-rollback-evidence-777 evidence after review.
