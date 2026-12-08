# Recipe Preview, Creation, Revisions, Metadata & Archival Plan (`REC-06`–`REC-10`)

> **Goal:** Implement Slice 5 (`REC-06`–`REC-10`) across `Application` and `Infrastructure`, register services in DI and existing PostgreSQL test fixtures, execute TDD (`RED -> GREEN`), verify targeted persistent GET scenarios, update `docs/agent-tools/`, and complete dual parallel Neon review before committing.

## Steps

1. **Design Spec & Implementation Plan**
   - Write `docs/superpowers/specs/2026-12-08-recipe-preview-and-commands-design.md` and this plan.
2. **Existing Read Contract & DbContext Prerequisites**
   - Add `long ConcurrencyVersion` to `RecipeMetadata`, project it in `RecipeRepository.GetVersionAsync`, update `RecipeQueriesTests.cs` & `RecipeDetailReadTests.cs`, and document it in `docs/agent-tools/recipes/list-details.md`.
   - Add `internal IDisposable SuppressConcurrencyVersionAdvance()` to `BrewBotDbContext`.
3. **Application Contracts & Helpers (`BrewBotApp.Application/Recipes/`)**
   - Add command/query/result models and `RecipeFieldPatch<T>` under `Models/{Commands,Queries,Results}/`.
   - Add `IRecipePreviewReadRepository`, `IRecipeWriteRepository`, `IRecipePreviewQueries`, `IRecipeCommands`, and initial `NotImplementedException` scaffolds.
   - Add `RecipeValidation`, `RecipeRequestHashWriter`, and per-command request hash helpers (`RecipeCreateRequestHash`, `RecipeCreateRevisionRequestHash`, `RecipeUpdateMetadataRequestHash`, `RecipeArchiveRequestHash`).
4. **Behavioral Unit Tests & RED Confirmation**
   - Add `RecipePreviewQueriesTests.cs` and `RecipeCommandsTests.cs` in `BrewBotApp.Application.Tests/Recipes/`.
   - Run filtered tests and record real behavioral RED failures.
5. **Implement Application Services (GREEN)**
   - Implement `RecipePreviewQueries` (`REC-06`) and `RecipeCommands` (`REC-07`–`REC-10`).
   - Verify all `BrewBotApp.Application.Tests` pass.
6. **Implement Infrastructure Repositories & DI**
   - Add `RecipeWriteLocks`, `RecipeAuditSnapshots`, `RecipePreviewReadRepository`, `RecipeWriteRepository`.
   - Register services and repositories in `DependencyInjection.cs`, `PersistentGetFixture.cs`, and all 7 `Postgres.IntegrationTests/Commands/*DatabaseTests.cs`.
7. **Infrastructure, SQL Translation, Replay & Persistent GET Tests**
   - Add `RecipeRegistrationTests.cs`, `RecipePreviewReadRepositoryTests.cs`, and `RecipeWriteReplayTests.cs`.
   - Add `RecipePreviewReadTests.cs` in `BrewBotApp.Get.IntegrationTests/Queries/` (`recipes.preview`).
8. **Agent Tools Documentation & Slice Report**
   - Create `docs/agent-tools/recipes/preview-and-commands.md` and update `docs/agent-tools/README.md`.
   - Write `docs/superpowers/reports/2026-12-08-recipe-preview-and-commands-antigravity.md`.
9. **Style, Single Release Build & Parallel Tests**
   - Run `dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore`, `dotnet csharpier format server`, `--verify-no-changes`, `dotnet csharpier check server`, and `git diff --check`.
   - Single `dotnet build server/BrewBotApp.slnx -c Release -m` (`0 Warning(s), 0 Error(s)`).
   - Run `BrewBotApp.Application.Tests`, `BrewBotApp.Infrastructure.Tests`, and filtered `BrewBotApp.Get.IntegrationTests` (`recipes.preview|recipes.detail`) concurrently via `Start-Job`.
10. **Dual Parallel Neon Review & Focused Commit**
    - Run independent parallel `Code Reviewer` and `Logical & Plan/Spec Compliance Auditor` subagents (`research`, `Model: "inherit"`).
    - Fix all valid findings, re-verify style/build/tests, update report, and commit with `feat(recipes): implement recipe preview, creation, revisions, metadata and archival (REC-06..REC-10)`.
