# APP-MES-08C-TRIGGERS-A Implementation Report (Antigravity / Gemini)

**Task ID:** `APP-MES-08C-TRIGGERS-A`
**Repository / Branch:** `D:\Projects\brewbotappfromscratch` (`feat/application`, base HEAD `b198a916127126d419bb0b6f1e9994de060e3892`)
**Assigned Plan:** `docs/superpowers/plans/2026-12-21-brew-actual-results-triggers-a.md` (with parent-authorized 7-file allowlist expansion for `BrewMeasurementWriteConfirmationTests.cs`, `BrewMeasurementWriteLockTests.cs`, `BrewMeasurementWriteReplayTests.cs`, `BrewMeasurementWriteSelectionTransactionTests.cs`, `BrewMeasurementWriteTransactionTests.cs`, `PersistentGetFixture.cs`, and `PostgresCommandTestServiceCollectionExtensions.cs`)
**Executor:** Antigravity / Gemini
**Status:** Complete (ready for Codex acceptance review)

---

## 1. Summary of Changes

1. **Shared `IBrewActualResultAutoRecalculator` & `BrewActualResultAutoRecalculator`:**
   - Added `server/src/BrewBotApp.Infrastructure/Repositories/IBrewActualResultAutoRecalculator.cs` (`BrewActualResultAutoRecalculationResult(BrewActualResultWriteReceipt? Receipt)` wrapper so `CommandResult<T>` non-null `class` constraint in excluded `BrewBotApp.Application` stays untouched) and `BrewActualResultAutoRecalculator.cs`.
   - Registered `services.AddScoped<IBrewActualResultAutoRecalculator, BrewActualResultAutoRecalculator>();` inside `AddBrewBotPersistence` in `server/src/BrewBotApp.Infrastructure/DependencyInjection.cs`.
   - Behavior inside caller's open transaction after caller's Phase 1 flush:
     - On `Cancelled` sessions: clears `session.CurrentCalculationId = null`, flushes under `dbContext.SuppressConcurrencyVersionAdvance()`, returns `Success(new BrewActualResultAutoRecalculationResult(null))` without calling `StageAsync`.
     - Otherwise calls `actualResultWriter.StageAsync(context, cancellationToken)`; on failure returns the error without Phase 2/3 flush so the caller disposes/rolls back the transaction cleanly.
     - On success executes **Phase 2** flush (`unitOfWork.SaveChangesAsync`) for the staged `BrewCalculationRow`, input links, and any new `MeasurementCorrectionRow`s, then **Phase 3** updates `session.CurrentCalculationId = stageResult.Value.CalculationId` and flushes under `dbContext.SuppressConcurrencyVersionAdvance()`.
     - Writes zero additional `DomainAuditRow`s under the caller's `operationId`, preserving strict replay audit bijections.

2. **`BrewMeasurementWriteRepository` auto-recalculation triggers & projections:**
   - Added required constructor parameter `IBrewActualResultAutoRecalculator actualResultAutoRecalculator` (retaining `TimeProvider? timeProvider = null` last) and helper `AdvanceSessionVersionOnce(BrewSessionRow, long)` so `ConcurrencyVersion` advances once in Phase 1 regardless of whether the session is tracked or detached.
   - Added narrow `AsNoTracking` projections in `BrewMeasurementWriteRepository.Projections.cs`: `BuildSelectedRolesForMeasurementQueryable`, `BuildCalculationScopeQueryable`, and `BuildCalculationInputCorrectionsQueryable` (plus `CalculationInputCorrectionContentProjection`), covered by Npgsql `.ToQueryString()` translation tests in `BrewMeasurementWriteSqlTranslationTests.cs`.
   - **`RecordAsync`:** Unselected measurement recording remains unchanged without auto-recalculation.
   - **`ChangeSelectionAsync`:** Removed pre-flush `session.CurrentCalculationId = null`; passes `operationCreatedCorrectionIdsByRevisionId` (`row.MeasurementRevisionId -> row.Id`) to `ApplyAfterDomainFlushAsync` after Phase 1 flush and before `CommitAsync`, disposing `audit.Details` and rolling back on recalculation failure. Preview consequence codes, hash `BrewMeasurementSelectionPreview:v2`, and replay contracts (`v1`/`v2`) are unchanged.
   - **`ReviseAsync`:** Removed pre-flush `session.CurrentCalculationId = null`; when `selectedRoles.Count == 0`, skips recalculation and preserves `CurrentCalculationId`; when `selectedRoles.Count > 0`, calls `ApplyAfterDomainFlushAsync` after Flush 2 (`measurement.CurrentRevisionId = newRevisionId`) and before `CommitAsync`, disposing `audit.Details` and rolling back on failure. Preview hash `BrewMeasurementRevisePreview:v3`, consequence codes, and replay remain unchanged.
   - **`CorrectAsync`:** For unselected measurements (`selectedRoles.Count == 0`), skips recalculation and preserves `CurrentCalculationId`. For selected measurements, recalculates **only** when `session.CurrentCalculationId` is `null`, does not point to an `"ActualResult"` calculation, or lacks an exact 8-field matching correction (`MeasurementRevisionId`, `OriginalExtractRevisionId`, `FormulaKey`, `FormulaVersion`, `CorrectedValue`, `CorrectedUnit`, `OriginalExtractBrix`, `State`) for every selected role of that measurement.

3. **`BrewSessionBoilStepWriteRepository` auto-recalculation trigger:**
   - Added required `IBrewActualResultAutoRecalculator actualResultAutoRecalculator` constructor parameter (`TimeProvider? timeProvider = null` last).
   - Removed pre-flush `session.CurrentCalculationId = null` in `ChangeBoilStepAsync`; invokes `ApplyAfterDomainFlushAsync` after Phase 1 flush and before `CommitAsync`, disposing `audit.Details` and rolling back on failure.
   - Preserved `BrewSessionBoilStepWriteRepository.Replay.cs`, `brew-session-boil-step-preview:v1` hash/consequence codes, and replay `v1` unchanged.

4. **Tests & Integration DI Helpers:**
   - Added `BrewActualResultAutoRecalculatorTests.cs`, `BrewMeasurementWriteAutoRecalculationTests.cs`, and `BrewSessionBoilStepAutoRecalculationTests.cs`, and expanded `BrewMeasurementWriteSqlTranslationTests.cs` for the new `CorrectAsync` projections.
   - Updated existing `BrewMeasurementWrite*` and `BrewSessionBoilStep*` unit test suites within the approved allowlist for constructor injection, plan/plan-revision seeding, calculation tables/persistence, and `CurrentCalculationId` expectations (including `AcceptAllChanges()` simulation in `BrewMeasurementWriteScopeTests.IdentityMapUnitOfWorkSession.FlushAsync` so EF Core's concurrency token is preserved accurately across intra-transaction `StageAsync` reads).
   - Updated `PersistentGetFixture.cs` and `PostgresCommandTestServiceCollectionExtensions.cs` DI registrations (`IBrewRecipeAndBatchCalculator`, `IBrewActualResultCalculator`, `IBrewActualResultWriter`, `IBrewActualResultAutoRecalculator`) so `BuildServiceProvider(ValidateOnBuild = true)` stays valid.

5. **Agent Tool Documentation Synchronization:**
   - Updated `docs/agent-tools/README.md`, `docs/agent-tools/measurements/record-and-revise.md`, `docs/agent-tools/measurements/selection-and-corrections.md`, and `docs/agent-tools/sessions/boil-step.md` to document atomic `ActualResult` auto-recalculation and `CurrentCalculationId` updates on `ChangeSelection`, `ChangeBoilStep`, and applicable `Revise`/`Correct` operations without altering preview consequence codes/hash versions and explicitly stating Steps/PostBrew/Usage triggers (`APP-MES-08C-TRIGGERS-B`) and MES-09 GET remain unimplemented.

---

## 2. Changed & Created Files (`git status --short`)

### Modified (`M`)
- `docs/agent-tools/README.md`
- `docs/agent-tools/measurements/record-and-revise.md`
- `docs/agent-tools/measurements/selection-and-corrections.md`
- `docs/agent-tools/sessions/boil-step.md`
- `server/src/BrewBotApp.Infrastructure/DependencyInjection.cs`
- `server/src/BrewBotApp.Infrastructure/Repositories/BrewMeasurementWriteRepository.Corrections.cs`
- `server/src/BrewBotApp.Infrastructure/Repositories/BrewMeasurementWriteRepository.Projections.cs`
- `server/src/BrewBotApp.Infrastructure/Repositories/BrewMeasurementWriteRepository.Revisions.cs`
- `server/src/BrewBotApp.Infrastructure/Repositories/BrewMeasurementWriteRepository.Selections.cs`
- `server/src/BrewBotApp.Infrastructure/Repositories/BrewMeasurementWriteRepository.cs`
- `server/src/BrewBotApp.Infrastructure/Repositories/BrewSessionBoilStepWriteRepository.cs`
- `server/tests/BrewBotApp.Get.IntegrationTests/PersistentGetFixture.cs`
- `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewMeasurementWriteConfirmationTests.cs`
- `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewMeasurementWriteCorrectionTests.cs`
- `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewMeasurementWriteDependencyTests.cs`
- `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewMeasurementWriteHistoryTests.cs`
- `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewMeasurementWriteLockTests.cs`
- `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewMeasurementWritePreBoilGravityTests.cs`
- `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewMeasurementWriteReplayTests.cs`
- `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewMeasurementWriteRepositoryTests.cs`
- `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewMeasurementWriteScopeTests.cs`
- `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewMeasurementWriteSelectionHistoryTests.cs`
- `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewMeasurementWriteSelectionReplayTests.cs`
- `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewMeasurementWriteSelectionTests.cs`
- `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewMeasurementWriteSelectionTransactionTests.cs`
- `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewMeasurementWriteSqlTranslationTests.cs`
- `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewMeasurementWriteTransactionTests.cs`
- `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewSessionBoilStepConfirmationTests.cs`
- `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewSessionBoilStepReplayTests.cs`
- `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewSessionBoilStepTestData.cs`
- `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewSessionBoilStepTestSession.cs`
- `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewSessionBoilStepTransactionTests.cs`
- `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewSessionBoilStepWriteTests.cs`
- `server/tests/BrewBotApp.Postgres.IntegrationTests/Commands/PostgresCommandTestServiceCollectionExtensions.cs`

### Created (`??`)
- `server/src/BrewBotApp.Infrastructure/Repositories/IBrewActualResultAutoRecalculator.cs`
- `server/src/BrewBotApp.Infrastructure/Repositories/BrewActualResultAutoRecalculator.cs`
- `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewActualResultAutoRecalculatorTests.cs`
- `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewMeasurementWriteAutoRecalculationTests.cs`
- `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewSessionBoilStepAutoRecalculationTests.cs`

No excluded files (`BrewBotApp.Application`, `BrewActualResultWriter*.cs`, `BrewActualResultWriteRepository*.cs`, `BrewSessionWriteRepository*`, `BrewSessionPostBrewWriteRepository*`, `BrewSessionUsageWriteRepository*`, `EfUnitOfWork`, `BrewBotDbContext`, `BrewSessionBoilStepWriteRepository.Replay.cs`, `BrewActualResultCommandTestSession.cs`, `docs/development/external-reviews.csv`, `.agent-exchange/mailbox.json`, `ExternalReview/`, etc.) were modified.

---

## 3. Verification Commands & Results

**Environment:** `[Environment]::ProcessorCount = 16` logical CPUs.
**Concurrency flags:** `dotnet build -m`; VSTest/xUnit `-- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`.
**Retained Evidence Directory:** `D:\Projects\brewbotappfromscratch\.artifacts\APP-MES-08C-TRIGGERS-A\`

1. **Locked Restore:**
   - `dotnet restore server/BrewBotApp.slnx --locked-mode` → `EXIT=0`
2. **TDD RED (behavioral failures with compile-only stub, no `NotImplementedException`):**
   - `dotnet test "server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj" -c Release -f net10.0 -m --no-restore --filter "FullyQualifiedName~BrewActualResultAutoRecalculatorTests|FullyQualifiedName~BrewMeasurementWrite|FullyQualifiedName~BrewSessionBoilStep" --logger "trx;LogFileName=red.trx" --results-directory "D:\Projects\brewbotappfromscratch\.artifacts\APP-MES-08C-TRIGGERS-A" -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`
   - Result: `EXIT=1 ELAPSED=25.92s | Failed: 21, Passed: 86, Skipped: 0, Total: 107` (`.artifacts/APP-MES-08C-TRIGGERS-A/red.trx`, `red.log`).
3. **Targeted GREEN (after implementation):**
   - Same project/filter writing `green.trx` and `green.log`
   - Result: `EXIT=0 ELAPSED=13.74s | Passed! - Failed: 0, Passed: 107, Skipped: 0, Total: 107, Duration: 8 s` (`.artifacts/APP-MES-08C-TRIGGERS-A/green.trx`, `green.log`).
4. **Formatting, Style, and Diff Checks (`.artifacts/APP-MES-08C-TRIGGERS-A/style.log`):**
   - `dotnet tool restore` → `EXIT=0 ELAPSED=0.47s`
   - `dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore` → `EXIT=0 ELAPSED=30.57s`
   - `dotnet csharpier format .` → `EXIT=0 ELAPSED=1.78s`
   - `powershell -NoProfile -NonInteractive -File scripts/check-code-style.ps1` → `EXIT=0 ELAPSED=39.47s`
   - `git diff --check` → `EXIT=0 ELAPSED=0.12s`
5. **Single Solution Build (`.artifacts/APP-MES-08C-TRIGGERS-A/build.log`):**
   - `dotnet build "server/BrewBotApp.slnx" -c Release --no-restore -m`
   - Result: `EXIT=0 ELAPSED=27.59s | Build succeeded. 0 Warning(s), 0 Error(s)` (compiled all projects including `BrewBotApp.Get.IntegrationTests`, `BrewBotApp.Postgres.IntegrationTests`, `BrewBotApp.RoundTrip.IntegrationTests`, `BrewBotApp.Infrastructure.Tests`, and `BrewBotApp.Application.Tests`).
6. **Parallel Full Unit Test Suites (via `System.Diagnostics.Process` with `--no-build` against the single Release build):**
   - Total parallel wall-clock elapsed (`LOGICAL_CPUS=16`): `153.15s`
   - `BrewBotApp.Infrastructure.Tests` (`--no-build -c Release -f net10.0 --logger "trx;LogFileName=infra.trx" -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`):
     `EXIT=0 ELAPSED=153.08s | Passed! - Failed: 0, Passed: 2860, Skipped: 0, Total: 2860, Duration: 2 m 28 s` (`.artifacts/APP-MES-08C-TRIGGERS-A/infra.trx`, `infra.log`)
   - `BrewBotApp.Application.Tests` (`--no-build -c Release -f net10.0 --logger "trx;LogFileName=app.trx" -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`):
     `EXIT=0 ELAPSED=153.03s | Passed! - Failed: 0, Passed: 1149, Skipped: 0, Total: 1149, Duration: 627 ms` (`.artifacts/APP-MES-08C-TRIGGERS-A/app.trx`, `app.log`)

---

## 4. Limitations & Deferred Scope

- **Context7 MCP unavailable:** Context7 MCP was not available in this session; implementation and verification relied on repository contracts, existing codebase patterns, and `.ToQueryString()` / compilation checks against pinned EF Core / Npgsql versions.
- **No PostgreSQL integration execution:** Per [targeted integration policy](../../decisions/2026-10-11-targeted-integration-tests.md) and task instructions (no client GET paths or database schema changes were made), no live PostgreSQL GET or mutating/round-trip integration tests were executed. Compilation of `BrewBotApp.Get.IntegrationTests`, `BrewBotApp.Postgres.IntegrationTests`, and `BrewBotApp.RoundTrip.IntegrationTests` succeeded in the single Release solution build.
- **Remaining roadmap items untouched:** Auto-triggers for Steps / PostBrew / Usage (`APP-MES-08C-TRIGGERS-B`) and MES-09 GET endpoints are not implemented in this task.

---

## 5. Cleanup & Confirmation

- All verification logs and TRX artifacts (`red.trx`, `red.log`, `green.trx`, `green.log`, `style.log`, `build.log`, `infra.trx`, `infra.log`, `app.trx`, `app.log`) are retained strictly inside `D:\Projects\brewbotappfromscratch\.artifacts\APP-MES-08C-TRIGGERS-A\` for independent acceptance review.
- No temporary root artifacts were created; no `git commit`, `git push`, or `git merge` was run.
- **Explicit confirmation:** All task commands, background processes, and file writes have stopped.
