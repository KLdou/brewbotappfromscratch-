# Water Profiles & Water Treatment Calculations Plan (`WAT-01`–`WAT-09`)

> **Goal:** Implement Slice 4 (`WAT-01`–`WAT-09`) across `Application` and `Infrastructure`, register services in DI and existing PostgreSQL test fixtures, execute TDD (`RED -> GREEN`), verify targeted persistent GET scenarios, update `docs/agent-tools/`, and complete dual parallel Neon review before committing.

## Steps

1. **Design Spec & Implementation Plan**
   - Write `docs/superpowers/specs/2026-12-08-water-profiles-and-calculations-design.md` and this plan.
2. **Application Contracts & Helpers (`BrewBotApp.Application/WaterChemistry/`)**
   - Add command/query/result models in `Models/{Commands,Queries,Results}/`.
   - Add `IWaterProfileReadRepository`, `IWaterProfileWriteRepository`, `IWaterCalculationReadRepository`.
   - Add `IWaterProfileQueries`, `IWaterProfileCommands`, `IWaterCalculationQueries` and initial `NotImplementedException` scaffolds.
   - Add pure helpers: `WaterProfileChemistryEvaluator`, `WaterProfileValidation`, `WaterProfileRequestHashWriter`, `WaterProfileCreateRequestHash`, `WaterProfileUpdateRequestHash`, `WaterProfileArchiveRequestHash`, `WaterSaltInventoryClassifier`.
3. **Behavioral Unit Tests & RED Confirmation**
   - Add `WaterProfileQueriesTests.cs`, `WaterProfileCommandsTests.cs`, `WaterCalculationQueriesTests.cs` in `BrewBotApp.Application.Tests/WaterChemistry/`.
   - Run filtered tests and record real behavioral RED failures.
4. **Implement Application Services (GREEN)**
   - Implement `WaterProfileQueries`, `WaterProfileCommands`, `WaterCalculationQueries`.
   - Verify `BrewBotApp.Application.Tests` passes for all `WaterChemistry` tests.
5. **Implement Infrastructure Repositories & DI**
   - Add `WaterWriteLocks`, `WaterProfileAuditSnapshots`, `WaterProfileReadRepository`, `WaterProfileWriteRepository`, `WaterCalculationReadRepository`.
   - Register all services and repositories in `DependencyInjection.cs`, `PersistentGetFixture.cs`, and all 7 `Postgres.IntegrationTests/Commands/*DatabaseTests.cs`.
6. **Infrastructure, SQL Translation, Replay & Persistent GET Tests**
   - Add `WaterChemistryRegistrationTests.cs`, `WaterProfileReadRepositoryTests.cs`, `WaterCalculationReadRepositoryTests.cs`, `WaterProfileWriteReplayTests.cs`.
   - Add `WaterProfileReadTests.cs` and `WaterCalculationReadTests.cs` in `BrewBotApp.Get.IntegrationTests/Queries/`.
7. **Agent Tools Documentation**
   - Add `docs/agent-tools/water/profiles.md` and `docs/agent-tools/water/calculations.md`.
   - Update `docs/agent-tools/README.md`.
8. **Style, Single Release Build, Parallel Test Execution & Report**
   - Run `dotnet format style ... --diagnostics IDE0011 IDE0009 IDE1006`, `dotnet csharpier format server`, `--verify-no-changes`, `dotnet csharpier check server`, and `git diff --check`.
   - Single `dotnet build server/BrewBotApp.slnx -c Release -m` (`0 Warning(s), 0 Error(s)`).
   - Run `BrewBotApp.Application.Tests`, `BrewBotApp.Infrastructure.Tests`, and targeted `BrewBotApp.Get.IntegrationTests` concurrently via `Start-Job`.
   - Save report to `docs/superpowers/reports/2026-12-08-water-profiles-and-calculations-antigravity.md`.
9. **Dual Parallel Neon Review & Focused Commit**
   - Run independent parallel `Code Reviewer` and `Logical & Plan/Spec Compliance Auditor` subagents (`research`, `Model: "inherit"`).
   - Fix any valid findings, re-verify style/build/tests, update report, and commit with `feat(water): implement water profiles and water treatment calculations (WAT-01..WAT-09)`.
