# Equipment Commands, Occupancy & Plan Matching Design (`EQP-03`–`EQP-09`)

- **Date:** 2026-12-08
- **Scope:** Equipment lifecycle commands (`IEquipmentCommands`: create, update/status, set powers, archive), open occupancy queries (`IEquipmentOccupancyQueries`), plan suitability matching (`IEquipmentMatchingQueries`), Infrastructure repositories, DI registrations, unit/replay tests, compiled PostgreSQL integration tests, and agent tool catalog cards.
- **Out of Scope:** Measurement device CRUD/queries (`MES-10`–`MES-12`, next slice), `EquipmentPerformance` (`EQP-10`–`EQP-11`), database schema changes, migrations, persistent GET fixture changes, and running mutating PostgreSQL tests (compiled only per [targeted integration policy](../../decisions/2026-10-11-targeted-integration-tests.md)).

## Authoritative Decisions & Sources

- [Requirements Spec](../../requirements/ai_first_homebrewing_architecture_spec.md) (§§31–34: Equipment, Equipment fields, Equipment performance learning, Equipment adaptation)
- [Product Clarifications](../../decisions/2026-10-07-product-clarifications.md) (Occupancy & technical state separation)
- [Equipment & Water Schema Module](../../architecture/schema/modules/03-equipment-water.md) (`equipment`, `equipment_power`, `measurement_device`)
- [Brewing Schema Module](../../architecture/schema/modules/06-brewing.md) (`brew_equipment_use`, `brew_session`)
- [User Command Catalog](../../planning/2026-10-09-user-command-catalog.md) (`EQP-03`–`EQP-09`)
- [Equipment Queries Design](../../superpowers/specs/2026-10-13-equipment-queries-design.md) (`IEquipmentQueries`, closed vocabularies, DTOs)

## Architecture & Contracts

### 1. Equipment Commands (`IEquipmentCommands` — `EQP-03`, `EQP-04`, `EQP-05`, `EQP-06`, `EQP-08`)

Backed by `IEquipmentWriteRepository` (`EquipmentWriteRepository` in Infrastructure) using `IUnitOfWork` transactions, sequential advisory locks (`InventoryWriteLocks.AcquireIdempotencyLockAsync` -> `EquipmentWriteLocks.AcquireOwnerEquipmentLockAsync`), `DomainOperationRow`, and `DomainAuditRow` JSONB `schemaVersion: 1` snapshots for immutable replay.

- **`CreateEquipmentAsync(CreateEquipmentCommand, CancellationToken)` (`EQP-03`):**
  - Validates `Kind` (required, closed vocabulary), `Name` (required, trimmed `1..200`, no `'\0'`), `OperationalStatus` (optional -> defaults to `"Unknown"`), `StatusNote` (optional `1..1000`), non-negative 6dp `numeric(18,6)` volume/boil-off decimals (`0m` preserved), consistent volume bounds (`WorkingMinMl <= WorkingRecommendedMl <= WorkingMaxMl <= CapacityMl` and `FermentationMaxMl <= CapacityMl`), `Notes` (optional `1..4000`), and `PowerWatts` (optional, `<= 50` entries, each `>= 1`, no duplicates, sorted ascending).
  - Creates `EquipmentRow` (`ConcurrencyVersion = 1L`) and optional `EquipmentPowerRow` items (`ConcurrencyVersion = 1L`).
  - Returns `CreateEquipmentResult(Guid OperationId, EquipmentDetails Equipment, DateTimeOffset CommittedAt, bool WasReplayed)`.
- **`UpdateEquipmentAsync(UpdateEquipmentCommand, CancellationToken)` (`EQP-04`, `EQP-06`):**
  - Uses `EquipmentFieldPatch<T>` (`Unchanged`, `Clear`, `Set`). At least one patch must be specified. `Name` and `OperationalStatus` are non-clearable; all other fields are clearable.
  - Validates stateless bounds in Application and merged effective volume bounds in Infrastructure against live row state before persisting.
  - Changing `OperationalStatus` or `StatusNote` never closes open `BrewEquipmentUseRow` intervals.
  - Even on a no-op patch, `UpdatedAt` is marked modified so `BrewBotDbContext.AdvanceConcurrencyVersions()` advances `ConcurrencyVersion`.
  - Returns `UpdateEquipmentResult(Guid OperationId, EquipmentDetails Equipment, DateTimeOffset CommittedAt, bool WasReplayed)`.
- **`SetEquipmentPowersAsync(SetEquipmentPowersCommand, CancellationToken)` (`EQP-05`):**
  - Atomically reconciles active `EquipmentPowerRow` entries for the equipment (`PowerWatts` required non-null, may be empty `[]`, `<= 50` items, each `>= 1`, no duplicates, sorted ascending):
    - Keeps existing active rows matching target wattages unchanged.
    - Reactivates archived rows matching target wattages (`ArchivedAt = null`, `UpdatedAt = committedAt`, advancing row `ConcurrencyVersion`).
    - Inserts new rows for absent wattages (`ConcurrencyVersion = 1L`).
    - Soft-archives omitted active rows (`ArchivedAt = committedAt`, `UpdatedAt = committedAt`) without hard deletion.
    - Advances parent `EquipmentRow.UpdatedAt` and `ConcurrencyVersion`.
  - Returns `SetEquipmentPowersResult(Guid OperationId, Guid EquipmentId, long EquipmentConcurrencyVersion, DateTimeOffset UpdatedAt, IReadOnlyList<EquipmentPower> Powers, DateTimeOffset CommittedAt, bool WasReplayed)`.
- **`ArchiveEquipmentAsync(ArchiveEquipmentCommand, CancellationToken)` (`EQP-08`):**
  - Soft-archives `EquipmentRow` (`ArchivedAt = committedAt`, `UpdatedAt = committedAt`, version advance) without closing open `BrewEquipmentUseRow` intervals or cascading to child rows / user settings.
  - Captures open `BrewEquipmentUseRow` intervals (`EndedAt == null`) into `ActiveOccupancies` (`IReadOnlyList<EquipmentOccupancySummary>`) and records them in `DomainAuditRow`.
  - Returns `ArchiveEquipmentResult(Guid OperationId, Guid EquipmentId, string Kind, string Name, DateTimeOffset ArchivedAt, long ConcurrencyVersion, IReadOnlyList<EquipmentOccupancySummary> ActiveOccupancies, DateTimeOffset CommittedAt, bool WasReplayed)`.

### 2. Equipment Occupancy Query (`IEquipmentOccupancyQueries` — `EQP-07`)

- **`ListOccupancyAsync(EquipmentOccupancyQuery, CancellationToken)`:**
  - `EquipmentOccupancyQuery(Guid? EquipmentId = null, string? Kind = null, bool IncludeArchivedEquipment = true, int Offset = 0, int Limit = 50)`
  - Uses `IQueryAccessService.CheckAccess` and `IQueryRequestValidator.ValidatePagination`.
  - Queries open `BrewEquipmentUseRow` (`UserId == ownerId && EndedAt == null`) joined with `EquipmentRow` and `BrewSessionRow`, ordered `StartedAt ASC, Id ASC`, `<= 2 SELECT`.
  - Returns `QueryResult<EquipmentOccupancyPage>`.

### 3. Equipment Matching Query (`IEquipmentMatchingQueries` — `EQP-09`)

- **`MatchEquipmentAsync(EquipmentMatchQuery, CancellationToken)`:**
  - `EquipmentMatchQuery(string? Kind = null, decimal? MashTotalVolumeWithGrainMl = null, decimal? PreBoilMl = null, decimal? PostBoilHotMl = null, decimal? PostBoilMl = null, decimal? IntoFermenterMl = null, int? MinimumPowerWatts = null, bool IncludeUnserviceable = true)`
  - Requires at least one volume checkpoint or `MinimumPowerWatts` (`>= 1`).
  - Loads active (`ArchivedAt == null`) owned equipment (+ active powers + open occupancies) via `IEquipmentMatchingRepository` in `<= 2 SELECT`.
  - Evaluates each candidate in pure Application code (`EquipmentMatchEvaluator`) with cross-kind volume separation:
    - `Fermenter` equipment is evaluated strictly on `IntoFermenterMl` (`FermentationMaxMl ?? WorkingMaxMl ?? CapacityMl`), never against kettle/mash checkpoints; boil/mash-only queries flag fermenters with `HasUnknownLimits`.
    - Non-fermenter equipment evaluates kettle/mash checkpoints (`WorkingMaxMl ?? CapacityMl`, `WorkingMinMl`, `WorkingRecommendedMl`); `IntoFermenterMl` applies when `FermentationMaxMl` is set or no kettle/mash checkpoints were queried.
    - Delegates positive limits to `IBrewVolumeAndEquipmentCalculator.CheckEquipmentConstraints`, handles `0m` limits explicitly, avoids emitting `KettleRecommendedVolumeExceeded` alongside `KettleCapacityExceeded` when `WorkingRecommendedMl == 0m`, signals `InconsistentEquipmentLimits` + `HasUnknownLimits` if persisted bounds fail calculator validation (falling back without `RecommendedWorkingMl`), keeps `UnknownEquipmentLimits` / `UnknownPowerLevels` non-blocking, surfaces `Unknown` status and active occupancies as warnings, marks `Faulty`/`Maintenance` as `Unserviceable`, and ranks deterministically.
