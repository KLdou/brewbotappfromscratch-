# Slice 7A Report: BrewSession Start, Metadata, Step Lifecycle, Timing Corrections & Progress (BRE-01, BRE-07..BRE-11, BRE-20, SYS-04)

**Date:** 2026-12-13 (spec/plan/initial implementation 2026-12-11; review fixes & final verification 2026-12-13)
**Branch:** `feat/application`
**Executor:** Antigravity (solo mode)
**Logical CPUs:** `16`

## 1. Assignment & Scope

Implemented and verified Application and Infrastructure vertical slice **7A** (Section 9 — Conducting Brews):
- `BRE-01`: Start a `Draft` or `Planned` brew plan (`IBrewSessionLifecycleCommands.StartSessionAsync`), enforcing non-bypassable ingredient shortfall confirmation (`RequiresShortfallConfirmation`), non-blocking `EquipmentWarnings`, 4-phase PostgreSQL `NOT DEFERRABLE` FK-safe save sequence (locking `BrewPlan` -> inserting `BrewSession` -> cloning steps in topological waves with `BrewSessionStepScheduler` estimates -> committing `DomainOperation`, `SessionStarted` event, and `DomainAuditRow`), with zero stock/reservation/`BrewEquipmentUse` mutations.
- `BRE-20`: Update session `Name`, `InternalNotes`, and `PublicNotes` (`IBrewSessionLifecycleCommands.UpdateSessionMetadataAsync`) across active and terminal non-archived sessions (`Brewing`..`Cancelled`) via `BrewSessionFieldPatch<string?>`, recording `SessionMetadataUpdated`.
- `BRE-07`, `BRE-08`: Start pending steps (`Pending -> Active`, `IBrewSessionStepCommands.StartStepAsync`) and explicitly complete steps (`Active`/`Pending -> Completed`, `IBrewSessionStepCommands.CompleteStepAsync`) with `SYS-04` pending descendant/downstream cascade recalculation. Timers never auto-complete steps.
- `BRE-09`, Example D (§30): Report target temperature reached (`IBrewSessionStepCommands.ReportTemperatureReachedAsync`), completing the step at `ReachedAt`, recording `TemperatureReached` event metadata, optionally auto-starting the next pending sibling (`AutoStartNextStep = true`), and cascading downstream estimates.
- `BRE-10`, `SYS-04`: Retroactive step timing corrections (`IBrewSessionStepCommands.CorrectStepTimingAsync`) updating `ActualStartAt`/`ActualEndAt`, recording `StepTimingCorrected` audit metadata with previous/new timestamps and `Reason`, cascading pending steps on active sessions without changing terminal `Completed`/`Cancelled` status.
- `BRE-11`: Read-only live brew progress calculation (`IBrewSessionProgressQueries.GetSessionProgressAsync`), reporting status counters, `CurrentSteps`, `NextSteps`, plan step target ranges, `ElapsedSeconds`, `RemainingSeconds`, and `IsOverdue`.

Explicit exclusions (deferred to Slice 7B/7C): `BRE-02`, `BRE-03`, `BRE-04`..`BRE-06`, `BRE-12`..`BRE-19`, `BRE-21` (actual ingredient usage, stock deduction/reservation consumption, measurements, calculations, equipment fill/release, session completion/cancellation/archiving).

## 2. TDD & Verification Cycle

1. **Application TDD RED (`BrewSessionProgressQueriesTests`, `BrewSessionLifecycleCommandsTests`, `BrewSessionStepCommandsTests`, `BrewSessionStepSchedulerTests`):**
   - Filtered test run prior to Application implementations recorded **Failed: 8, Passed: 3, Total: 11** (8 behavioral tests failed with `System.NotImplementedException`; 3 constructor null-guard tests passed).
2. **Application TDD GREEN:**
   - Implemented `BrewSessionValidation`, `BrewSessionRequestHashWriter`, `BrewSessionStepScheduler`, `BrewSessionProgressQueries`, `BrewSessionLifecycleCommands`, and `BrewSessionStepCommands`. Filtered run passed **11/11** (`56 ms`).
3. **Infrastructure Baseline & Post-Review Hardening:**
   - Implemented `BrewSessionWriteLocks`, `BrewSessionAuditSnapshots`, `BrewSessionProgressReadRepository`, and `BrewSessionWriteRepository` (reusing `BrewPlanAuditSnapshots` internal helpers), registered scoped services in `DependencyInjection.cs` and integration fixtures, updated `docs/agent-tools/`, ran dual independent parallel Neon reviews and triaged `ExternalReview/`, fixed all findings, added `sessions.progress` to `artifacts/reusable/get-test-scenarios.json`, expanded tests, and ran full Release verification.

## 3. Changed & Added Files

### Documentation, Tool Cards & Scenario Catalog
- `docs/superpowers/specs/2026-12-11-brew-session-start-steps-and-progress-design.md`
- `docs/superpowers/plans/2026-12-11-brew-session-start-steps-and-progress.md`
- `docs/agent-tools/sessions/lifecycle-and-steps.md` (7 tools: `brew_session_start`, `brew_session_get_progress`, `brew_session_update_metadata`, `brew_session_start_step`, `brew_session_complete_step`, `brew_session_report_temperature_reached`, `brew_session_correct_step_timing`)
- `docs/agent-tools/README.md` (added 7 rows under `Варки`)
- `artifacts/reusable/get-test-scenarios.json` (registered `sessions.progress`)
- `docs/superpowers/reports/2026-12-11-brew-session-start-steps-and-progress-antigravity.md` (this report)

### Application (`server/src/BrewBotApp.Application/BrewSessions/`)
- `BrewSessionRequestHashWriter.cs`, `BrewSessionStepScheduler.cs`, `BrewSessionValidation.cs`, `IBrewSessionProgressReadRepository.cs`, `IBrewSessionWriteRepository.cs`
- `Queries/`: `IBrewSessionProgressQueries.cs`, `BrewSessionProgressQueries.cs`
- `Commands/`: `IBrewSessionLifecycleCommands.cs`, `BrewSessionLifecycleCommands.cs`, `IBrewSessionStepCommands.cs`, `BrewSessionStepCommands.cs`, `BrewSessionStartRequestHash.cs`, `BrewSessionMetadataRequestHash.cs`, `BrewSessionStepStartRequestHash.cs`, `BrewSessionStepCompleteRequestHash.cs`, `BrewSessionTemperatureReachedRequestHash.cs`, `BrewSessionStepTimingCorrectionRequestHash.cs`
- `Models/Queries/`: `BrewSessionProgressQuery.cs`
- `Models/Commands/`: `BrewSessionFieldPatch.cs`, `StartBrewSessionCommand.cs`, `PreparedStartBrewSession.cs`, `UpdateBrewSessionMetadataCommand.cs`, `PreparedUpdateBrewSessionMetadata.cs`, `StartBrewSessionStepCommand.cs`, `PreparedStartBrewSessionStep.cs`, `CompleteBrewSessionStepCommand.cs`, `PreparedCompleteBrewSessionStep.cs`, `ReportBrewTemperatureReachedCommand.cs`, `PreparedReportBrewTemperatureReached.cs`, `CorrectBrewSessionStepTimingCommand.cs`, `PreparedCorrectBrewSessionStepTiming.cs`
- `Models/Results/`: `BrewSessionStepProgressItem.cs`, `BrewSessionProgress.cs`, `BrewSessionEventSummary.cs`, `StartBrewSessionResult.cs`, `UpdateBrewSessionMetadataResult.cs`, `BrewSessionStepTransitionResult.cs`

### Infrastructure (`server/src/BrewBotApp.Infrastructure/`)
- `DependencyInjection.cs` (registered `IBrewSessionProgressQueries`, `IBrewSessionLifecycleCommands`, `IBrewSessionStepCommands`, `IBrewSessionProgressReadRepository`, `IBrewSessionWriteRepository`)
- `Repositories/`: `BrewSessionWriteLocks.cs`, `BrewSessionAuditSnapshots.cs`, `BrewSessionProgressReadRepository.cs`, `BrewSessionWriteRepository.cs`, `BrewPlanAuditSnapshots.cs` (`internal` snapshot helper reuse)

### Tests (`server/tests/`)
- `BrewBotApp.Application.Tests/BrewSessions/`: `BrewSessionStepSchedulerTests.cs`, `BrewSessionProgressQueriesTests.cs`, `BrewSessionLifecycleCommandsTests.cs`, `BrewSessionStepCommandsTests.cs`
- `BrewBotApp.Infrastructure.Tests/BrewSessions/`: `BrewSessionSlice7ARegistrationTests.cs`
- `BrewBotApp.Infrastructure.Tests/Repositories/`: `BrewSessionProgressReadRepositoryTests.cs`, `BrewSessionWriteReplayTests.cs`
- `BrewBotApp.Get.IntegrationTests/`: `PersistentGetFixture.cs`, `Queries/BrewSessionProgressReadTests.cs` (`[Trait("GetScenario", "sessions.progress")]`)
- `BrewBotApp.Postgres.IntegrationTests/Commands/`: added Slice 7A DI registrations in `AccountDatabaseTests.cs`, `EquipmentAndDeviceDatabaseTests.cs`, `InventoryBalanceDatabaseTests.cs`, `InventoryPackageMappingDatabaseTests.cs`, `InventoryPackageUpdateDatabaseTests.cs`, `InventoryReceiptDatabaseTests.cs`, and `InventoryWasteDatabaseTests.cs`

## 4. Dual Parallel Neon Review & `ExternalReview/` Triage

Two independent `research` subagents (`Model: "inherit"`) reviewed all Slice 7A code, tests, schema constraints, and tool docs prior to commit:
- **Code Reviewer (`e1c611bc-e9c8-4923-b5fb-f2e145024c2a`):** `0 CRITICAL`, `3 MAJOR`, `4 MINOR`, `3 NIT`
- **Plan & Spec Auditor (`1467ba8c-07d3-4531-8d06-1056f9e90c34`):** `0 CRITICAL`, `2 MAJOR`, `5 MINOR`, `2 NIT`

### Fixes Implemented
1. **Terminal Session Progress & Hierarchical `NextSteps` Selection (`BrewSessionProgressReadRepository.cs` — CR MAJOR #1, MINOR #1, NIT #1; Spec MAJOR-1, NIT-1):**
   - Gated `SelectNextSteps` and live active timers (`ElapsedSeconds`, `RemainingSeconds`, `IsOverdue`) on active session statuses (`Brewing`, `Fermenting`, `Packaging`), returning `NextSteps = []` and `null`/`null`/`false` on `Completed`/`Cancelled` sessions.
   - Separated pending children of active steps and next pending siblings into ordered hierarchical priority groups, adding `firstPendingRoot` only as a fallback when no root step is active and no root sibling was already selected.
   - Used `Math.Ceiling` for non-overdue sub-second remaining time (`asOf < EstimatedEndAt`), and short-circuited `BuildPlanStepsQueryable` when no step references a `PlanStepId`.
2. **Patch Default Guard & Unknown-Duration Cascade (`BrewSessionStepCommands.cs`, `BrewSessionStepScheduler.cs` — Spec MAJOR-2; CR MINOR #3, NIT #3):**
   - Rejected `default(DateTimeOffset)` inside `BrewSessionFieldPatch<DateTimeOffset>` for `ActualStartAt` and `ActualEndAt`.
   - Added `hasBrokenChain` tracking in `BrewSessionStepScheduler.RecalculateGroup` so pending root steps with `null` duration clear downstream stale `EstimatedStartAt`, plus duplicate/cycle guards.
3. **`long.MaxValue` Overflow Guards, `JsonDocument` Disposal, UTC Truncation & Explicit Projections (`BrewSessionWriteRepository.cs` — CR MAJOR #2, #3, MINOR #2, NIT #2; Spec MINOR-1, MINOR-2, MINOR-3):**
   - Enforced `ConcurrencyVersion == long.MaxValue` on `targetStep` unconditionally (even when `ExpectedStepConcurrencyVersion == null`) and across all `modifiedStepIds` at entry to `CommitStepTransitionAsync` before any entity mutation.
   - Disposed `BrewEventRow.Metadata` `JsonDocument` instances in `CommitStepTransitionAsync`'s `finally` block; added defensive `InventoryAuditJson.TruncateToUtcMicroseconds` on optional `Prepared*` timestamps.
   - Replaced all 6 full-entity `AsNoTracking()` reads (including the correlated `BrewUsageRevisionRow` subquery) with explicit `.Select(...)` projections (`PlanRevisionStartProjection`, `PlanEquipmentSelectionProjection`, `PlanStepCloneProjection`, `FrozenRevisionProjection`, `SessionStepDetailsProjection`, `ActiveUsageRowProjection` / `ActiveUsageRevisionProjection`) and `internal static` queryable builders.
4. **Tool Cards & Expanded Test Suite (`docs/agent-tools/sessions/lifecycle-and-steps.md`, Application & Infrastructure tests — CR MINOR #4; Spec MINOR-4, MINOR-5, NIT-2):**
   - Updated error field sets, units/`null`/terminal semantics, `Math.Ceiling` note, and `notes` overwrite semantics.
   - Added Application tests for `default(DateTimeOffset)` patch rejection, separate canonical decimal (`72.0m == 72m`) vs `AutoStartNextStep` hash sensitivity, `null`-duration cascade clearing, grandchild schedules, and duplicate IDs; added Infrastructure tests for terminal `NextSteps`, out-of-order root activation, hierarchical priority ordering, `long.MaxValue` conflict guards, active vs void usage projection + replay, Npgsql `.ToQueryString()` translation across all 6 write-repo projections, physical shortfall confirmation, `Draft` plan startup, `EquipmentOccupied` warnings, `Cancelled` timing correction non-cascade, and cross-command/uncommitted operation conflicts.
5. **Triage of `ExternalReview/` (`2026-12-12` audit covering branch baseline through Slice 6B):**
   - **Applied to Slice 7A before commit:** Fixed `ExternalReview/brewbotapp_code_review.md` `MAJOR-04` inside `BrewSessionWriteRepository.cs` by calling `await transaction.CommitAsync(cancellationToken)` on read-only `Success` paths (shortfall confirmation gate and all 6 idempotent replay returns) so scoped `EfUnitOfWork` is not poisoned, verified via `CommittedTransactionCount` / `DisposedUncommittedTransactionCount` assertions in `BrewSessionWriteReplayTests.cs`; registered `"sessions.progress"` in `artifacts/reusable/get-test-scenarios.json` (`MAJOR-16`).
   - **Cross-cutting pre-Slice-7A items recorded for follow-up:** Repo-wide items in `ExternalReview/` (`MAJOR-01..20`, `SEC-01..05`, `PERF-01..06`, `PLAN-01..04` and the 4-phase refactoring plan in `ExternalReview/brewbotapp.md`) predate Slice 7A and are scoped cleanly as a dedicated remediation/refactoring pass in the next session.

## 5. Verification Results

### Code Style & Formatting
- `dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --verify-no-changes --no-restore` -> exited `0`
- `dotnet csharpier check server` -> `Checked 1270 files in 4127ms`, exited `0`
- `git diff --check` -> exited `0`
- *(Note: `scripts/check-code-style.ps1` runs `dotnet csharpier check .` which scans the pre-existing untracked `Calculators/` folder excluded from our scope; `server/` passed both style and CSharpier checks cleanly.)*

### Single Release Build
- `dotnet build server/BrewBotApp.slnx -c Release -m --no-restore` -> Build succeeded (`0 Warning(s)`, `0 Error(s)`, MSBuild `Time Elapsed 00:00:12.81`, total wrapper `13,207 ms`, `LogicalCPUs=16`, all 10 projects built including `BrewBotApp.Postgres.IntegrationTests`).

### Concurrent Test Runs (`LogicalCPUs=16`, `-- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`)
Total concurrent wall-clock time (`TotalConcurrentMs`): **120,822 ms** (`120.82 s`)
- `BrewBotApp.Application.Tests` (`--no-build --no-restore -c Release`): **Passed: 854, Failed: 0, Skipped: 0, Total: 854** (`Duration: 488 ms`, job `3,247 ms`)
- `BrewBotApp.Infrastructure.Tests` (`--no-build --no-restore -c Release`): **Passed: 2291, Failed: 0, Skipped: 0, Total: 2291** (`Duration: 1 m 54 s`, job `118,293 ms`)
- `BrewBotApp.Get.IntegrationTests` (filtered `--filter "GetScenario=sessions.progress|GetScenario=sessions.detail|GetScenario=sessions.list"`, `--no-build --no-restore -c Release`): **Passed: 13, Failed: 0, Skipped: 0, Total: 13** (`Duration: 1 s`, job `11,649 ms`), verified zero DB mutations and empty EF `ChangeTracker`.

## 6. Targeted Integration Policy & Limitations

- Followed `docs/decisions/2026-10-11-targeted-integration-tests.md`:
  - Ran the affected persistent GET scenarios (`sessions.progress`, plus regression scenarios `sessions.detail` and `sessions.list`) against read-only PostgreSQL fixture DB `inventory-history-v1` (no migrations/seeding).
  - `BrewBotApp.Postgres.IntegrationTests` compiled cleanly with zero warnings/errors; live execution of mutating PostgreSQL write suites is deferred per the targeted integration policy (no schema change, no explicit user request for mutating suites). Behavioral persistence, locking, 4-phase save sequencing, and Npgsql SQL translation for `BrewSessionProgressReadRepository` and `BrewSessionWriteRepository` are verified in `BrewSessionProgressReadRepositoryTests` and `BrewSessionWriteReplayTests`.

## 7. Cleanup & Stop Confirmation

- Zero temporary files left in the workspace; pre-existing unrelated local modifications and untracked files/directories (`AGENTS.md`, `GEMINI.md`, `docs/agent-collaboration.md`, `docs/planning/2026-10-07-roadmap.md`, `Calculators/`, `ExternalReview/`, `Label.jpg`, `transcriber/`, `external knowledge/`, `docs/architecture/2026-10-09-infrastructure-review.md`, `docs/planning/plan for updating roadmap.md`) were left completely untouched and excluded from staging and commit.
- All build and test commands stopped cleanly before commit.
