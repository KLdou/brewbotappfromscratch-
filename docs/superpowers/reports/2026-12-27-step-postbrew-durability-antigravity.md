# P2-STEP-POSTBREW-DURABILITY — Antigravity Report

- **Task:** `P2-STEP-POSTBREW-DURABILITY` (9b865c6daab3 P2 #2 — step completion & stage transition rollback durability)
- **Session / Branch / Base:** `cc8ffed1-c995-4960-a96a-1085f478f736` / `feat/application` / `6441851`
- **Mailbox:** Claimed `649 -> 650` (`RUNNING`); publishing `650 -> 651` (`RESULT`).
- **Environment:** Windows (16 logical CPUs), .NET SDK `10.0.401`, Release, `RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`.

## Changed Files (Allowlisted)
- `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/StepRecalculationTestStore.cs` — new compact shared test helper: scalar snapshot records (`StepRecalcSnapshot` covering `Sessions`, `Steps`, `Operations`, `Audits`, `Events`, `Calculations`, `CalculationMeasurementInputs`, `CalculationUsageInputs`, `EquipmentUses`; arrays are fresh scalar copies, not immutable collections, with no mutable row or disposed JSON references), `StepRecalculationTestStore` (`Begin` captures durable baseline if null and clears tentative, `Flush` captures tentative only, `Commit` publishes `TentativeSnapshot` only if present without recapturing CLR rows and clears tentative, `Rollback` discards tentative without touching durable, `ReadDurable` reads durable independently), `AssertSnapshotsEqual`, and `StepRecalculationSpyWriter`.
- `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewSessionStepsAutoRecalculationTests.cs` — wired `StepRecalculationTestStore` into `StepsAutoRecalcTestSession` (`Begin`/`Flush`/`Commit`/`Rollback`), removed unused `FailingWriter`, and upgraded `StageAsync_failure_on_selected_boil_step_rolls_back_cleanly_without_commit` to share the repository's exact `EfUnitOfWork`, `BrewBotDbContext`, and `BrewActualResultAutoRecalculator`: checks `spy.CallCount == 1`, single domain flush before writer entry, no post-failure flush, zero commits, one rollback, `TentativeSnapshot` cleared, actual tentative step completion/times + session v5 + op/audit/event at writer entry, full durable baseline equality after rollback, and durable success control with real writer (`ActualResult` + `CurrentCalculationId` + measurement/usage input links). All existing fixtures, identity-resolution mode, replay, fault injection, and conflict tests preserved.
- `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewSessionPostBrewAutoRecalculationTests.cs` — same shared store integration into `PostBrewAutoRecalcTestSession` (incl. `EquipmentUses`), removed unused `FailingWriter`, and upgraded `StageAsync_failure_inside_TransitionStageAsync_rolls_back_cleanly_without_commit` checking `Fermenting` transition + boil step completion + op/audit/event in tentative snapshot, durable baseline equality after rollback, and durable success control with real writer.

## Verification
- **RED check on unsplit fakes** (before wiring `StepRecalculationTestStore`; logs/TRX under `.artifacts/step-postbrew-durability-649/red/`):
  - Both `StageAsync_failure_on_selected_boil_step_rolls_back_cleanly_without_commit` and `StageAsync_failure_inside_TransitionStageAsync_rolls_back_cleanly_without_commit` failed `Assert.Empty(session.Operations)` (`0/2`, exit `1`), showing unsplit fake lists leaked tentative `DomainOperationRow` after rollback.
- **Focused run** (logs/TRX under `.artifacts/step-postbrew-durability-649/focused/`):
  - `dotnet build server/BrewBotApp.slnx -c Release -m` — pass, 0 warnings/errors, `20.75s`, exit `0`.
  - Filtered Application (`BrewSessionStepsAutoRecalculationTests|BrewSessionPostBrewAutoRecalculationTests`) — pass, `0/0`, `1.44s`, exit `0`.
  - Filtered Infrastructure (`BrewSessionStepsAutoRecalculationTests|BrewSessionPostBrewAutoRecalculationTests`) — pass, `19/19` (`0` failed, `0` skipped), `8.13s`, exit `0`.
- **Final Gates** (logs/TRX under `.artifacts/step-postbrew-durability-649/final/`, CPU=`16`, concurrent test runs):
  - `dotnet tool restore` + `dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore` + `dotnet csharpier format .` + `./scripts/check-code-style.ps1` — pass (`1701` files checked), `75.39s`, exit `0`.
  - `git diff --check` — pass, exit `0`.
  - `dotnet build server/BrewBotApp.slnx -c Release -m` — pass, 0 warnings/errors, `8.82s`, exit `0`.
  - Application unit tests (`--no-build -c Release`) — pass, `1269/1269` (`0` failed, `0` skipped), `2.19s`, exit `0`.
  - Infrastructure unit tests (`--no-build -c Release`) — pass, `3165/3165` (`0` failed, `0` skipped), `190.27s`, exit `0`.

## Notes, Scope & Cleanup
- Unselected checks: GET / Postgres / RoundTrip integration tests were intentionally skipped per offline test-only plan; no production, SQL, DB, or integration files touched; no commits created.
- Limitation: verified offline with shared scalar snapshot store (`StepRecalculationTestStore`) emulating flush/commit/rollback boundaries; this does not claim EF-generated version increments or physical Postgres MVCC/WAL transaction coverage.
- Retained evidence: `.artifacts/step-postbrew-durability-649/`.
- All task writes and commands have stopped.

## Codex acceptance 652
Both expected RED failures verified. Focused Infrastructure: 19 passed;
Application filter matched no tests (not coverage). Reviewed store, both
rejection paths and positive controls. Only last flush published on commit.
Independent gates (16 logical CPUs) restore, style (34.30s), format (1.46s),
script, diff and Release -m (2.86s, zero warnings/errors) exit 0.
Concurrent --no-build TRX MaxCpuCount=0 xUnit.MaxParallelThreads=0:
Application 1269/0/0 (4.02s), Infrastructure 3165/0/0 (198.85s), exits 0.
Offline test-only scope; no DB or integration runs.
Removed scoped step-postbrew-durability-649 and step-postbrew-durability-652 evidence after review.
