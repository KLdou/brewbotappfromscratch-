# Account Profile & User Settings Implementation Plan (`ACC-02`–`ACC-08`)

> **For agentic workers:** Follow strict TDD (compiling scaffolds -> verified RED -> minimal implementation -> GREEN), respect Domain/Application/Infrastructure boundaries, keep existing code intact, and follow CSharpier + IDE0011/IDE0009/IDE1006 code style rules.

- **Goal:** Implement `ACC-02` (`IAccountQueries.GetProfileAsync`) and `ACC-03`–`ACC-08` (`IAccountCommands.UpdateProfileAsync`, `IAccountCommands.UpdateSettingsAsync`), Infrastructure repositories, DI registrations, unit/replay tests, compiled PostgreSQL integration tests, and agent tool catalog cards.
- **Architecture:** Split read and write contracts into `IAccountQueries` / `IAccountReadRepository` and `IAccountCommands` / `IAccountWriteRepository`, reusing `IQueryAccessService`, `IApplicationActorContext`, `InventoryWriteLocks.AcquireIdempotencyLockAsync`, `AccountWriteLocks.AcquireOwnerAccountLockAsync`, `BrewBotDbContext.AdvanceConcurrencyVersions()`, `DomainOperationRow`, and `DomainAuditRow`.
- **Tech Stack:** .NET 10, C#, EF Core 10, Npgsql, xUnit.
- **Spec:** [docs/superpowers/specs/2026-12-06-account-profile-settings-design.md](../specs/2026-12-06-account-profile-settings-design.md)

## Global Constraints

- Work only in `D:\Projects\brewbotappfromscratch` on `feat/application`; do not commit or stage, and preserve unrelated working-tree edits.
- Four-space C# indentation, file-scoped namespaces, one main responsibility per file, braces on every control-flow body (`IDE0011`), `this.` on instance fields (`IDE0009`), lower camelCase private fields without `_` (`IDE1006`), `Nullable` enabled, `TreatWarningsAsErrors` enabled.
- All behavioral classes use interfaces and constructor DI; `IQueryAccessService.CheckAccess` / `IApplicationActorContext.UserId` is the sole owner authority.
- Do not modify database schema, migrations, or persistent GET fixtures; do not run `BrewBotApp.Postgres.IntegrationTests` or `BrewBotApp.Get.IntegrationTests` (`user_settings` is not yet in `inventory-history-fixtures.manifest.json`, and mutating PostgreSQL write checks stay compiled-only and deferred per `docs/decisions/2026-10-11-targeted-integration-tests.md`).

## File Map

### Application (`server/src/BrewBotApp.Application/Account/`)
- `IAccountReadRepository.cs`
- `IAccountWriteRepository.cs`
- `AccountCommandValidation.cs`
- `AccountRequestHashWriter.cs`
- `Models/Commands/AccountFieldPatch.cs`
- `Models/Commands/UpdateAccountProfileCommand.cs`
- `Models/Commands/PreparedAccountProfileUpdate.cs`
- `Models/Commands/UpdateAccountSettingsCommand.cs`
- `Models/Commands/PreparedAccountSettingsUpdate.cs`
- `Models/Results/AccountDensityDeviceSummary.cs`
- `Models/Results/AccountSettingsDetails.cs`
- `Models/Results/AccountProfileDetails.cs`
- `Models/Results/UpdateAccountProfileResult.cs`
- `Models/Results/UpdateAccountSettingsResult.cs`
- `Queries/IAccountQueries.cs`
- `Queries/AccountQueries.cs`
- `Commands/IAccountCommands.cs`
- `Commands/AccountCommands.cs`
- `Commands/AccountProfileUpdateRequestHash.cs`
- `Commands/AccountSettingsUpdateRequestHash.cs`

### Infrastructure (`server/src/BrewBotApp.Infrastructure/`)
- `Repositories/AccountWriteLocks.cs`
- `Repositories/AccountReadRepository.cs`
- `Repositories/AccountProfileAuditSnapshot.cs`
- `Repositories/AccountSettingsAuditSnapshot.cs`
- `Repositories/AccountWriteRepository.cs`
- Modify `DependencyInjection.cs` (register `IAccountQueries`, `IAccountCommands`, `IAccountReadRepository`, `IAccountWriteRepository`)

### Tests (`server/tests/`)
- `BrewBotApp.Application.Tests/Account/AccountQueriesTests.cs`
- `BrewBotApp.Application.Tests/Account/AccountCommandsTests.cs`
- `BrewBotApp.Infrastructure.Tests/AccountRegistrationTests.cs`
- `BrewBotApp.Infrastructure.Tests/Repositories/AccountReadRepositoryTests.cs`
- `BrewBotApp.Infrastructure.Tests/Repositories/AccountWriteReplayTests.cs`
- `BrewBotApp.Postgres.IntegrationTests/Commands/AccountDatabaseTests.cs` (compiled only)
- Modify `BrewBotApp.Get.IntegrationTests/PersistentGetFixture.cs` & `BrewBotApp.Postgres.IntegrationTests/Commands/*DatabaseTests.cs` (DI registrations)

### Agent Tool Catalog (`docs/agent-tools/`)
- `docs/agent-tools/account/profile-settings.md` (`account_get_profile`, `account_update_profile`, `account_update_settings`)
- Modify `docs/agent-tools/README.md`

## Execution Steps (TDD)

1. **Task 1 (RED):** Create all Application interfaces, command/result models, DI wiring, and `NotImplementedException` scaffolds + comprehensive unit, replay, and compiled database tests; build once and confirm real `NotImplementedException` RED failures.
2. **Task 2 (GREEN):** Implement `AccountQueries`, `AccountCommands`, validation/hash helpers, `AccountWriteLocks`, `AccountReadRepository`, audit snapshots, `AccountWriteRepository`, and agent tool catalog cards.
3. **Task 3 (Verification):** Run formatting (`dotnet format style` + `dotnet csharpier format/check`), single Release build (`-m`), concurrent `Application.Tests` + `Infrastructure.Tests`, `git diff --check`, write report at `docs/superpowers/reports/2026-12-06-account-profile-settings-antigravity.md`, and hand back via `enter_plan_mode` for independent review before committing.
