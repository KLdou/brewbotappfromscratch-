# Inventory Package Updates, Archiving, and Canonical Mapping Implementation Plan

> **For agentic workers:** Follow strict TDD (compiling scaffolds -> verified RED -> minimal implementation -> GREEN), respect Domain/Application/Infrastructure boundaries, keep existing code intact, and follow CSharpier + IDE0011/IDE0009/IDE1006 code style rules.

**Goal:** Implement `INV-09`–`INV-13` Application commands, Infrastructure repositories, DI registrations, unit/replay tests, compiled PostgreSQL integration tests, and future agent tool cards.

**Architecture:** Split responsibilities cleanly into `IInventoryPackageCommands` (`UpdatePackageAsync`, `ArchivePackageAsync`) backed by `IInventoryPackageWriteRepository`, and `IInventoryMappingCommands` (`MapPackageToCanonicalAsync`) backed by `IInventoryMappingRepository`. Reuse `InventoryWriteLocks`, `BrewBotDbContext.AdvanceConcurrencyVersions()`, `DomainOperationRow`, and `DomainAuditRow` JSON snapshots for immutable idempotent replay.

**Tech Stack:** .NET 10, C#, EF Core 10, Npgsql, xUnit.

**Spec:** [docs/superpowers/specs/2026-12-06-inventory-package-updates-design.md](../specs/2026-12-06-inventory-package-updates-design.md)

## Global Constraints

- Work only in `D:\Projects\brewbotappfromscratch` on `feat/application`; do not commit or stage, and preserve unrelated working-tree edits (`AGENTS.md`, `GEMINI.md`, `docs/agent-collaboration.md`, `Calculators/`, etc.).
- Four-space C# indentation, file-scoped namespaces, one main responsibility per file, braces on every control-flow body (`IDE0011`), `this.` on instance fields (`IDE0009`), lower camelCase private fields without `_` (`IDE1006`), `Nullable` enabled, `TreatWarningsAsErrors` enabled.
- All behavioral classes use interfaces and constructor DI; `IApplicationActorContext.UserId` is the sole owner authority.
- Do not modify database schema or existing `GET` read queries; do not execute mutating PostgreSQL tests (compile them as part of `server/BrewBotApp.slnx` per `docs/decisions/2026-10-11-targeted-integration-tests.md`).

---

## File Map

### Application (`server/src/BrewBotApp.Application/Inventory/`)
- **Create:**
  - `IInventoryPackageWriteRepository.cs`
  - `IInventoryMappingRepository.cs`
  - `Models/Commands/InventoryFieldPatch.cs`
  - `Models/Commands/UpdateInventoryPackageCommand.cs`
  - `Models/Commands/PreparedInventoryPackageUpdate.cs`
  - `Models/Commands/ArchiveInventoryPackageCommand.cs`
  - `Models/Commands/PreparedInventoryPackageArchive.cs`
  - `Models/Commands/MapInventoryPackageCanonicalCommand.cs`
  - `Models/Commands/PreparedInventoryPackageMapping.cs`
  - `Models/Results/UpdateInventoryPackageResult.cs`
  - `Models/Results/ArchiveInventoryPackageResult.cs`
  - `Models/Results/AffectedInventoryReservation.cs`
  - `Models/Results/MapInventoryPackageCanonicalResult.cs`
  - `Packages/IInventoryPackageCommands.cs`
  - `Packages/InventoryPackageCommands.cs`
  - `Packages/InventoryPackageUpdateRequestHash.cs`
  - `Packages/InventoryPackageArchiveRequestHash.cs`
  - `Mapping/IInventoryMappingCommands.cs`
  - `Mapping/InventoryMappingCommands.cs`
  - `Mapping/InventoryPackageMappingRequestHash.cs`

### Infrastructure (`server/src/BrewBotApp.Infrastructure/`)
- **Create:**
  - `Repositories/InventoryPackageWriteRepository.cs`
  - `Repositories/InventoryPackageUpdateAuditSnapshot.cs`
  - `Repositories/InventoryPackageArchiveAuditSnapshot.cs`
  - `Repositories/InventoryMappingRepository.cs`
  - `Repositories/InventoryMappingAuditSnapshot.cs`
- **Modify:**
  - `DependencyInjection.cs` (register `IInventoryPackageCommands`, `IInventoryMappingCommands`, `IInventoryPackageWriteRepository`, `IInventoryMappingRepository`)

### Tests (`server/tests/`)
- **Create:**
  - `BrewBotApp.Application.Tests/Inventory/InventoryPackageCommandsTests.cs`
  - `BrewBotApp.Application.Tests/Inventory/InventoryMappingCommandsTests.cs`
  - `BrewBotApp.Infrastructure.Tests/InventoryPackageWriteRegistrationTests.cs`
  - `BrewBotApp.Infrastructure.Tests/InventoryMappingRegistrationTests.cs`
  - `BrewBotApp.Infrastructure.Tests/Repositories/InventoryPackageWriteReplayTests.cs`
  - `BrewBotApp.Infrastructure.Tests/Repositories/InventoryMappingReplayTests.cs`
  - `BrewBotApp.Postgres.IntegrationTests/Commands/InventoryPackageUpdateDatabaseTests.cs`
  - `BrewBotApp.Postgres.IntegrationTests/Commands/InventoryPackageMappingDatabaseTests.cs`

### Agent Tool Catalog (`docs/agent-tools/`)
- **Create:**
  - `docs/agent-tools/inventory/package-updates.md` (`inventory_update_package`, `inventory_archive_package`)
  - `docs/agent-tools/inventory/package-mapping.md` (`inventory_map_package_canonical`)
- **Modify:**
  - `docs/agent-tools/README.md` (add the 3 scenarios to the catalog table)

---

## Execution Steps (TDD)

### Task 1: Compiling Scaffolds & Behavioral Tests (RED)
1. Create all Application interfaces, command/prepared/result models, and `NotImplementedException` scaffolds for `InventoryPackageCommands`, `InventoryMappingCommands`, `InventoryPackageWriteRepository`, `InventoryMappingRepository`, plus DI registrations in `DependencyInjection.cs`.
2. Write comprehensive tests covering:
   - **Validation & Normalization (`InventoryPackageCommandsTests`, `InventoryMappingCommandsTests`):**
     - Authentication failure (`Guid.Empty`) before command inspection; cancellation before auth.
     - Validation precedence (`command == null`, `IdempotencyKey` blank/NUL/>256 UTF-8 bytes, `PackageId == Guid.Empty`, empty patch for `Update`, `ExpectedConcurrencyVersion < 1`).
     - Property validation (`INV-09`): non-clearable `OriginalName`, whitespace/NUL strings, case-insensitive `IngredientKind` / `ExtractBasis` / `ConcentrationBasis`, `CropYear >= 1900`, `0..100` percents with 6-decimal rounding, `ColorEbc >= 0`, `DensityGPerMl > 0` (including underflow rounding to 0 and numeric overflow), stateless `ExtractPercent`+`ExtractBasis=Clear` and `ConcentrationPercent`+`ConcentrationBasis=Clear`.
     - Dates & opening (`INV-10`): case-insensitive `PackageState` (`Sealed`, `Open`, `Unknown`), rejecting `Clear` on `PackageState`, rejecting `OpenedOn` + `Sealed`/`Unknown` conflict, normalizing `BestBefore`/`PurchasedOn`/`OpenedOn`.
     - Milling (`INV-11`): case-insensitive `GrainState` (`Whole`, `Milled`), allowing `Clear` on `GrainState`, rejecting `MilledOn` + `Whole`/`Clear` conflict.
     - Archiving (`INV-12`): optional `Reason` trimming and `'\0'` rejection.
     - Mapping (`INV-13`): `CanonicalIngredientId == Guid.Empty` rejection.
     - Request hash stability and sensitivity (changing any specified vs cleared vs unchanged field changes hash; equivalent numeric scales e.g. `6.2000000m` vs `6.2m` or basis casing produce identical hash).
     - Repository owner/prepared forwarding and `CommitOutcomeUnknownException` propagation.
   - **Infrastructure Registration & Replay/Repository Behavior (`InventoryPackageWriteRegistrationTests`, `InventoryMappingRegistrationTests`, `InventoryPackageWriteReplayTests`, `InventoryMappingReplayTests`):**
     - DI scoping & resolution (`ValidateOnBuild = true, ValidateScopes = true`).
     - In-memory/SQLite or mock-connection EF `BrewBotDbContext` tests (matching `InventoryWasteReplayTests` pattern!) verifying:
       - `UpdatePackageAsync`: applying patches, preserving unpatched fields and `InitialAmount`/`InitialUnit`/`CurrentAmount`/`CanonicalIngredientId`, promoting `PackageState = 'Open'` on `OpenedOn`, clearing `OpenedOn` on `Sealed`/`Unknown`, promoting `GrainState = 'Milled'` on `MilledOn`, clearing `MilledOn` on `Whole`/`Clear`, post-patch `ExtractBasis`/`ConcentrationBasis` enforcement, rejecting missing/foreign/archived/stale/`long.MaxValue` version, idempotent replay ignoring later changes, corrupt audit snapshot returning `InvalidData`, idempotency conflict on hash/kind mismatch.
       - `ArchivePackageAsync`: rejecting non-zero `CurrentAmount` (`Conflict`), rejecting active `InventoryReservation` (`Conflict`), rejecting already archived (`Conflict`), rejecting stale version (`Conflict`), succeeding when `CurrentAmount == 0` and only `Released`/`Cancelled`/`Fulfilled` reservations exist, idempotent replay even after subsequent state changes, corrupt audit snapshot returning `InvalidData`.
       - `MapPackageToCanonicalAsync`: rejecting unknown/inactive canonical (`NotFound`), rejecting missing/foreign/archived/stale version, rejecting mapping to same current canonical (`Conflict`), initial mapping `null -> X` and re-mapping `X -> Y` updating `package.CanonicalIngredientId` and `package.IngredientKind` while preserving `OriginalName` and physical properties, creating `InventoryMappingEventRow` with `OldCanonicalId`/`NewCanonicalId`, updating `BrewIngredientUsageRow.CanonicalIngredientId` without modifying `BrewUsageRevisionRow` snapshots, keeping active `InventoryReservationRow` rows untouched and returning them in `AffectedReservations`, idempotent replay returning identical snapshot even after later usage/reservation changes, corrupt audit snapshot returning `InvalidData`.
   - **PostgreSQL Database Tests (`InventoryPackageUpdateDatabaseTests`, `InventoryPackageMappingDatabaseTests`):**
     - Compile against `OwnedPersistenceFixture` covering live PostgreSQL persistence, advisory lock ordering, concurrency version increments, `uq_domain_operation_idempotency`, `BrewIngredientUsage` updates with untouched `BrewUsageRevision`, and active reservations. (Compiled only, not executed.)
3. Run `dotnet build server/BrewBotApp.slnx -c Release -m` and run the new tests in `BrewBotApp.Application.Tests` and `BrewBotApp.Infrastructure.Tests` with `--no-build --no-restore` to confirm real behavioral **RED** failures (`NotImplementedException`).

### Task 2: Implementation & Tool Catalog (GREEN)
1. Implement `InventoryPackageCommands`, `InventoryPackageUpdateRequestHash`, `InventoryPackageArchiveRequestHash`, `InventoryMappingCommands`, `InventoryPackageMappingRequestHash`.
2. Implement `InventoryPackageWriteRepository`, `InventoryPackageUpdateAuditSnapshot`, `InventoryPackageArchiveAuditSnapshot`, `InventoryMappingRepository`, `InventoryMappingAuditSnapshot`.
3. Add tool cards `docs/agent-tools/inventory/package-updates.md` and `docs/agent-tools/inventory/package-mapping.md`, and register all 3 scenarios in `docs/agent-tools/README.md`.

### Task 3: Formatting, Style, Build & Tests
Run in order:
```powershell
dotnet tool restore
dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore
dotnet csharpier format server
powershell -NoProfile -NonInteractive -File scripts/check-code-style.ps1
dotnet csharpier check server
dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --verify-no-changes --no-restore
dotnet build server/BrewBotApp.slnx -c Release -m
dotnet test server/tests/BrewBotApp.Application.Tests/BrewBotApp.Application.Tests.csproj -c Release -f net10.0 --no-build --no-restore --filter 'FullyQualifiedName~Inventory' -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0
dotnet test server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj -c Release -f net10.0 --no-build --no-restore --filter 'FullyQualifiedName~Inventory' -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0
git diff --check
```
*(Note: `scripts/check-code-style.ps1` runs `dotnet csharpier check .` which currently flags pre-existing formatting in root `Calculators/`; verify zero findings outside `Calculators/` and verify `dotnet csharpier check server` exits 0.)*
