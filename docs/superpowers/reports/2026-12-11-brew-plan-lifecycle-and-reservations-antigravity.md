# Slice 6B Report: BrewPlan Lifecycle, Scheduling, Reservations, Coverage & Retry (PLN-05, PLN-11..PLN-13, PLN-15..PLN-17, ArchivePlan)

**Date:** 2026-12-11
**Branch:** `feat/application`
**Executor:** Antigravity (solo mode)
**Logical CPUs:** `16`

## 1. Assignment & Scope

Implemented and verified Application and Infrastructure vertical slice **6B**, completing Stage 1 of Section 8 (Planning & Reservations):
- `PLN-11`: Read-only ingredient coverage & shortfall projection (`IBrewPlanReservationQueries.GetPlanCoverageAsync`)
- `PLN-13`: Read-only plan reservations & optional event history (`IBrewPlanReservationQueries.GetPlanReservationsAsync`)
- `PLN-05`, `PLN-16`: Plan scheduling & overdue rescheduling (`Unscheduled`, `Date`, `Instant` with `UserSettings.TimeZone` resolution) (`IBrewPlanLifecycleCommands.SchedulePlanAsync`)
- `PLN-12`: Atomic `Draft -> Planned` confirmation & reservation allocation with non-blocking shortfalls (`IBrewPlanLifecycleCommands.ConfirmPlanAsync`)
- `PLN-15`, `PLN-16`: Unstarted plan cancellation & active reservation release (`IBrewPlanLifecycleCommands.CancelPlanAsync`)
- `PLN-17`: Cloning a `Cancelled` plan into a new independent `Draft` (`IBrewPlanLifecycleCommands.RetryPlanAsync`)
- Lifecycle archival: `Draft`, `Cancelled`, or `Completed` plan archival (`IBrewPlanLifecycleCommands.ArchivePlanAsync`, rejecting `Planned` and `Started`)

Explicit exclusions (deferred to later stages): `PLN-14`, `PLN-18`..`PLN-21`, and `BRE-01` (Section 9 / Slice 7).

## 2. TDD & Verification Cycle

1. **Application & Infrastructure Coverage:** Authored contracts, validators, canonical request hashes (`BrewPlanScheduleRequestHash`, `BrewPlanConfirmRequestHash`, `BrewPlanCancelRequestHash`, `BrewPlanRetryRequestHash`, `BrewPlanArchiveRequestHash`), `BrewPlanReservationQueries`, `BrewPlanLifecycleCommands`, `BrewPlanReservationReadRepository`, `BrewPlanLifecycleWriteRepository`, and `BrewPlanAuditSnapshots` extensions.
2. **Pre-review Baseline:** Initial build (`0` warnings / `0` errors), formatting (`dotnet format style` + `dotnet csharpier check server`), and targeted Slice 6B tests (`Application.Tests`: 8/8, `Infrastructure.Tests`: 14/14, `Get.IntegrationTests`: 2/2) passed cleanly.
3. **Post-review Hardening & Full Suite:** After fixing all findings from the dual parallel Neon reviews and expanding unit/repository tests, re-ran formatting, single Release build, and full concurrent test suites across all projects.

## 3. Changed & Added Files

### Documentation & Specifications
- `docs/superpowers/specs/2026-12-09-brew-plan-lifecycle-and-reservations-design.md`
- `docs/superpowers/plans/2026-12-09-brew-plan-lifecycle-and-reservations.md`
- `docs/agent-tools/plans/lifecycle-and-reservations.md`
- `docs/agent-tools/README.md` (added 7 tool rows under `Планы варки` and updated status notes)
- `docs/superpowers/reports/2026-12-11-brew-plan-lifecycle-and-reservations-antigravity.md` (this report)

### Application (`server/src/BrewBotApp.Application/BrewPlans/`)
- `BrewPlanRequestHashWriter.cs`, `BrewPlanValidation.cs`, `IBrewPlanLifecycleWriteRepository.cs`, `IBrewPlanReservationReadRepository.cs`
- `Queries/`: `IBrewPlanReservationQueries.cs`, `BrewPlanReservationQueries.cs`
- `Commands/`: `IBrewPlanLifecycleCommands.cs`, `BrewPlanLifecycleCommands.cs`, `BrewPlanScheduleRequestHash.cs`, `BrewPlanConfirmRequestHash.cs`, `BrewPlanCancelRequestHash.cs`, `BrewPlanRetryRequestHash.cs`, `BrewPlanArchiveRequestHash.cs`
- `Models/Queries/`: `BrewPlanCoverageQuery.cs`, `BrewPlanReservationsQuery.cs`
- `Models/Commands/`: `ScheduleBrewPlanCommand.cs`, `ConfirmBrewPlanCommand.cs`, `CancelBrewPlanCommand.cs`, `RetryBrewPlanCommand.cs`, `ArchiveBrewPlanCommand.cs`, `PreparedScheduleBrewPlan.cs`, `PreparedConfirmBrewPlan.cs`, `PreparedCancelBrewPlan.cs`, `PreparedRetryBrewPlan.cs`, `PreparedArchiveBrewPlan.cs`
- `Models/Results/`: `BrewPlanCoverage.cs`, `BrewPlanIngredientCoverageLine.cs`, `BrewPlanReservationsDetails.cs`, `BrewPlanReservationItem.cs`, `BrewPlanReservationEventItem.cs`, `ScheduleBrewPlanResult.cs`, `ConfirmBrewPlanResult.cs`, `CancelBrewPlanResult.cs`, `RetryBrewPlanResult.cs`, `ArchiveBrewPlanResult.cs`

### Infrastructure (`server/src/BrewBotApp.Infrastructure/`)
- `DependencyInjection.cs` (registered `IBrewPlanReservationQueries`, `IBrewPlanLifecycleCommands`, `IBrewPlanReservationReadRepository`, `IBrewPlanLifecycleWriteRepository`)
- `Repositories/`: `BrewPlanAuditSnapshots.cs`, `BrewPlanWriteRepository.cs`, `BrewPlanReservationReadRepository.cs`, `BrewPlanLifecycleWriteRepository.cs`

### Tests (`server/tests/`)
- `BrewBotApp.Application.Tests/BrewPlans/`: `BrewPlanReservationQueriesTests.cs`, `BrewPlanLifecycleCommandsTests.cs`
- `BrewBotApp.Infrastructure.Tests/BrewPlans/`: `BrewPlanLifecycleRegistrationTests.cs`
- `BrewBotApp.Infrastructure.Tests/Repositories/`: `BrewPlanReservationReadRepositoryTests.cs`, `BrewPlanLifecycleWriteReplayTests.cs`
- `BrewBotApp.Get.IntegrationTests/`: `PersistentGetFixture.cs`, `Queries/BrewPlanReservationReadTests.cs`
- `BrewBotApp.Postgres.IntegrationTests/Commands/`: updated scoped DI fixture registrations across all 7 existing database test suites (`AccountDatabaseTests.cs`, `EquipmentAndDeviceDatabaseTests.cs`, `InventoryBalanceDatabaseTests.cs`, `InventoryPackageMappingDatabaseTests.cs`, `InventoryPackageUpdateDatabaseTests.cs`, `InventoryReceiptDatabaseTests.cs`, `InventoryWasteDatabaseTests.cs`)

## 4. Dual Parallel Neon Review & Fixes Applied

Two independent `research` subagents (`Model: "inherit"`) reviewed all Slice 6B code, tests, schema alignment, and documentation prior to commit:
- **Code Reviewer (`5ca9faf8`):** `0 CRITICAL`, `4 MAJOR`, `5 MINOR`
- **Plan & Spec Auditor (`08fd18a9`):** `0 CRITICAL`, `3 MAJOR`, `6 MINOR`

### Fixes Implemented from Reviews
1. **`GetPlanCoverageAsync` `INV-13` canonical/unmapped pool coupling & single-pass accumulation (`MAJOR` / `M-1`, `MINOR #2`):** Added `extraCanonicalIds` and sibling package loading in `BrewPlanReservationReadRepository.GetPlanCoverageAsync`, replaced 4 redundant O(N×M) LINQ scans with single-pass `thisPlanReservedByCanonical`/`thisPlanReservedByPackage` accumulation, coupled `ReservedByOtherPlansAmount`, `FreeStockAmount`, sequential Draft deduction (including `Math.Truncate` for `"each"`), and backing shortfall across `INV-13`-mapped unmapped packages and canonical lines.
2. **`ConfirmPlanAsync` post-allocation `FreeStockAmount` & `INV-13` consistency (`MAJOR` / `M-2`):** Aligned `otherPlansReserved` for `INV-13`-mapped packages in `BrewPlanLifecycleWriteRepository.ConfirmPlanAsync` and added a second pass after the allocation loop to finalize `FreeStockAmount` across all coverage lines so `ConfirmBrewPlanResult.Coverage` matches an immediate `GetPlanCoverageAsync` call.
3. **Cumulative multi-line `PhysicalBackingShortfallAmount` (`MAJOR` / `m-4`):** Updated `GetPlanCoverageAsync` to track remaining physical backing cumulatively in `Position ASC, Id ASC` order across active lines sharing a canonical pool or package, and updated Design Spec §2.4 accordingly.
4. **`Fulfilled` reservation with `FulfilledAmount < RequiredAmount` (`MAJOR` / `M-3`):** Treated `Status == "Fulfilled"` (and `FulfilledAmount >= RequiredAmount`) lines in `GetPlanCoverageAsync` as `ShortfallAmount = 0m` and `PhysicalBackingShortfallAmount = 0m` without deducting from Draft remaining free stock.
5. **Repository query projection, existence check, and `ChangeTracker` hygiene (`MINOR #1`, `#3`, `#4`, `m-3`, `m-5`):** Added `.Select(p => new { p.Id, p.OriginalName })` projection and unioned `activeReservations` canonical IDs in `CancelPlanAsync`; switched `ConfirmPlanAsync` existing-reservation guard from `CountAsync` to `AnyAsync`; validated `CurrentRevision` existence and tracked-ingredient identity invariants prior to mutating `planRow` or adding `DomainOperationRow` in `SchedulePlanAsync`, `ConfirmPlanAsync`, and `ArchivePlanAsync`.
6. **Agent-tools catalog completeness & expanded test coverage (`m-2`, `MINOR #5`, `m-6`):** Added model descriptions, `BrewPlanReservationEventItem` fields/link, `CancellationToken` semantics, exact `InvalidRequest`/`InvalidData` field lists, whitespace `notes` fallback note on `brew_plan_retry`, and concrete examples for all 7 tools in `docs/agent-tools/plans/lifecycle-and-reservations.md`. Expanded Application tests (boundary/null/hash sensitivity across all 5 commands), ReadRepository tests (`INV-13` coupling, cumulative multi-line backing shortfall, partial `Fulfilled`, archived/revision guards, empty-array `.ToQueryString()`), and WriteReplay tests (post-confirm `FreeStockAmount`, fractional `"each"` truncation, archived unmapped package, 0-ingredient plan, advisory lock SQL call order assertions, and full status/concurrency/ownership guards).
7. **Intentional Plan Task 3 note (`m-1`):** Kept cloning/DTO sharing via `internal` methods on `BrewPlanWriteRepository` rather than extracting `BrewPlanPersistenceHelpers.cs` to avoid unnecessary churn in already-committed Slice 6A code.

## 5. Verification Results

### Code Style & Formatting
- `dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --verify-no-changes --no-restore` -> exited `0`
- `dotnet csharpier check server` -> `Checked 1221 files in 3742ms`, exited `0`
- `git diff --check` -> exited `0`
- *(Note: `scripts/check-code-style.ps1` invokes `dotnet csharpier check .` which scans the pre-existing untracked `Calculators/` folder excluded from our scope; `server/` passed both `dotnet format style` and `dotnet csharpier check server` cleanly.)*

### Single Release Build
- `dotnet build server/BrewBotApp.slnx -c Release -m` -> Build succeeded (`0 Warning(s)`, `0 Error(s)`, `Time Elapsed 00:00:24.75`, all 10 projects built including `BrewBotApp.Postgres.IntegrationTests`).

### Concurrent Test Runs (`LogicalCPUs=16`, `-- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`)
Total concurrent wall-clock time (`TOTAL_CONCURRENT_MS`): **129,642 ms** (`129.64 s`)
- `BrewBotApp.Application.Tests` (`--no-build --no-restore -c Release`): **Passed: 842, Failed: 0, Skipped: 0, Total: 842** (`Duration: 591 ms`)
- `BrewBotApp.Infrastructure.Tests` (`--no-build --no-restore -c Release`): **Passed: 2276, Failed: 0, Skipped: 0, Total: 2276** (`Duration: 2 m`)
- `BrewBotApp.Get.IntegrationTests` (filtered `--filter "GetScenario=plans.coverage|GetScenario=plans.reservations|GetScenario=plans.adaptation|GetScenario=plans.substitution|GetScenario=plans.list|GetScenario=plans.detail|GetScenario=plans.resources"`, `--no-build --no-restore -c Release`): **Passed: 29, Failed: 0, Skipped: 0, Total: 29** (`Duration: 8 s`), verified zero DB mutations and empty EF `ChangeTracker`.

## 6. Targeted Integration Policy & Limitations

- Followed `docs/decisions/2026-10-11-targeted-integration-tests.md`:
  - Ran affected persistent GET scenarios (`plans.coverage`, `plans.reservations`, plus existing `plans.*` regression checks) against read-only fixture DB `inventory-history-v1` (no migrations/seeding).
  - Live PostgreSQL execution of `BrewPlanReservationReadRepository.GetPlanReservationsAsync` with `IncludeEvents = true` is deferred because the `inventory-history-v1` reader role lacks `GRANT SELECT` on `brew.reservation_event`; the `IncludeEvents = true` projection and Npgsql SQL translation are verified via fake-UoW tests and `.ToQueryString()` in `BrewPlanReservationReadRepositoryTests`.
  - Mutating/round-trip PostgreSQL tests (`BrewPlanLifecycleWriteRepository`) are compiled in `BrewBotApp.Postgres.IntegrationTests` and verified via `CapturingUnitOfWork` / `TrackedBrewPlanUnitOfWork` (`SuppressSaveChangesInterceptor` + `SuppressLockCommandInterceptor`) in `BrewPlanLifecycleWriteReplayTests`, with live PostgreSQL mutating execution deferred per the targeted integration policy (no schema change, no explicit user request for mutating suites).

## 7. Cleanup & Stop Confirmation

- Zero temporary files created or left behind; pre-existing unrelated local modifications/untracked files were left untouched and excluded from staging.
- All build and test commands stopped cleanly before commit.
