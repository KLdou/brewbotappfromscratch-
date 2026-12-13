# Implementation Plan: Slice 7A — BrewSession Start, Metadata, Step Lifecycle, Example D Timing & Progress

**Date:** 2026-12-11
**Design Spec:** [2026-12-11-brew-session-start-steps-and-progress-design.md](../specs/2026-12-11-brew-session-start-steps-and-progress-design.md)
**Branch:** `feat/application`

## Tasks

1. **Application Contracts, Validation, Hashes, Scheduler & Stubs (`server/src/BrewBotApp.Application/BrewSessions/`)**
   - `BrewSessionValidation.cs`, `BrewSessionRequestHashWriter.cs`, `BrewSessionStepScheduler.cs`
   - Query/Command/Result models: `BrewSessionProgressQuery.cs`, `BrewSessionFieldPatch.cs`, `StartBrewSessionCommand.cs`, `UpdateBrewSessionMetadataCommand.cs`, `StartBrewSessionStepCommand.cs`, `CompleteBrewSessionStepCommand.cs`, `ReportBrewTemperatureReachedCommand.cs`, `CorrectBrewSessionStepTimingCommand.cs`, `Prepared*.cs`, `BrewSessionStepProgressItem.cs`, `BrewSessionProgress.cs`, `BrewSessionEventSummary.cs`, `StartBrewSessionResult.cs`, `UpdateBrewSessionMetadataResult.cs`, `BrewSessionStepTransitionResult.cs`
   - Request hashes (`Commands/BrewSession*RequestHash.cs`)
   - Repository interfaces (`IBrewSessionProgressReadRepository.cs`, `IBrewSessionWriteRepository.cs`)
   - Service interfaces & RED stubs (`IBrewSessionProgressQueries.cs`/`BrewSessionProgressQueries.cs`, `IBrewSessionLifecycleCommands.cs`/`BrewSessionLifecycleCommands.cs`, `IBrewSessionStepCommands.cs`/`BrewSessionStepCommands.cs`)

2. **Application TDD RED -> GREEN (`server/tests/BrewBotApp.Application.Tests/BrewSessions/`)**
   - `BrewSessionStepSchedulerTests.cs`, `BrewSessionProgressQueriesTests.cs`, `BrewSessionLifecycleCommandsTests.cs`, `BrewSessionStepCommandsTests.cs`
   - Run filtered `Application.Tests` to record **RED** (`NotImplementedException`).
   - Implement Application services & scheduler, re-run to confirm **GREEN**.

3. **Infrastructure Implementation (`server/src/BrewBotApp.Infrastructure/`)**
   - `Repositories/BrewSessionWriteLocks.cs`
   - `Repositories/BrewSessionAuditSnapshots.cs`
   - `Repositories/BrewSessionProgressReadRepository.cs`
   - `Repositories/BrewSessionWriteRepository.cs`
   - Register in `DependencyInjection.cs`, `PersistentGetFixture.cs`, and the 7 `BrewBotApp.Postgres.IntegrationTests` setups.

4. **Infrastructure, Replay & Targeted GET Tests**
   - `BrewBotApp.Infrastructure.Tests/BrewSessions/BrewSessionSlice7ARegistrationTests.cs`
   - `BrewBotApp.Infrastructure.Tests/Repositories/BrewSessionProgressReadRepositoryTests.cs`
   - `BrewBotApp.Infrastructure.Tests/Repositories/BrewSessionWriteReplayTests.cs`
   - `BrewBotApp.Get.IntegrationTests/Queries/BrewSessionProgressReadTests.cs` (`[Trait("GetScenario", "sessions.progress")]`)

5. **Agent Tool Documentation (`docs/agent-tools/`)**
   - Create `docs/agent-tools/sessions/lifecycle-and-steps.md` (all 7 tools with examples, validations, errors, no `userId`).
   - Update `docs/agent-tools/README.md`.

6. **Style, Build, Tests & Dual Neon Review Hand-back**
   - Run formatting/style checks, single Release build (`-m`), and concurrent tests (`Application.Tests`, `Infrastructure.Tests`, targeted `Get.IntegrationTests`).
   - Call `enter_plan_mode` for mandatory dual parallel Neon reviews prior to final fixes, report, and commit.
