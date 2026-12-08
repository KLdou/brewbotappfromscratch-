# Measurement Devices Design (`MES-10`, `MES-11`, `MES-12`)

**Date:** 2026-12-08  
**Branch:** `feat/application`  
**Workstream:** Application & Infrastructure Slice 2 (Measurement Devices)

## 1. Scope & Intent Coverage

- **In Scope:**
  - `MES-12` Queries (`IMeasurementDeviceQueries` / `MeasurementDeviceQueries` / `IMeasurementDeviceReadRepository` / `MeasurementDeviceReadRepository`):
    - `ListDevicesAsync(MeasurementDeviceListQuery)` -> `QueryResult<MeasurementDevicePage>`
    - `GetDeviceDetailsAsync(MeasurementDeviceDetailsQuery)` -> `QueryResult<MeasurementDeviceDetails>`
  - `MES-10` Create command (`IMeasurementDeviceCommands.CreateDeviceAsync`):
    - Mode A (`EquipmentId == null`): atomically create owned `Equipment(Kind = "MeasuringDevice")` and linked `MeasurementDevice` in a single `IUnitOfWork` transaction.
    - Mode B (`EquipmentId != null`): attach a new `MeasurementDevice` row to an existing active owned `Equipment(Kind = "MeasuringDevice")` without an existing `MeasurementDevice` row.
  - `MES-11` Update command (`IMeasurementDeviceCommands.UpdateDeviceAsync`):
    - Idempotent, concurrency-checked partial update (`ExpectedConcurrencyVersion`) of `Kind`, `RawOffset`, `OffsetUnit`, `CalibrationTemperatureC`, `WortCorrectionFactor`, and `Notes`.
  - Targeted persistent GET verification on scenarios `measurement_device.list` and `measurement_device.detail`.
- **Out of Scope:**
  - `MES-13` archiving a standalone `MeasurementDevice` independently (`?` post-v1 intent; archiving the parent `Equipment` via `IEquipmentCommands.ArchiveEquipmentAsync` already exists).
  - `MES-01`..`MES-09` brew measurements and calibration calculations (separate later slice).
  - Database schema changes, EF migrations, or persistent GET fixture changes.

## 2. Authoritative References

- [System Architecture Specification](../../requirements/ai_first_homebrewing_architecture_spec.md) (§45 `MeasurementDevice`)
- [User Command Catalog](../../planning/2026-10-09-user-command-catalog.md) (`MES-10`..`MES-12`)
- [Equipment & Water Schema Module](../../architecture/schema/modules/03-equipment-water.md) (`measurement_device`, `equipment`)
- [Identity Schema Module](../../architecture/schema/modules/01-identity.md) (`user_settings.default_density_device_id`)
- [Targeted Integration Policy](../../decisions/2026-10-11-targeted-integration-tests.md)

## 3. Data & Validation Contracts

### 3.1 Vocabularies & Bounds
- `MeasurementDevice.Kind`: `"Hydrometer"`, `"Refractometer"`, `"PhMeter"`, `"Thermometer"`, `"Other"` (case-insensitive input canonicalization; persisted canonical PascalCase).
- Parent `Equipment.OperationalStatus` (Mode A creation / query filter): `"Unknown"`, `"Serviceable"`, `"Faulty"`, `"Maintenance"`.
- `RawOffset`: nullable `decimal` in `[-999999999999.999999, 999999999999.999999]`, rounded to 6 decimal places (`MidpointRounding.AwayFromZero`).
- `OffsetUnit`: nullable `string`, trimmed non-empty `1..64` chars without `'\0'` (`ck_measurement_device_value_offset_unit`).
- **Paired offset invariant (Write commands):**
  - On `CreateDeviceAsync`: `RawOffset` and `OffsetUnit` must either **both be null** or **both be non-null**. Mismatches fail with `CommandFailureKind.InvalidRequest` on `"OffsetUnit"` (when `RawOffset` is set without `OffsetUnit`) or `"RawOffset"` (when `OffsetUnit` is set without `RawOffset`).
  - On `UpdateDeviceAsync`: whenever `RawOffset.IsSpecified || OffsetUnit.IsSpecified`, the merged post-patch `(nextRawOffset, nextOffsetUnit)` pair must satisfy the same paired invariant.
  - On **Read queries (`MES-12`)**: stored DB values are projected faithfully without mutating or failing on pre-existing fixture data (e.g., `(0m, null)` in read fixtures).
- `CalibrationTemperatureC`: nullable `decimal` in `[-273.15, 999999999999.999999]`, rounded to 6 decimal places. Values `< -273.15` fail with `InvalidRequest("CalibrationTemperatureC")`.
- `WortCorrectionFactor`: nullable `decimal` strictly `> 0` and `<= 999999999999.999999`, rounded to 6 decimal places (rejected as `InvalidRequest("WortCorrectionFactor")` if raw or rounded `<= 0`). `MeasurementDeviceAuditSnapshots` accepts `>= 0` when replaying updates over pre-existing DB rows matching `ck_measurement_device_value_wort_correction_factor`.
- `Notes`: nullable `string`, whitespace-only normalizes to `null`; trimmed `1..4000` chars without `'\0'`.
- Mode A equipment inputs (`Name`, `OperationalStatus`, `StatusNote`, `EquipmentNotes`):
  - `Name` required (`1..200`, no `'\0'`).
  - `OperationalStatus`: null or whitespace-only (without `'\0'`) defaults to `"Unknown"`, otherwise `TryCanonicalizeVocabulary`.
  - `StatusNote` (`1..1000`) and `EquipmentNotes` (`1..4000`) normalize whitespace-only input to `null` (rejecting `'\0'` or oversize text).
  - Mode B (`EquipmentId != null`) forbids `Name`, `OperationalStatus`, `StatusNote`, and `EquipmentNotes` (`InvalidRequest` on the first non-null parameter) to avoid ambiguous partial equipment edits.

### 3.2 Archive, Ownership, Concurrency & Default-Density-Device Guards
- Actor ownership (`UserId == actorContext.UserId`, non-empty) is enforced on every query and command. Missing actor -> `AuthenticationRequired`. Missing/archived `AppUserRow` -> `NotFound("UserId")` / `Conflict("UserId")` on writes.
- A `MeasurementDevice` is considered **active** only when BOTH `measurement_device.archived_at IS NULL` AND its parent `equipment.archived_at IS NULL`.
- `ListDevicesAsync` / `GetDeviceDetailsAsync` exclude rows where either `measurement_device.archived_at != null` or `equipment.archived_at != null` unless `IncludeArchived = true`.
- `CreateDeviceAsync` (Mode B):
  - Missing or foreign `EquipmentId` -> `NotFound("EquipmentId")`.
  - Archived `Equipment` (`equipment.archived_at != null`) -> `Conflict("EquipmentId")`.
  - Non-device equipment (`equipment.kind != "MeasuringDevice"`) -> `Conflict("EquipmentId")`.
  - Equipment already linked to any `MeasurementDevice` (active or archived, per `uq_measurement_device_equipment`) -> `Conflict("EquipmentId")` (also mapped defensively from PostgreSQL `23505` `uq_measurement_device_equipment`).
- `UpdateDeviceAsync`:
  - At least one patch field must have `IsSpecified == true`, else `InvalidRequest("command")`.
  - `Kind` patch cannot specify `Clear` / `null` (`InvalidRequest("Kind")`).
  - Missing or foreign `MeasurementDeviceId` -> `NotFound("MeasurementDeviceId")`.
  - Device archived or parent equipment archived -> `Conflict("MeasurementDeviceId")`.
  - Version mismatch (`ExpectedConcurrencyVersion != device.ConcurrencyVersion`) -> `Conflict("ExpectedConcurrencyVersion")`.
  - If `user_settings.default_density_device_id == device.Id` and the updated `Kind` differs from `device.Kind` (`!string.Equals(nextKind, device.Kind, StringComparison.Ordinal)`), fail with `Conflict("Kind")` so `user_settings.default_density_device_id` and `user_settings.density_method` stay consistent with the device's kind.

### 3.3 Persistence, Idempotency & Query Shape
- Read queries execute `.AsNoTracking()` with explicit `.Select(...)` joining `MeasurementDeviceRow` and `EquipmentRow` cleanly without querying `user_settings` (the persistent read-only `inventory-history-v1` role grants `SELECT` on `measurement_device` + `equipment`; `DefaultDensityDeviceId` is exposed via `IAccountQueries.GetProfileAsync`). Ordering + `Skip`/`Take` execute before DTO projection. Query budgets: `ListDevicesAsync <= 2 SELECT` (`COUNT` + `PAGE`, 1 `SELECT` when empty/beyond end), `GetDeviceDetailsAsync <= 1 SELECT`. Ordering: `UpdatedAt DESC, MeasurementDeviceId ASC`. `ChangeTracker` stays empty.
- Write commands execute inside `IUnitOfWork.BeginTransactionAsync`:
  - `InventoryWriteLocks.AcquireIdempotencyLockAsync` -> `InventoryOperationPersistence.LookupExistingOperationAsync` (early replay before owner lock).
  - On miss: `EquipmentWriteLocks.AcquireOwnerEquipmentLockAsync` (and when `UpdateDeviceAsync` changes `Kind`, or `AccountWriteRepository.UpdateSettingsAsync` sets `DefaultDensityDeviceId`, both acquire locks in the global deterministic order `AccountWriteLocks` -> `EquipmentWriteLocks` to prevent deadlocks and serialize cross-aggregate invariants), validate domain invariants, record `DomainOperationRow` (`Committed`) and `DomainAuditRow` snapshots (`"MeasurementDevice"` / `"MeasurementDeviceCreated"` or `"MeasurementDeviceUpdated"`; plus `"Equipment"` / `"EquipmentCreated"` when Mode A creates an equipment row).
  - `BrewBotDbContext.AdvanceConcurrencyVersions()` increments `ConcurrencyVersion` during `SaveChangesAsync()` when `UpdatedAt` is modified; audit snapshots record expected post-commit version `checked(device.ConcurrencyVersion + 1L)`.
