# Implementation Plan: Slice 6B — BrewPlan Lifecycle, Scheduling, Reservations, Coverage & Retry

**Date:** 2026-12-09
**Design Spec:** [2026-12-09-brew-plan-lifecycle-and-reservations-design.md](../specs/2026-12-09-brew-plan-lifecycle-and-reservations-design.md)
**Branch:** `feat/application`

## Tasks

1. **Application Contracts & Validation (`server/src/BrewBotApp.Application/BrewPlans/`)**
   - Read models & repositories:
     - `IBrewPlanReservationReadRepository.cs`
     - `IBrewPlanLifecycleWriteRepository.cs`
     - Query models: `BrewPlanCoverageQuery.cs`, `BrewPlanReservationsQuery.cs`
     - Result models: `BrewPlanCoverage.cs`, `BrewPlanIngredientCoverageLine.cs`, `BrewPlanReservationsDetails.cs`, `BrewPlanReservationItem.cs`, `BrewPlanReservationEventItem.cs`, `ScheduleBrewPlanResult.cs`, `ConfirmBrewPlanResult.cs`, `CancelBrewPlanResult.cs`, `RetryBrewPlanResult.cs`, `ArchiveBrewPlanResult.cs`
     - Command models: `ScheduleBrewPlanCommand.cs`, `ConfirmBrewPlanCommand.cs`, `CancelBrewPlanCommand.cs`, `RetryBrewPlanCommand.cs`, `ArchiveBrewPlanCommand.cs`, and `Prepared*` records
   - Request hash builders:
     - `BrewPlanScheduleRequestHash.cs`, `BrewPlanConfirmRequestHash.cs`, `BrewPlanCancelRequestHash.cs`, `BrewPlanRetryRequestHash.cs`, `BrewPlanArchiveRequestHash.cs`
   - Validation helpers in `BrewPlanValidation.cs` (schedule precision/date/instant/IANA timezone validation, optional reason validation).
   - Service interfaces & stub implementations (throwing `NotImplementedException` for TDD RED):
     - `Queries/IBrewPlanReservationQueries.cs`, `Queries/BrewPlanReservationQueries.cs`
     - `Commands/IBrewPlanLifecycleCommands.cs`, `Commands/BrewPlanLifecycleCommands.cs`

2. **Application TDD RED -> GREEN (`server/tests/BrewBotApp.Application.Tests/BrewPlans/`)**
   - Author `BrewPlanReservationQueriesTests.cs` and `BrewPlanLifecycleCommandsTests.cs` covering auth, validation, ownership, boundary/negative cases, schedule precision rules, reservation coverage math, and idempotent/prepared repository calls.
   - Run filtered Application tests to record **RED** (`NotImplementedException` failures).
   - Implement `BrewPlanReservationQueries.cs` and `BrewPlanLifecycleCommands.cs`, then re-run to confirm **GREEN**.

3. **Infrastructure Implementation (`server/src/BrewBotApp.Infrastructure/`)**
   - Extract shared internal plan-persistence helpers (`BrewPlanPersistenceHelpers.cs`) from `BrewPlanWriteRepository` so 6A and 6B share revision/ingredient/step/equipment/water cloning and DTO projection without duplication.
   - Extend `BrewPlanAuditSnapshots.cs` with `PlanScheduled`, `PlanConfirmed`, `PlanCancelled`, `PlanRetried`, and `PlanArchived` audit snapshot writers/parsers.
   - Implement `Repositories/BrewPlanReservationReadRepository.cs` (`GetPlanCoverageAsync`, `GetPlanReservationsAsync` with `IncludeEvents = false` default so `inventory-history-v1` works without `reservation_event` SELECT, and `Build*Queryable` internal methods for `.ToQueryString()` SQL translation verification).
   - Implement `Repositories/BrewPlanLifecycleWriteRepository.cs` (`SchedulePlanAsync`, `ConfirmPlanAsync`, `CancelPlanAsync`, `RetryPlanAsync`, `ArchivePlanAsync`) with strict lock ordering (`IdempotencyLock` -> `OwnerStockLock` -> `OwnerPlanLock`), tracked single `+1` `ConcurrencyVersion` updates, 5-phase `RetryPlanAsync` insert, and full idempotency replay.
   - Register `IBrewPlanReservationQueries`, `IBrewPlanLifecycleCommands`, `IBrewPlanReservationReadRepository`, and `IBrewPlanLifecycleWriteRepository` in `DependencyInjection.cs`, `PersistentGetFixture.cs`, and the 7 `BrewBotApp.Postgres.IntegrationTests` DI setups.

4. **Infrastructure & Targeted GET Tests**
   - `BrewBotApp.Infrastructure.Tests/BrewPlans/BrewPlanLifecycleRegistrationTests.cs`
   - `BrewBotApp.Infrastructure.Tests/Repositories/BrewPlanReservationReadRepositoryTests.cs` (SQL translation `.ToQueryString()` + sequential coverage/unmapped/shortfall/event behavior)
   - `BrewBotApp.Infrastructure.Tests/Repositories/BrewPlanLifecycleWriteReplayTests.cs` (confirm allocation/shortfall/each-truncation/unmapped, cancel reservation release, schedule/overdue reschedule, retry 5-phase, archive guards, replay/conflict/corrupt audit, tracked `+1` concurrency checks)
   - `BrewBotApp.Get.IntegrationTests/Queries/BrewPlanReservationReadTests.cs` (`plans.coverage`, `plans.reservations` against `inventory-history-v1`)

5. **Agent Tool Documentation (`docs/agent-tools/`)**
   - Create `docs/agent-tools/plans/lifecycle-and-reservations.md` documenting all 7 tools (`brew_plan_get_coverage`, `brew_plan_get_reservations`, `brew_plan_schedule`, `brew_plan_confirm`, `brew_plan_cancel`, `brew_plan_retry`, `brew_plan_archive`), exact DTOs, arguments (no `userId`), validations, errors, and examples.
   - Update `docs/agent-tools/README.md`.

6. **Dual Independent Review, Formatting, Build, Tests & Commit**
   - Run 2 parallel `research` subagents (`Model: "inherit"`): Code Reviewer and Plan/Spec Compliance Auditor.
   - Fix any findings, run `dotnet format style` / `dotnet csharpier` / `git diff --check`, single `dotnet build server/BrewBotApp.slnx -c Release -m`, concurrent test runs (`LogicalCPUs`, `--no-build --no-restore`), write report `docs/superpowers/reports/2026-12-09-brew-plan-lifecycle-and-reservations-antigravity.md`, and make a focused Conventional Commit.
