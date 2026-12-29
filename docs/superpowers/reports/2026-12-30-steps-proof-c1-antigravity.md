# P2-STEPS-PROOF-C1 — Antigravity Report

- **Task ID:** `P2-STEPS-PROOF-C1`
- **Plan:** `docs/superpowers/plans/2026-12-30-steps-proof.md` (C1 addendum)
- **Outcome:** `completed`
- **tests_final:** `true`
- **commands_stopped:** `true`

## Changes (test-only, no production or DB changes; previous P2-STEPS-PROOF changes and evidence preserved)

- `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/StepRecalculationTestStore.cs`:
  - Added `StepRecalcFrozenMeasurementExpectation` and `StepRecalcFrozenExpectations`.
  - Added `FreezeSeededExpectations(...)` to freeze the 4 distinct seeded `(Role, MeasurementRevisionId, ExpectCorrection)` tuples and the sole non-empty `UsageRevisionId` **before** calling the repository.
  - Added `AssertDurableCalculationInputs(...)` to assert calculation ownership (`CalculationId == dCalc.Id`) for all measurement and usage inputs, exact `(Role, MeasurementRevisionId)` match, non-empty unique `CorrectionId` linked to a matching `MeasurementCorrectionRow` (`c.MeasurementRevisionId == exp.MeasurementRevisionId`) for every role expecting a correction (or `null` when not expected), exact `MeasurementCorrections` set/count with no unlinked/missing/duplicate/extra corrections, and exact sole `UsageRevisionId`.
- `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewSessionStepsAutoRecalculationTests.cs`:
  - Froze seeded expectations before `repo.CompleteStepAsync(...)`, replaced post-call mutable expectation computation and `Where(i => i.CorrectionId is not null)` loop with `StepRecalculationTestStore.AssertDurableCalculationInputs(durable, dCalc.Id, frozenExpectations)`.
  - Added negative control asserting `AssertDurableCalculationInputs` fails when a required `CorrectionId` link is dropped to `null` while all other inputs remain intact.
- `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewSessionPostBrewAutoRecalculationTests.cs`:
  - Froze seeded expectations before `repo.TransitionStageAsync(...)`, replaced post-call mutable expectation computation and `Where(i => i.CorrectionId is not null)` loop with `StepRecalculationTestStore.AssertDurableCalculationInputs(durable, dCalc.Id, frozenExpectations)`.
  - Added negative control asserting `AssertDurableCalculationInputs` fails when a required `CorrectionId` link is dropped to `null` while all other inputs remain intact.

## Verification & Evidence

- **Machine:** 16 logical CPUs; xUnit `RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`.
- **Focused GREEN:** `dotnet test server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj -c Release -f net10.0 --filter "FullyQualifiedName~BrewSessionStepsAutoRecalculationTests|FullyQualifiedName~BrewSessionPostBrewAutoRecalculationTests"` -> exit `0` (27/27 passed, 25.7s). Artifacts: `.artifacts/p2stepsc1/focused/focused.{log,exit,trx}`.
- **Final Style:** `dotnet csharpier check` (4 touched C# files) -> exit `0` (1.6s). Artifacts: `.artifacts/p2stepsc1/final/style.{log,exit}`.
- **Final Build:** `dotnet build server/BrewBotApp.slnx -c Release -m` -> exit `0` (0 warnings, 0 errors, 4.9s). Artifacts: `.artifacts/p2stepsc1/final/build.{log,exit}`.
- **Final Offline Infrastructure.Tests:** `dotnet test server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj -c Release -f net10.0 --no-build --no-restore --logger "trx;..." -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0` -> exit `0` (3751/3751 passed, 0 failed, 0 skipped, 62.0s). Artifacts: `.artifacts/p2stepsc1/final/infra.{log,exit,trx}`.

## Status & Boundaries

- No production code modified, no live DB accessed, no staging or commit performed.
- All task writes and commands have stopped prior to publishing `RESULT`.
