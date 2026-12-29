# P2-SIBLING-52 — Explicit Current-Plan Donor Selection (#52.2)

- **Task:** `P2-SIBLING-52` on `feat/application` (base `6eba777`).
- **Scope:** Explicit current-plan sibling/own-residual donor selection for `Record` and `Correct` with exact preview confirmation, request/preview hash versioning, tests, and docs. No association, schema, SQL, or DB changes; no commits/staging.
- **`tests_final`:** `true` (all final Release gates ran and passed on unchanged final inputs).

## Changed Files (20 + report)

- **Application:** `BrewSessionUsageProjection.cs`, `BrewSessionUsageCommands.cs`, `BrewSessionUsageRecordRequestHash.cs`, `BrewSessionUsageCorrectionRequestHash.cs`, `RecordBrewIngredientUsageCommand.cs`, `CorrectBrewIngredientUsageCommand.cs`, `PreparedRecordBrewIngredientUsage.cs`, `PreparedCorrectBrewIngredientUsage.cs`, `BrewUsageReservationPreview.cs`.
- **Infrastructure:** `BrewSessionUsageWriteRepository.cs`, `BrewSessionUsageWriteRepository.Corrections.cs`, `BrewSessionUsageWriteRepository.Projection.cs`, `BrewSessionUsageWriteRepository.Preview.cs`, `BrewSessionUsageWriteRepository.Confirmation.cs`.
- **Tests:** `BrewSessionUsageProjectionTests.cs`, `BrewSessionUsageCommandsTests.cs`, `BrewSessionUsageRecordImpactTests.cs`, `BrewSessionUsageCorrectionImpactTests.cs`.
- **Docs:** `docs/agent-tools/sessions/usage-and-analysis.md`, `docs/decisions/2026-12-23-phase2-usage-and-reminders.md` (removed pending label for `#2`), `docs/superpowers/reports/2026-12-29-sibling-52-antigravity.md`.

## Summary of Behavior Implemented

- Added `ScopedSiblingLineChoice(PoolKey, PlanIngredientId)` and `SiblingDonorCandidate(PlanIngredientId, ReservationId, AvailableReservedAmount, IsOwnLine)` while keeping `ScopedPlanChoice` separate.
- In `BrewSessionUsageProjection.ApplyScopeCuts`, after other-plan cuts, current-plan pool shortages with `>1` eligible lines (including own-line residuals labeled `IsOwnLine = true`, preserving distinct `RequiresOwnReservationConfirmation`) and `remainingShortage < totalAvailable` return `NeedsTargetPlanClarification` (`IsSiblingPool = true`, empty `CandidatePlanIds`, sorted `CandidateSiblingLines`, preserved `ResolvedChoicePrefix` and `ResolvedSiblingChoicePrefix`). Single-donor and all-donors-exhausted cases remain unambiguous.
- Duplicate, foreign, stale/exhausted, wrong-pool, bad-unit, excess, out-of-order, and `AssumedAvailable` sibling choices are rejected with `InvalidRequest("ExplicitSiblingLineChoices")`. Legacy `TargetAffectedPlanId` is never fed into sibling line selection and preserves sibling clarification across legacy retry.
- Versioned hashes only when `ExplicitSiblingLineChoices` is non-empty (`Record:v5`, `Correct:v4`, `Intent:v2`, `preview:v3`); null/empty preserves all historical hashes and replay compatibility.

## Verification Evidence

Environment: `CPU_COUNT=16`, `CONFIG=Release`, `RunConfiguration.MaxCpuCount=0`, `xUnit.MaxParallelThreads=0`, `PS 5.1`.

- **RED (`red2`):** `./scripts/run-task-gates.ps1 -OutDir .artifacts/sibling52/red2 -Phase baseline -SkipFull -FocusedProject both -FocusedFilter 'FullyQualifiedName~BrewSessionUsage'` — build `0 warnings / 0 errors` (`21.59s`, exit `0`); `focused-app` `28/31 passed, 3 failed, 0 skipped` (`4.63s`, exit `1`, behavioral RED on new tests).
- **Formatting:** `dotnet csharpier check` on all modified C# files — exit `0`.
- **Final (`final4`):** `./scripts/run-task-gates.ps1 -OutDir .artifacts/sibling52/final4 -Phase final -FocusedProject both -FocusedFilter 'FullyQualifiedName~BrewSessionUsage'` — `ALL_PASSED=True`, exit `0`:
  - `diff-check`: passed, `0.12s`, exit `0`
  - `build` (Release `-m`): `0 warnings / 0 errors`, `20.35s`, exit `0`
  - `focused-app`: passed `31/31` (`0` failed, `0` skipped), `2.63s`, exit `0`, TRX `.artifacts/sibling52/final4/trx-focused-app/focused-app.trx`
  - `focused-infra`: passed `158/158` (`0` failed, `0` skipped), `22.88s`, exit `0`, TRX `.artifacts/sibling52/final4/trx-focused-infra/focused-infra.trx`
  - `app` (`Application.Tests`): passed `1353/1353` (`0` failed, `0` skipped), `4.11s`, exit `0`, TRX `.artifacts/sibling52/final4/trx-app/app.trx`
  - `infra` (`Infrastructure.Tests`): passed `3598/3598` (`0` failed, `0` skipped), `58.65s`, exit `0`, TRX `.artifacts/sibling52/final4/trx-infra/infra.trx`
  - Concurrent full wall: `60.82s`; summary `.artifacts/sibling52/final4/summary.json`.

## Cleanup, Limitations & Stop Confirmation

- **Cleanup:** No temp files or DB resources created; ignored evidence retained under `.artifacts/sibling52/{red,red2,green1,final,final2,final3,final4}`.
- **Limitations / Pending:** No SQL/read-path changes; persistent GET DB and mutating PostgreSQL suites not run (not required per plan/targeted policy).
- **Stop confirmation:** All task writes and commands have stopped.
