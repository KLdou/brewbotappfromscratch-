# Implementation Plan: BrewPlan Adaptation Preview, Draft Commands, Equipment/Water Selection & Substitutions (`PLN-01`, `PLN-02`, `PLN-06`–`PLN-10`)

> **Goal:** Implement Slice 6A across `BrewBotApp.Application`, `BrewBotApp.Infrastructure`, DI registrations (`DependencyInjection.cs`, `PersistentGetFixture.cs`, 7 `Postgres.IntegrationTests/Commands/*DatabaseTests.cs`), unit/SQL-translation/replay/targeted-GET tests, `docs/agent-tools/`, and complete dual parallel Neon review before committing.

## Steps

1. **Design Spec & Implementation Plan**
   - Write `docs/superpowers/specs/2026-12-09-brew-plan-draft-and-adaptation-design.md` and this plan.
2. **Application Contracts, Validation, Hashing & Scaffolds (`BrewBotApp.Application/BrewPlans/`)**
   - Add `BrewPlanValidation`, `BrewPlanFieldPatch<T>`, `BrewPlanRequestHashWriter`, and per-command request hash helpers (`BrewPlanCreateDraftRequestHash`, `BrewPlanUpdateDraftRequestHash`, `BrewPlanSetEquipmentRequestHash`, `BrewPlanSetWaterRequestHash`, `BrewPlanApplySubstitutionRequestHash`).
   - Add query/command/prepared/result models under `Models/{Queries,Commands,Results}/`.
   - Add `IBrewPlanAdaptationReadRepository`, `IBrewPlanWriteRepository`, `IBrewPlanAdaptationQueries`, `IBrewPlanDraftCommands`, and initial `NotImplementedException` scaffolds in `BrewPlanAdaptationQueries` and `BrewPlanDraftCommands`.
3. **Behavioral Unit Tests & RED Confirmation**
   - Add `BrewPlanAdaptationQueriesTests.cs` (`PLN-01`, `PLN-09`) and `BrewPlanDraftCommandsTests.cs` (`PLN-02`, `PLN-06`, `PLN-07`, `PLN-08`, `PLN-10`) in `BrewBotApp.Application.Tests/BrewPlans/`.
   - Run filtered tests and record real behavioral RED failures.
4. **Implement Application Services (GREEN)**
   - Implement `BrewPlanAdaptationQueries` and `BrewPlanDraftCommands`.
   - Verify filtered and full `BrewBotApp.Application.Tests` pass.
5. **Implement Infrastructure Repositories & DI**
   - Add `BrewPlanWriteLocks`, `BrewPlanAuditSnapshots`, `BrewPlanAdaptationReadRepository`, `BrewPlanWriteRepository`.
   - Register services and repositories in `DependencyInjection.cs`, `PersistentGetFixture.cs`, and all 7 `Postgres.IntegrationTests/Commands/*DatabaseTests.cs`.
6. **Infrastructure, SQL Translation, Replay & Persistent GET Tests**
   - Add `BrewPlanDraftRegistrationTests.cs`, `BrewPlanAdaptationReadRepositoryTests.cs`, and `BrewPlanWriteReplayTests.cs`.
   - Add `BrewPlanAdaptationReadTests.cs` in `BrewBotApp.Get.IntegrationTests/Queries/` (`plans.adaptation`, `plans.substitution`).
7. **Agent Tools Documentation & Slice Report**
   - Create `docs/agent-tools/plans/adaptation-and-draft.md` and update `docs/agent-tools/README.md`.
   - Write `docs/superpowers/reports/2026-12-09-brew-plan-draft-and-adaptation-antigravity.md`.
8. **Style, Single Release Build & Parallel Tests**
   - Run `dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore`, `dotnet csharpier format server`, `--verify-no-changes`, `dotnet csharpier check server`, and `git diff --check`.
   - Single `dotnet build server/BrewBotApp.slnx -c Release -m` (`0 Warning(s), 0 Error(s)`).
   - Run `BrewBotApp.Application.Tests`, `BrewBotApp.Infrastructure.Tests`, and filtered `BrewBotApp.Get.IntegrationTests` (`plans.adaptation|plans.substitution|plans.list|plans.detail|plans.resources`) concurrently via `Start-Job`.
9. **Dual Parallel Neon Review & Focused Commit**
   - Run independent parallel `Code Reviewer` and `Logical & Plan/Spec Compliance Auditor` subagents (`research`, `Model: "inherit"`).
   - Fix all valid findings, re-verify style/build/tests, update report, and commit with `feat(plans): implement brew plan adaptation preview, draft commands, equipment/water selection, and substitutions (PLN-01, PLN-02, PLN-06..PLN-10)`.
