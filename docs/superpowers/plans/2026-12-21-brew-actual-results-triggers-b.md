# Implementation Plan: APP-MES-08C-TRIGGERS-B

- **Task ID:** `APP-MES-08C-TRIGGERS-B`
- **Branch / Parent:** `feat/application` / `9c6e117ab6d27a3eb81c2605e9051e9fb1b4e976` (`feat(measurements): trigger automatic actual result recalculation for measurements and boil step`)
- **Date:** 2026-12-21
- **Objective:** Wire `IBrewActualResultAutoRecalculator` into the remaining three session write repositories (`BrewSessionWriteRepository.Steps`, `BrewSessionPostBrewWriteRepository`, and `BrewSessionUsageWriteRepository`), achieving full atomic automatic `ActualResult` recalculation across all Slice 8C write paths (with single `ConcurrencyVersion` advance, prior correction preference preservation, `Cancelled` pointer clearing without creating a new `ActualResult`, zero extra audit rows under caller `operationId`, and full transaction rollback on `StageAsync` failure).

## Authoritative References

- `docs/superpowers/specs/2026-12-14-brew-measurements-and-actual-results-design.md`
- `docs/superpowers/plans/2026-12-15-brew-actual-results.md` (§3)
- `docs/superpowers/plans/2026-12-21-brew-actual-results-triggers-a.md`
- `docs/decisions/2026-10-11-targeted-integration-tests.md`
- `AGENTS.md`, `GEMINI.md`

## Exact Design & Invariants

### 1. `BrewSessionWriteRepository` (`BrewSessionWriteRepository.cs`, `BrewSessionWriteRepository.Steps.cs`)

- Add required constructor dependency `IBrewActualResultAutoRecalculator actualResultAutoRecalculator` with `?? throw new ArgumentNullException(nameof(actualResultAutoRecalculator))`.
- In `CommitStepTransitionAsync`:
  - Compute:
    ```csharp
    var affectsSelectedBoilStep =
        sessionRow.BoilStepId.HasValue
        && (
            sessionRow.BoilStepId.Value == updatedStepId
            || (startedNextStepId.HasValue && sessionRow.BoilStepId.Value == startedNextStepId.Value)
        );
    ```
  - `StartStepAsync`, `CompleteStepAsync`, `ReportTemperatureReachedAsync` (including `AutoStartNextStep` starting `nextSibling == BoilStepId`), and `CorrectStepTimingAsync` all flow through `CommitStepTransitionAsync`. Pending-step cascade only updates `EstimatedStartAt`/`EstimatedEndAt`, which `BrewActualResultWriter` does not read, so cascade-only changes on a pending boil step do NOT trigger recalculation.
  - When `affectsSelectedBoilStep == false`: keep existing single `CommitWithExceptionMappingAsync` path unchanged (zero recalculation, `CurrentCalculationId` untouched).
  - When `affectsSelectedBoilStep == true`:
    1. **Phase 1 flush:** `var saveErr = await this.SaveWithExceptionMappingAsync("ExpectedSessionConcurrencyVersion", cancellationToken);` If `saveErr is not null`, return `CommandResult<BrewSessionStepTransitionResult>.Failure(saveErr)`.
    2. **Auto-recalc:** `var recalcResult = await this.actualResultAutoRecalculator.ApplyAfterDomainFlushAsync(sessionRow, new BrewActualResultWriteContext(ownerId, sessionRow.Id, nextSessionVersion, now), cancellationToken);` If `!recalcResult.IsSuccess`, return `CommandResult<BrewSessionStepTransitionResult>.Failure(recalcResult.Error!)` (transaction rolls back on `await using` dispose; do NOT call `RollbackCleanAsync` after Phase 1 flush).
    3. **Commit:** `var commitErr = await this.CommitWithExceptionMappingAsync(transaction, "ExpectedSessionConcurrencyVersion", cancellationToken);` If `commitErr is not null`, return failure.
- `StartSessionAsync` and `UpdateSessionMetadataAsync` never trigger recalculation.

### 2. `BrewSessionPostBrewWriteRepository` (`BrewSessionPostBrewWriteRepository.cs`)

- Add required constructor dependency `IBrewActualResultAutoRecalculator actualResultAutoRecalculator` with null guard.
- In `TransitionStageAsync`:
  - Compute:
    ```csharp
    var affectsSelectedBoilStep =
        session.BoilStepId.HasValue
        && (
            (completeStep is not null && completeStep.Id == session.BoilStepId.Value)
            || (startStep is not null && startStep.Id == session.BoilStepId.Value)
        );
    ```
  - After existing Phase 1 flush `SaveWithExceptionMappingAsync(transaction, cancellationToken)` succeeds: if `affectsSelectedBoilStep`, call `await this.actualResultAutoRecalculator.ApplyAfterDomainFlushAsync(session, new BrewActualResultWriteContext(ownerId, session.Id, nextSessionVersion, now), cancellationToken);`.
  - On failure (`!recalcResult.IsSuccess`): detach `auditRow` and `eventRow` (`this.DetachIfTracked(...)`) and return `CommandResult<TransitionBrewSessionStageResult>.Failure(recalcResult.Error!)` (do NOT call `RollbackCleanAsync` after Phase 1 flush; `await using var transaction` rolls back cleanly).
  - Then `await transaction.CommitAsync(cancellationToken);`.
- `RecordEquipmentTransferAsync`, `RecordPackagingAsync`, `CompleteSessionAsync`, and `CancelSessionAsync` do NOT trigger recalculation and preserve `CurrentCalculationId`.

### 3. `BrewSessionUsageWriteRepository` (`BrewSessionUsageWriteRepository.cs`, `.Corrections.cs`, `.Helpers.cs`)

- Add required constructor dependency `IBrewActualResultAutoRecalculator actualResultAutoRecalculator` with null guard.
- Add `AdvanceSessionRowVersion(BrewSessionRow row, long expectedConcurrencyVersion)` in `BrewSessionUsageWriteRepository.Helpers.cs` matching `BrewSessionWriteRepository.Queries.cs:724-738`:
  - `var nextVersion = checked(expectedConcurrencyVersion + 1L);`
  - If `this.dbContext.Entry(row).State != EntityState.Detached`, set `entry.Property(nameof(BrewSessionRow.UpdatedAt)).IsModified = true;` (so `BrewBotDbContext.SaveChangesAsync` advances `ConcurrencyVersion` once in Phase 1).
  - Else set `row.ConcurrencyVersion = nextVersion;` (so unit tests with fake `IUnitOfWork` and real `BrewActualResultWriter` see `session.ConcurrencyVersion == nextVersion`).
  - Return `nextVersion`.
- **CRITICAL PITFALL TO AVOID:** Compute `var sessionNextVersion = this.AdvanceSessionRowVersion(session, command.ExpectedSessionConcurrencyVersion);` and use `sessionNextVersion` everywhere instead of `session.ConcurrencyVersion + 1L` (because in detached/fake UoW mode `session.ConcurrencyVersion` is already incremented to `sessionNextVersion`!).
- In ALL 5 usage write paths (`RecordIngredientUsageAsync`, `CorrectIngredientUsageAsync` Void / Package Swap / Standard Revision, and `AssociateStandaloneTransactionAsync`):
  - **Remove `session.CurrentCalculationId = null;`** before Phase 1 flush! Preserving previous `CurrentCalculationId` through the usage flushes allows `BrewActualResultWriter.StageAsync` to preserve prior measurement correction preferences on non-`Cancelled` sessions, while `ApplyAfterDomainFlushAsync` clears `CurrentCalculationId = null` on `Cancelled` sessions without creating a new `ActualResult`.
  - Run `ApplyAfterDomainFlushAsync(session, new BrewActualResultWriteContext(ownerId, session.Id, sessionNextVersion, now), cancellationToken)` **AFTER ALL `CurrentRevisionId` flushes have completed** (for Package Swap: after BOTH old `usage.CurrentRevisionId = voidRevId` AND `newUsageRow.CurrentRevisionId = newRevRow.Id` have been flushed — producing ONE single `ActualResult` for the compound swap!) and **BEFORE `transaction.CommitAsync(cancellationToken)`**.
  - Update `CommitTwoPhaseUsageRevisionAsync` in `Helpers.cs` to accept `(IUnitOfWorkTransaction transaction, BrewSessionRow session, Guid ownerId, long nextSessionVersion, DateTimeOffset operationAtUtc, BrewIngredientUsageRow newUsageRow, Guid newRevisionId, bool advanceUsageVersion, CancellationToken cancellationToken)` and invoke `ApplyAfterDomainFlushAsync` between Phase 2 and `CommitAsync` (returning `recalcResult.Error!` on failure without calling `CommitAsync`).
  - In the 3 `CorrectIngredientUsageAsync` branches (Void, Package Swap, Standard Revision), similarly invoke `ApplyAfterDomainFlushAsync` right before `CommitAsync` and return `CommandResult<BrewIngredientUsageOperationResult>.Failure(recalcResult.Error!)` on failure without calling `CommitAsync` or `RollbackCleanAsync`.

### 4. DI / Registration

`IBrewActualResultAutoRecalculator` is already registered in `DependencyInjection.cs`, `PersistentGetFixture.cs`, and `PostgresCommandTestServiceCollectionExtensions.cs`. Verify `BrewSessionSlice7A/7B/7CRegistrationTests` pass unchanged.

### 5. Exclusions

- No DB schema/migrations.
- No Application interface/DTO changes.
- No `BrewActualResultWriter`, `BrewActualResultCalculator`, or `BrewActualResultAutoRecalculator` edits.
- No MES-09 GET queries.
- No commits, pushes, or merges.
- No mutating PostgreSQL execution (targeted integration policy).

## Exact File Allowlist

### Production (6)
1. `server/src/BrewBotApp.Infrastructure/Repositories/BrewSessionWriteRepository.cs`
2. `server/src/BrewBotApp.Infrastructure/Repositories/BrewSessionWriteRepository.Steps.cs`
3. `server/src/BrewBotApp.Infrastructure/Repositories/BrewSessionPostBrewWriteRepository.cs`
4. `server/src/BrewBotApp.Infrastructure/Repositories/BrewSessionUsageWriteRepository.cs`
5. `server/src/BrewBotApp.Infrastructure/Repositories/BrewSessionUsageWriteRepository.Corrections.cs`
6. `server/src/BrewBotApp.Infrastructure/Repositories/BrewSessionUsageWriteRepository.Helpers.cs`

### Existing Tests (3)
7. `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewSessionWriteReplayTests.cs`
8. `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewSessionPostBrewWriteReplayTests.cs`
9. `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewSessionUsageWriteReplayTests.cs`

### New Tests (3)
10. `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewSessionStepsAutoRecalculationTests.cs`
11. `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewSessionPostBrewAutoRecalculationTests.cs`
12. `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewSessionUsageAutoRecalculationTests.cs`

### Tool Cards (5)
13. `docs/agent-tools/sessions/lifecycle-and-steps.md`
14. `docs/agent-tools/sessions/fermentation-packaging-completion.md`
15. `docs/agent-tools/sessions/usage-and-analysis.md`
16. `docs/agent-tools/measurements/actual-results.md`
17. `docs/agent-tools/README.md`

### Implementer Report (1)
18. `docs/superpowers/reports/2026-12-21-brew-actual-results-triggers-b-antigravity.md`

## Required TDD Behavioral Scenarios

Wire tests to the **REAL** `BrewActualResultAutoRecalculator` + `BrewActualResultWriter` + `BrewActualResultCalculator` (and use a controlled failing stub only for explicit rollback-on-`StageAsync`-failure tests).

### `BrewSessionStepsAutoRecalculationTests.cs`
- `StartStepAsync`: non-boil step → 0 new calcs, `CurrentCalculationId` unchanged; selected `BoilStep` → new `ActualResult` (`BoilStepStatus = "Active"`, `BoilStartedAt` set, `BoilEndedAt = null`, `Ibu = null`, single `ConcurrencyVersion + 1`, 0 extra audit rows, replay works).
- `CompleteStepAsync`: non-boil step → 0 new calcs; selected `BoilStep` (`ActualStartAt < ActualEndAt`, with `PreBoilGravity` 1.050 SG, `PostBoilVolume` 20,000 ml, Hop 30g 12% AA WholeLeaf 60min) → new `ActualResult` with exact Tinseth `Ibu = 41.52m` and updated `BoilStepVersion`; equal-timestamp completion (`ActualStartAt == ActualEndAt`) → new `ActualResult` with `Ibu = null` and missing boil interval code.
- `ReportTemperatureReachedAsync`: `AutoStartNextStep = false` → 0 new calcs; `AutoStartNextStep = true` starting non-boil next sibling → 0 new calcs; `AutoStartNextStep = true` starting `session.BoilStepId` → triggers auto-recalculation (`BoilStepStatus = "Active"`, `BoilStartedAt == reachedAt`).
- `CorrectStepTimingAsync`: non-boil step → 0 new calcs; selected `BoilStep` on `Brewing` and `Completed` session (extending `ActualEndAt` 11:30 → 11:40 for a hop added at 11:10, increasing boil time 20 → 30 min) → new `ActualResult` with higher IBU while preserving previous calculation row and its `CalculationUsageInput` unchanged.
- `CorrectStepTimingAsync` on `Cancelled` session's selected `BoilStep` → saves timing fix, clears `CurrentCalculationId = null`, creates 0 new `ActualResult` rows, single `ConcurrencyVersion + 1`, replay works.
- `StageAsync` failure on selected boil step → rolls back cleanly (0 commits), returns exact failure error.
- `StartSessionAsync` and `UpdateSessionMetadataAsync` do NOT invoke auto-recalculator.

### `BrewSessionPostBrewAutoRecalculationTests.cs`
- `TransitionStageAsync`: no steps → 0 new calcs; non-boil `CompleteStepId`/`StartStepId` → 0 new calcs; `CompleteStepId == session.BoilStepId` → new `ActualResult` with real Tinseth IBU (`41.52m`), single `ConcurrencyVersion + 1`, 0 extra audit rows, replay works; `StartStepId == session.BoilStepId` → new `ActualResult` (`BoilStepStatus = "Active"`); `StageAsync` failure → rolls back cleanly (0 commits), returns exact failure error.
- `RecordEquipmentTransferAsync`, `RecordPackagingAsync`, `CompleteSessionAsync`, `CancelSessionAsync` → do NOT invoke auto-recalculator and preserve `CurrentCalculationId`.

### `BrewSessionUsageAutoRecalculationTests.cs`
- `RecordIngredientUsageAsync` (both `Tracked` and `AssumedAvailable`): hop inside completed boil window → new `ActualResult` with exact Tinseth IBU (`41.52m`), preserves prior measurement correction preference from previous `CurrentCalculationId` (proving `CurrentCalculationId` was NOT cleared before `StageAsync`), single `ConcurrencyVersion + 1`, 0 extra audit rows, replay works even after a subsequent recalculation.
- `CorrectIngredientUsageAsync` — Standard Revision (e.g., hop amount 30g → 60g or `OccurredAt` change): ONE new `ActualResult` reflecting new `CurrentRevisionId`, previous `ActualResult` and its `CalculationUsageInput` preserved intact.
- `CorrectIngredientUsageAsync` — Void (`voidUsage = true`): ONE new `ActualResult` with voided hop excluded (`Ibu = null`, no fallback to previous revision).
- `CorrectIngredientUsageAsync` — Package Swap (`replacementInventoryItemId`): ONE single `ActualResult` (not two!) after both old usage is voided and new usage has `CurrentRevisionId` set, reflecting replacement package hop facts.
- `AssociateStandaloneTransactionAsync`: attaches standalone hop withdrawal → new `ActualResult` reflecting associated usage and exact Tinseth IBU.
- `Cancelled` session (`ConfirmTerminalSessionMutation = true`) across Record, Correct (Revision/Void/Swap), Associate → succeeds, clears `CurrentCalculationId = null`, creates 0 new `ActualResult` rows.
- `Completed` session (`ConfirmTerminalSessionMutation = true`) → creates new `ActualResult`, status stays `Completed`.
- `StageAsync` failure across Record, Void, Swap, Standard Revision, Associate → rolls back cleanly (0 commits), returns exact failure error.

## Verification Gates

All logs and TRX files go under ignored `.artifacts/APP-MES-08C-TRIGGERS-B/` (preserve for Codex acceptance).

1. **TDD RED:** Write tests + minimal ctor/null-guard compile scaffold → run targeted filter:
   `FullyQualifiedName~BrewSessionStepsAutoRecalculation|FullyQualifiedName~BrewSessionPostBrewAutoRecalculation|FullyQualifiedName~BrewSessionUsageAutoRecalculation|FullyQualifiedName~BrewSessionWriteReplay|FullyQualifiedName~BrewSessionPostBrewWriteReplay|FullyQualifiedName~BrewSessionUsageWriteReplay`
   Save `red.trx` (must confirm real behavioral RED, exit=1).
2. **TDD GREEN:** Implement production changes + sync tool cards → re-run targeted filter → save `green.trx` (must pass, exit=0).
3. **Formatting & style (`style.log`):**
   - `dotnet tool restore`
   - `dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006`
   - `dotnet csharpier format .`
   - `./scripts/check-code-style.ps1`
   - `git diff --check`
   All must exit 0.
4. **Single Release build (`build.log`):** `dotnet build server/BrewBotApp.slnx -c Release -m` (0 warnings, 0 errors, exit=0).
5. **Parallel full unit tests (`--no-build -c Release -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0` via `System.Diagnostics.Process`):**
   - `BrewBotApp.Infrastructure.Tests` → `infra.trx` (exit=0, 0 failed, 0 skipped).
   - `BrewBotApp.Application.Tests` → `app.trx` (exit=0, 0 failed, 0 skipped).
6. **Targeted integration policy:** No GET read path and no DB schema changed → no GET or mutating PostgreSQL suites run (disclose in report; Postgres test projects compile via `server/BrewBotApp.slnx`).
7. **Report:** Write `docs/superpowers/reports/2026-12-21-brew-actual-results-triggers-b-antigravity.md` with exact commands, CPU count, concurrency settings, elapsed times, exact TRX counts, cleanup status, limitations, and explicit confirmation that all writes and commands have stopped.
