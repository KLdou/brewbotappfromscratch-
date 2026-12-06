# Inventory Package Updates, Archiving, and Canonical Mapping Design (`INV-09`–`INV-13`)

- **Date:** 2026-12-06
- **Scope:** Application commands, Infrastructure repositories, DI wiring, unit/replay tests, compiled PostgreSQL integration specs, and agent tool catalog cards for `INV-09`, `INV-10`, `INV-11`, `INV-12`, and `INV-13`.
- **Out of Scope:** `INV-14` (expiring/open query), `INV-15` (package matching/substitutions), `INV-16`–`INV-23` (`?` intents), database schema changes, runtime AI/HTTP adapters, and running mutating PostgreSQL tests (compiled only per [targeted integration policy](../../decisions/2026-10-11-targeted-integration-tests.md)).

## Authoritative Decisions & Sources

- [Inventory schema module](../../architecture/schema/modules/05-inventory.md)
- [Identity & domain_operation schema module](../../architecture/schema/modules/01-identity.md)
- [Product clarifications](../../decisions/2026-10-07-product-clarifications.md)
- [User command catalog](../../planning/2026-10-09-user-command-catalog.md)
- User decisions recorded 2026-12-06:
  1. Scope for this slice is `INV-09`–`INV-13`.
  2. `UpdatePackageAsync` (`INV-09`–`INV-11`) uses explicit patch semantics (`Unchanged` / `Set` / `Clear`) for properties, dates, storage location, opening state, and milling state, including correcting `Milled` back to `Whole`.
  3. `ArchivePackageAsync` (`INV-12`) allows archiving only when `CurrentAmount == 0` and no `Active` `InventoryReservation` references the package; otherwise returns `Conflict(PackageId)`.
  4. `MapPackageToCanonicalAsync` (`INV-13`) supports both initial mapping (`null -> X`) and re-mapping (`X -> Y`), records `InventoryMappingEvent`, updates `BrewIngredientUsage.CanonicalIngredientId` without modifying `BrewUsageRevision` snapshots, and keeps active package-pinned reservations intact while returning them in the result.

## Architecture & Contracts

### 1. `IInventoryPackageCommands` (`BrewBotApp.Application.Inventory.Packages`)

Backed by `IInventoryPackageWriteRepository` (`InventoryPackageWriteRepository` in Infrastructure).

#### `UpdatePackageAsync(UpdateInventoryPackageCommand command, CancellationToken cancellationToken = default)`
Covers `INV-09`, `INV-10`, `INV-11`:
- Uses `InventoryFieldPatch<T>` (`Unchanged`, `Set(value)`, `Clear`) so omitted fields remain untouched and nullable fields can be explicitly cleared.
- **Required fields:** `IdempotencyKey`, `PackageId`, `ExpectedConcurrencyVersion` (`>= 1`). At least one patch field must have `IsSpecified == true`, otherwise `InvalidRequest("command")`.
- **Properties (`INV-09`):**
  - `OriginalName` (`InventoryFieldPatch<string>`): non-nullable; `Clear` or whitespace/NUL rejected as `InvalidRequest`. Trimmed.
  - `IngredientKind` (`InventoryFieldPatch<string>`): nullable; when non-null, normalized case-insensitively against `Malt`, `Hop`, `Yeast`, `WaterAddition`, `Adjunct`, `FiningOrProcessingAid`, `Other`.
  - `ManufacturerName`, `CountryOfOrigin`, `Form`, `StorageLocation`, `Notes` (`InventoryFieldPatch<string>`): nullable; non-null values cannot be whitespace or contain `'\0'` and are trimmed.
  - `CropYear` (`InventoryFieldPatch<int?>`): nullable; non-null must be `>= 1900`.
  - `AlphaAcidPercent`, `ExtractPercent`, `MoisturePercent`, `ConcentrationPercent` (`InventoryFieldPatch<decimal?>`): nullable; non-null rounded to 6 decimals (`MidpointRounding.AwayFromZero`) and validated `>= 0` and `<= 100`.
  - `ColorEbc` (`InventoryFieldPatch<decimal?>`): nullable; non-null rounded to 6 decimals, validated `>= 0` and `<= 999999999999.999999m`.
  - `DensityGPerMl` (`InventoryFieldPatch<decimal?>`): nullable; non-null rounded to 6 decimals, validated `> 0` (reject positive values rounding to 0) and `<= 999999999999.999999m`.
  - `ExtractBasis` (`InventoryFieldPatch<string>`): nullable; non-null normalized case-insensitively against `AsIs`, `DryBasis`, `Unknown`.
  - `ConcentrationBasis` (`InventoryFieldPatch<string>`): nullable; non-null normalized case-insensitively against `MassFraction`, `VolumeFraction`, `Unknown`.
- **Dates & opening state (`INV-10`):**
  - `PackageState` (`InventoryFieldPatch<string>`): non-nullable; `Clear` rejected as `InvalidRequest`; non-null normalized case-insensitively against `Sealed`, `Open`, `Unknown`.
  - `PurchasedOn`, `OpenedOn`, `BestBefore` (`InventoryFieldPatch<DateOnly?>`): nullable.
  - **Cross-field rule (`ck_inventory_item_open_date`):**
    - Explicit non-null `OpenedOn` with explicit `PackageState` of `Sealed` or `Unknown` -> `InvalidRequest(OpenedOn)`.
    - Explicit non-null `OpenedOn` without `PackageState` -> promotes `PackageState` to `Open`.
    - Explicit `PackageState` of `Sealed` or `Unknown` without explicit non-null `OpenedOn` -> sets `OpenedOn = null`.
- **Milling (`INV-11`):**
  - `GrainState` (`InventoryFieldPatch<string>`): nullable; non-null normalized case-insensitively against `Whole`, `Milled`.
  - `MilledOn` (`InventoryFieldPatch<DateOnly?>`): nullable.
  - **Cross-field rule:**
    - Explicit non-null `MilledOn` with explicit `GrainState = Whole` or `GrainState = Clear` -> `InvalidRequest(MilledOn)`.
    - Explicit non-null `MilledOn` without `GrainState` -> promotes `GrainState` to `Milled`.
    - Explicit `GrainState = Whole` or `Clear` without explicit non-null `MilledOn` -> sets `MilledOn = null`.
- **Basis invariants (`ck_inventory_item_extract_basis`, `ck_inventory_item_concentration_basis`):**
  - Stateless check rejects setting `ExtractPercent` (non-null) with `ExtractBasis = Clear` (same for `ConcentrationPercent`/`ConcentrationBasis`).
  - Repository post-patch check verifies resulting `ExtractPercent is null || ExtractBasis is not null` and `ConcentrationPercent is null || ConcentrationBasis is not null`, returning `InvalidRequest` for the basis field on violation.
- **Persistence & Replay:**
  - Rejects missing/foreign (`NotFound(PackageId)`), archived (`Conflict(PackageId)`), and stale/`long.MaxValue` version (`Conflict(ExpectedConcurrencyVersion)`).
  - Updates only changed/patched fields on `InventoryItemRow`, preserves `InitialAmount`, `InitialUnit`, `CurrentAmount`, `CanonicalIngredientId`, `ArchivedAt`.
  - Persists `DomainOperationRow` (`Kind = "UpdateInventoryPackage"`, `Status = "Committed"`) and `DomainAuditRow` (`EntityKind = "InventoryItem"`, `Action = "InventoryPackageUpdated"`, `Details` JSONB `schemaVersion: 1` containing the full committed `InventoryPackageDetails` snapshot for immutable replay).

#### `ArchivePackageAsync(ArchiveInventoryPackageCommand command, CancellationToken cancellationToken = default)`
Covers `INV-12`:
- **Inputs:** `IdempotencyKey`, `PackageId`, `ExpectedConcurrencyVersion`, `Reason?` (optional, trimmed if non-whitespace, reject `'\0'`).
- **Preconditions (after idempotency replay check and owner stock lock):**
  1. Package exists for owner -> else `NotFound(PackageId)`.
  2. `ArchivedAt is null` -> else `Conflict(PackageId)`.
  3. `ConcurrencyVersion < long.MaxValue && ConcurrencyVersion == ExpectedConcurrencyVersion` -> else `Conflict(ExpectedConcurrencyVersion)`.
  4. `CurrentAmount == 0m` -> else `Conflict(PackageId)`.
  5. No `InventoryReservationRow` for `ownerId` with `InventoryItemId == package.Id` and `Status == "Active"` (`ReservedAmount > 0` or any active status) -> else `Conflict(PackageId)`.
- **Persistence & Replay:**
  - Sets `package.ArchivedAt = committedAt`, writes `DomainOperationRow` (`Kind = "ArchiveInventoryPackage"`) and `DomainAuditRow` (`EntityKind = "InventoryItem"`, `Action = "InventoryPackageArchived"`, `Details` JSONB `schemaVersion: 1` with `archivedAt`, `reason`).
  - Returns `ArchiveInventoryPackageResult(OperationId, PackageId, ArchivedAt, PackageConcurrencyVersion, CommittedAt, WasReplayed)`.

### 2. `IInventoryMappingCommands` (`BrewBotApp.Application.Inventory.Mapping`)

Backed by `IInventoryMappingRepository` (`InventoryMappingRepository` in Infrastructure).

#### `MapPackageToCanonicalAsync(MapInventoryPackageCanonicalCommand command, CancellationToken cancellationToken = default)`
Covers `INV-13`:
- **Inputs:** `IdempotencyKey`, `PackageId`, `CanonicalIngredientId` (required, `!= Guid.Empty`), `ExpectedConcurrencyVersion`.
- **Preconditions (after idempotency replay check and owner stock lock):**
  1. Target `CanonicalIngredientRow` exists with `IsActive == true` -> else `NotFound(CanonicalIngredientId)`.
  2. Package exists for owner -> else `NotFound(PackageId)`.
  3. `ArchivedAt is null` -> else `Conflict(PackageId)`.
  4. `ConcurrencyVersion < long.MaxValue && ConcurrencyVersion == ExpectedConcurrencyVersion` -> else `Conflict(ExpectedConcurrencyVersion)`.
  5. `package.CanonicalIngredientId != command.CanonicalIngredientId` -> else `Conflict(CanonicalIngredientId)`.
- **Persistence & Replay:**
  - Keeps `OriginalName` and all physical properties intact.
  - Updates `package.CanonicalIngredientId = command.CanonicalIngredientId` and `package.IngredientKind = canonical.Kind` (preserving previous kind in audit JSON).
  - Adds `InventoryMappingEventRow` (`OldCanonicalId`, `NewCanonicalId`, `OperationId`, `CreatedAt`).
  - Loads owner's `BrewIngredientUsageRow` records with `InventoryItemId == package.Id` and updates `usage.CanonicalIngredientId = command.CanonicalIngredientId` where different. `BrewUsageRevisionRow.CanonicalAtUseId`, recipes, frozen plans, and stock balances remain untouched.
  - Queries owner's `InventoryReservationRow` records with `InventoryItemId == package.Id && Status == "Active"` without modifying or merging them, capturing them as `IReadOnlyList<AffectedInventoryReservation>`.
  - Persists `DomainOperationRow` (`Kind = "MapInventoryPackageCanonical"`) and `DomainAuditRow` (`EntityKind = "InventoryItem"`, `Action = "InventoryPackageCanonicalMapped"`, `Details` JSONB `schemaVersion: 1` capturing mapping event ID, previous/new canonical IDs & names, previous/resolved ingredient kinds, `updatedUsageCount`, and `affectedReservations` for immutable replay).

## Shared Infrastructure & Validation Mechanics

- **Concurrency & Locking:** All three operations acquire `InventoryWriteLocks.AcquireIdempotencyLockAsync` before `DomainOperationRow` lookup and `InventoryWriteLocks.AcquireOwnerStockLockAsync` before live reads/writes, following existing `InventoryReceiptRepository`, `InventoryBalanceRepository`, and `InventoryWasteRepository`.
- **Request Hashing:** Dedicated SHA-256 hash builders (`InventoryPackageUpdateRequestHash`, `InventoryPackageArchiveRequestHash`, `InventoryPackageMappingRequestHash`) using length-delimited invariant UTF-8 encoding (`<Kind>:v1`).
- **Validation Precedence:** `CancellationToken` -> `IApplicationActorContext.UserId` (`AuthenticationRequired`) -> `command != null` -> `IdempotencyKey` -> `PackageId` -> remaining command-specific fields -> `ExpectedConcurrencyVersion`.
- **Database Exceptions:** Map `DbUpdateConcurrencyException` to `Conflict(ExpectedConcurrencyVersion)` and `PostgresException` `uq_domain_operation_idempotency` unique violation to `Conflict(IdempotencyKey)`. Propagate `CommitOutcomeUnknownException` and `OperationCanceledException`.

## Verification Plan

- **TDD Cycle:** Write compiling interfaces/models/scaffolds + behavioral tests first, run tests for verified `RED` (`NotImplementedException`), implement, verify `GREEN`.
- **Formatting & Code Style:** `dotnet tool restore`, `dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore`, `dotnet csharpier format server`, `scripts/check-code-style.ps1` (zero findings outside pre-existing `Calculators/`), `dotnet csharpier check server`, `dotnet format style ... --verify-no-changes --no-restore`.
- **Build & Unit/Replay Tests:** `dotnet build server/BrewBotApp.slnx -c Release -m`, followed by concurrent `dotnet test --no-build --no-restore -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0` on `BrewBotApp.Application.Tests` and `BrewBotApp.Infrastructure.Tests`.
- **PostgreSQL Integration Tests:** Write comprehensive database specs in `BrewBotApp.Postgres.IntegrationTests/Commands/` (`InventoryPackageUpdateDatabaseTests.cs`, `InventoryPackageMappingDatabaseTests.cs`); compile them in the solution build, keeping live DB execution deferred per [targeted integration policy](../../decisions/2026-10-11-targeted-integration-tests.md).
- **Tool Catalog:** Add `docs/agent-tools/inventory/package-updates.md` (`inventory_update_package`, `inventory_archive_package`) and `docs/agent-tools/inventory/package-mapping.md` (`inventory_map_package_canonical`) and update [docs/agent-tools/README.md](../../agent-tools/README.md).
