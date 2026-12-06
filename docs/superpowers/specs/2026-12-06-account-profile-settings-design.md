# Account Profile & User Settings Design (`ACC-02`–`ACC-08`)

- **Date:** 2026-12-06
- **Scope:** Read-only profile/settings query (`IAccountQueries`), profile/settings write commands (`IAccountCommands`), Infrastructure repositories (`AccountReadRepository`, `AccountWriteRepository`), DI registrations, unit/replay tests, compiled PostgreSQL integration tests, and agent tool catalog cards for `ACC-02`–`ACC-08`.
- **Out of Scope:** `ACC-01` (Telegram Mini App entry), `ACC-09` (viewer session logout), `ACC-10`–`ACC-12` (external auth / taste preferences), database schema changes, migrations, and running mutating PostgreSQL tests (compiled only per [targeted integration policy](../../decisions/2026-10-11-targeted-integration-tests.md)).

## Authoritative Decisions & Sources

- [Identity & operations schema module](../../architecture/schema/modules/01-identity.md) (`app_user`, `user_settings`, `domain_operation`, `domain_audit`)
- [Equipment & water schema module](../../architecture/schema/modules/03-equipment-water.md) (`measurement_device`, `equipment`)
- [Product clarifications](../../decisions/2026-10-07-product-clarifications.md) (Units & default device rules; trusted actor context)
- [User command catalog](../../planning/2026-10-09-user-command-catalog.md) (`ACC-02`–`ACC-08`)

## Architecture & Contracts

### 1. `IAccountQueries` (`ACC-02`)

- **Method:** `GetProfileAsync(CancellationToken cancellationToken = default)` -> `Task<QueryResult<AccountProfileDetails>>`
- **Access & Ownership:** Uses `IQueryAccessService.CheckAccess(cancellationToken)`; owner comes strictly from the trusted actor context (`Guid.Empty` -> `AuthenticationRequired`).
- **Behavior:** Reads `AppUserRow` (`ArchivedAt == null`), optional `UserSettingsRow`, and optional joined `MeasurementDeviceRow` + `EquipmentRow` via `AsNoTracking()` explicit projection. Returns `QueryFailureKind.NotFound` if the user does not exist or is archived. Returns `Settings = null` if the user has not yet created settings.

### 2. `IAccountCommands` (`ACC-03`–`ACC-08`)

Backed by `IAccountWriteRepository` (`AccountWriteRepository` in Infrastructure) using `IUnitOfWork` transactions, sequential advisory locks (`InventoryWriteLocks.AcquireIdempotencyLockAsync` -> `AccountWriteLocks.AcquireOwnerAccountLockAsync`), `DomainOperationRow`, and `DomainAuditRow` JSONB `schemaVersion: 1` snapshots for immutable replay.

#### `UpdateProfileAsync(UpdateAccountProfileCommand command, CancellationToken cancellationToken = default)` (`ACC-03`)
- **Inputs:** `IdempotencyKey`, `ExpectedConcurrencyVersion` (`>= 1`), `DisplayName` (`AccountFieldPatch<string>`, required to be specified; supports `Set` trimmed `<= 200` chars without `'\0'` or whitespace-only, and `Clear` -> `null`).
- **Preconditions:** `AppUserRow` exists (`NotFound("UserId")`), `ArchivedAt == null` (`Conflict("UserId")`), `ConcurrencyVersion < long.MaxValue && ConcurrencyVersion == ExpectedConcurrencyVersion` (`Conflict("ExpectedConcurrencyVersion")`).
- **Audit & Replay:** `DomainOperationRow` (`Kind = "UpdateAccountProfile"`), `DomainAuditRow` (`EntityKind = "AppUser"`, `EntityId = ownerId`, `Action = "AccountProfileUpdated"`). Marks `UpdatedAt` modified even on no-op patch so `BrewBotDbContext.AdvanceConcurrencyVersions()` preserves `committedAt` and advances `ConcurrencyVersion`.

#### `UpdateSettingsAsync(UpdateAccountSettingsCommand command, CancellationToken cancellationToken = default)` (`ACC-04`–`ACC-08`)
- **Inputs:** `IdempotencyKey`, `ExpectedConcurrencyVersion` (`null` to create initial `user_settings`, or `>= 1` to update existing), and `AccountFieldPatch<T>` fields:
  - `TimeZone` (non-clearable IANA timezone ID; required when creating initial settings).
  - `Language` (non-clearable BCP-47 tag `<= 16` chars, normalized; default `"ru"` on create).
  - `UnitSystem` (non-clearable `"Metric"` | `"Imperial"`; default `"Metric"` on create).
  - `DensityUnit` (non-clearable `"Brix"` | `"SG"`; default `"Brix"` on create).
  - `DensityMethod` (clearable `"Hydrometer"` | `"Refractometer"`; default `null` on create).
  - `DefaultDensityDeviceId` (clearable `Guid?`, `!= Guid.Empty`; default `null` on create).
  - `RemindersEnabled` (non-clearable `bool?`; default `true` on create).
  - `RepeatSeconds` (non-clearable `int?` in `[1, 86400]`; default `300` on create).
- **Device & Method Consistency (`ACC-06`):**
  - Setting `DefaultDensityDeviceId` validates owner ownership (`NotFound`), non-archived device and parent equipment (`Conflict`), and density device kind `Hydrometer` or `Refractometer` (`InvalidRequest`). If `DensityMethod` is omitted, auto-aligns `DensityMethod = device.Kind`; if `DensityMethod` is explicitly cleared or mismatched, rejects `InvalidRequest("DensityMethod")`.
  - Changing or clearing `DensityMethod` without specifying `DefaultDensityDeviceId` auto-clears an incompatible linked `DefaultDensityDeviceId` so settings never remain contradictory.
- **Audit & Replay:** `DomainOperationRow` (`Kind = "UpdateAccountSettings"`), `DomainAuditRow` (`EntityKind = "UserSettings"`, `EntityId = settings.Id`, `Action = "AccountSettingsUpdated"`, full `AccountSettingsDetails` + `wasCreated` JSONB `schemaVersion: 1`).
