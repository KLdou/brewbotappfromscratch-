# Brew Measurement Query Discovery & Design Proposal (`APP-MEASURE-GET-01-DESIGN`)

**Task:** `APP-MEASURE-GET-01-DESIGN` on `feat/application` at `e5614fa5895399066b4d83505b4fdd03e791aad9`
**Plan:** [2026-12-02-brew-measurement-query-discovery.md](file:///d:/Projects/brewbotappfromscratch/docs/superpowers/plans/2026-12-02-brew-measurement-query-discovery.md)
**Executor:** Antigravity (Gemini) — read-only discovery & design report (no source, fixture, catalog, or build changes performed).

---

## 1. Confirmed Existing Facts vs. Proposed Behavior

### Confirmed Existing Facts (Observed in Repo)

- **Schema & EF mapping** ([06-brewing.md](file:///d:/Projects/brewbotappfromscratch/docs/architecture/schema/modules/06-brewing.md#L514-L732)):
  - `brew.brew_measurement` (`BrewMeasurementRow`): `id`, `user_id`, `brew_session_id`, `kind` (`Density`, `PH`, `Temperature`, `Volume`, `Other`), `current_revision_id` (nullable FK `(user_id, id, current_revision_id) -> measurement_revision(user_id, measurement_id, id)`), `created_at`, `updated_at`, `concurrency_version`.
  - `brew.measurement_revision` (`MeasurementRevisionRow`): `id`, `user_id`, `measurement_id`, `brew_session_id`, `revision_number` (`>= 1`), `operation_id`, `raw_value` (`numeric(28,12)`), `raw_unit`, `stage` (`Mash`, `PreBoil`, `Boil`, `PostBoil`, `IntoFermenter`, `Fermentation`, `Packaging`, `Other`, `Unknown`), `step_id` (nullable), `method` (`Hydrometer`, `Refractometer`, `PhMeter`, `Thermometer`, `Volumetric`, `Other`, `Unknown`), `device_id` (nullable), `device_name_snapshot` (nullable), `temperature_c` (`numeric(18,6)`, nullable), `observed_on` (`date`, NOT NULL), `observed_at` (`timestamptz`, nullable), `observed_time_zone` (NOT NULL), `time_precision` (`Date` | `Instant`, `(time_precision = 'Instant') = (observed_at IS NOT NULL)`), `fermentation_context` (`BeforeAlcohol` | `AlcoholPresent` | `Unknown`), `instrument_offset` (`numeric(18,6)`, nullable), `instrument_offset_unit` (nullable), `calibration_temperature_c` (`numeric(18,6)`, nullable), `wort_correction_factor` (`numeric(18,6)`, nullable), `is_void` (`boolean`, default `false`), `notes` (nullable), `created_at` (`timestamptz`).
  - Index `ix_measurement_revision_density_date` covers `(user_id, brew_session_id, observed_on, created_at, id)`.
  - `brew.measurement_correction` (`MeasurementCorrectionRow`): `id`, `user_id`, `measurement_revision_id`, `brew_session_id`, `original_extract_revision_id` (nullable FK `(user_id, brew_session_id, original_extract_revision_id) -> measurement_revision(user_id, brew_session_id, id)`), `formula_key`, `formula_version`, `corrected_value` (`numeric(28,12)`, nullable), `corrected_unit` (nullable), `original_extract_brix` (`numeric(18,6)`, nullable), `state` (`Calculated` | `Unavailable`), `unavailable_reason` (nullable), `created_at`. CHECK constraint `ck_measurement_correction_result` enforces `(Calculated && corrected_value IS NOT NULL && corrected_unit IS NOT NULL && unavailable_reason IS NULL) OR (Unavailable && corrected_value IS NULL && corrected_unit IS NULL && unavailable_reason IS NOT NULL)`.
  - `brew.brew_measurement_selection` (`BrewMeasurementSelectionRow`): `id`, `user_id`, `brew_session_id`, `role` (`OG`, `FG`, `PreBoilVolume`, `PostBoilVolume`, `IntoFermenterVolume`, `PackagedVolume`), `measurement_id`, `operation_id`, `created_at`, `updated_at`, `concurrency_version`; unique `(user_id, brew_session_id, role)`.
- **Pinned versions** ([global.json](file:///d:/Projects/brewbotappfromscratch/global.json), [Directory.Packages.props](file:///d:/Projects/brewbotappfromscratch/Directory.Packages.props)): .NET SDK `10.0.401`, `Microsoft.EntityFrameworkCore` / `Relational` `10.0.12`, `Npgsql` / `Npgsql.EntityFrameworkCore.PostgreSQL` `10.0.3`, `xunit` `2.9.3`.
- **Shared access & validation infrastructure**:
  - [IQueryAccessService.cs](file:///d:/Projects/brewbotappfromscratch/server/src/BrewBotApp.Application/Common/Identity/IQueryAccessService.cs) and [QueryRequestValidator.cs](file:///d:/Projects/brewbotappfromscratch/server/src/BrewBotApp.Application/Common/Validation/QueryRequestValidator.cs) (`Offset < 0` -> `"Offset"`, `Limit is < 1 or > 200` -> `"Limit"`).
  - [2026-10-13-basic-read-access.md](file:///d:/Projects/brewbotappfromscratch/docs/decisions/2026-10-13-basic-read-access.md): authenticated actor required (`AuthenticationRequired`, no field), no separate read grants, no `UserId` argument.
  - [BrewSessionRepository.cs](file:///d:/Projects/brewbotappfromscratch/server/src/BrewBotApp.Infrastructure/Repositories/BrewSessionRepository.cs) & [BrewSessionDetailProjection.cs](file:///d:/Projects/brewbotappfromscratch/server/src/BrewBotApp.Infrastructure/Repositories/BrewSessionDetailProjection.cs): precedent for 1-SELECT root validation, pure projection seam (`ValidateRoot` / `BuildDetails`), `InvalidData` on broken non-null pointers before `IsVoid`, and `AsNoTracking()`.
- **Persistent GET fixtures already rolled out** ([2026-12-01-brew-measurement-maintenance-execution-codex.md](file:///d:/Projects/brewbotappfromscratch/docs/superpowers/reports/2026-12-01-brew-measurement-maintenance-execution-codex.md), [BrewMeasurementFixtureData.cs](file:///d:/Projects/brewbotappfromscratch/server/tests/BrewBotApp.TestSupport/Fixtures/Reads/BrewMeasurementFixtureData.cs), [BrewPlanReadFixtureData.cs](file:///d:/Projects/brewbotappfromscratch/server/tests/BrewBotApp.TestSupport/Fixtures/Reads/BrewPlanReadFixtureData.cs)):
  - Active profile is `brew-measurement-v1` ([ReadFixtureProfiles.cs](file:///d:/Projects/brewbotappfromscratch/server/tests/BrewBotApp.TestSupport/Postgres/Reads/ReadFixtureProfiles.cs#L12)), with `SELECT`-only grants on all 29 tables including `brew_measurement` (10 rows `M1..M10`), `measurement_revision` (11 rows `R1..R11`), `measurement_correction` (4 rows `C1..C4`), and `brew_measurement_selection` (3 rows).
  - `S1` (`Brewing`, active) and `S3` (`Packaging`, active) have 0 measurements; `S2` (`Fermenting`, active) has `M1..M8`; `S4` (`Completed`, **archived** `2026-10-15T09:00:00Z`) has `M9` (`R10`); `S5` (`Cancelled` on **archived** `Plan7`, session `ArchivedAt = null`) has `M10` (`R11`).
  - `R1..R3` save refractometer snapshot `DeviceNameSnapshot = "Fixture Refractometer at Use"`, `TemperatureC = 20.5m`, `InstrumentOffset = -0.25m` `Brix`, `CalibrationTemperatureC = 19.5m`, `WortCorrectionFactor = 1.08m`, intentionally differing from live `OwnerAEquipmentDeviceRefractometer` (`-0.125m`, `20m`, `1.04m` in [EquipmentReadFixtureData.cs](file:///d:/Projects/brewbotappfromscratch/server/tests/BrewBotApp.TestSupport/Fixtures/Reads/EquipmentReadFixtureData.cs#L338-L353)). `R4` references `OwnerAEquipmentDeviceArchived` (archived equipment/device) with `DeviceNameSnapshot = "Fixture Archived Hydrometer at Use"`.
- **No implementation exists yet**: `IBrewMeasurementQueries`, `IBrewMeasurementRepository`, DTOs, repository, tool cards, or `measurements.*` GET scenarios do not yet exist in `server/` or `docs/agent-tools/`.

### Proposed Behavior (Draft Contract Below)

Everything in Sections 2–5 below is a **proposed contract and implementation plan** for Codex review and approval.

---

## 2. Proposed Application Contract (`IBrewMeasurementQueries` & `IBrewMeasurementRepository`)

### Interfaces & Signatures

Proposed namespace `BrewBotApp.Application.BrewMeasurements` (mirroring `Equipment`, `Recipes`, `BrewPlans`, `BrewSessions`):

```csharp
// BrewBotApp.Application.BrewMeasurements.Queries.IBrewMeasurementQueries
public interface IBrewMeasurementQueries
{
    Task<QueryResult<BrewMeasurementPage>> ListMeasurementsAsync(
        BrewMeasurementListQuery query,
        CancellationToken cancellationToken = default
    );

    Task<QueryResult<BrewMeasurementDetails>> GetMeasurementAsync(
        BrewMeasurementDetailsQuery query,
        CancellationToken cancellationToken = default
    );
}

// BrewBotApp.Application.BrewMeasurements.IBrewMeasurementRepository
public interface IBrewMeasurementRepository
{
    Task<QueryResult<BrewMeasurementPage>> ListMeasurementsAsync(
        Guid ownerId,
        BrewMeasurementListQuery query,
        CancellationToken cancellationToken = default
    );

    Task<QueryResult<BrewMeasurementDetails>> GetMeasurementAsync(
        Guid ownerId,
        BrewMeasurementDetailsQuery query,
        CancellationToken cancellationToken = default
    );
}
```

### Request DTOs

```csharp
public sealed record BrewMeasurementListQuery(
    Guid BrewSessionId,
    string? Kind = null,
    string? Stage = null,
    DateOnly? ObservedFrom = null,
    DateOnly? ObservedThrough = null,
    bool IncludeArchived = false,
    int Offset = 0,
    int Limit = 50
);

public sealed record BrewMeasurementDetailsQuery(
    Guid BrewSessionId,
    Guid MeasurementId,
    bool IncludeArchived = false
);
```

- **Note on `IncludeArchived`:** The 2026-10-13 roadmap draft omitted `IncludeArchived` while explicitly noting `"Перед назначением закрепить archive/void-политику"`. Adding `bool IncludeArchived = false` matches `BrewSessionDetailsQuery` and `BrewPlanResourcesQuery`, hides archived `S4` by default, and allows opt-in inspection of `S4`/`M9` (see Open Product Questions in Section 2.5).

### Typed Response DTOs, Field Sources, Units, and Nullability

#### Shared Sub-Records

1. **`BrewMeasurementCorrection`**:

   | C# Property | Type | Source Column | Unit / Values | Nullability |
   | --- | --- | --- | --- | --- |
   | `CorrectionId` | `Guid` | `measurement_correction.id` | UUID | Non-null |
   | `MeasurementRevisionId` | `Guid` | `measurement_correction.measurement_revision_id` | UUID | Non-null |
   | `FormulaKey` | `string` | `measurement_correction.formula_key` | Non-blank string | Non-null |
   | `FormulaVersion` | `string` | `measurement_correction.formula_version` | Non-blank string | Non-null |
   | `State` | `string` | `measurement_correction.state` | `Calculated` \| `Unavailable` | Non-null |
   | `CorrectedValue` | `decimal?` | `measurement_correction.corrected_value` | `numeric(28,12)` in `CorrectedUnit` | Non-null iff `Calculated` |
   | `CorrectedUnit` | `string?` | `measurement_correction.corrected_unit` | e.g. `SG`, `Brix` | Non-null iff `Calculated` |
   | `OriginalExtractRevisionId` | `Guid?` | `measurement_correction.original_extract_revision_id` | UUID of input revision | Nullable |
   | `OriginalExtractBrix` | `decimal?` | `measurement_correction.original_extract_brix` | `°Brix` (`numeric(18,6)`) | Nullable |
   | `UnavailableReason` | `string?` | `measurement_correction.unavailable_reason` | Non-blank code/reason | Non-null iff `Unavailable` |
   | `CreatedAt` | `DateTimeOffset` | `measurement_correction.created_at` | UTC audit timestamp | Non-null |

2. **`BrewMeasurementRevision`**:

   | C# Property | Type | Source Column | Unit / Values | Nullability |
   | --- | --- | --- | --- | --- |
   | `RevisionId` | `Guid` | `measurement_revision.id` | UUID | Non-null |
   | `RevisionNumber` | `int` | `measurement_revision.revision_number` | `>= 1` | Non-null |
   | `RawValue` | `decimal` | `measurement_revision.raw_value` | `numeric(28,12)` in `RawUnit` (exact zero preserved) | Non-null |
   | `RawUnit` | `string` | `measurement_revision.raw_unit` | Non-blank unit (`Brix`, `SG`, `ml`, `pH`, `C`, etc.) | Non-null |
   | `Stage` | `string` | `measurement_revision.stage` | `Mash`, `PreBoil`, `Boil`, `PostBoil`, `IntoFermenter`, `Fermentation`, `Packaging`, `Other`, `Unknown` | Non-null |
   | `StepId` | `Guid?` | `measurement_revision.step_id` | UUID (`brew_session_step.id`) | Nullable |
   | `Method` | `string` | `measurement_revision.method` | `Hydrometer`, `Refractometer`, `PhMeter`, `Thermometer`, `Volumetric`, `Other`, `Unknown` | Non-null |
   | `DeviceId` | `Guid?` | `measurement_revision.device_id` | UUID (`measurement_device.id`, reference only) | Nullable |
   | `DeviceNameSnapshot` | `string?` | `measurement_revision.device_name_snapshot` | Saved name snapshot | Nullable |
   | `TemperatureC` | `decimal?` | `measurement_revision.temperature_c` | `°C` (`numeric(18,6)`) | Nullable |
   | `ObservedOn` | `DateOnly` | `measurement_revision.observed_on` | Observation calendar date | Non-null |
   | `ObservedAt` | `DateTimeOffset?` | `measurement_revision.observed_at` | UTC instant; `null` when `TimePrecision = "Date"` | Nullable |
   | `ObservedTimeZone` | `string` | `measurement_revision.observed_time_zone` | IANA zone (e.g. `Europe/Minsk`) | Non-null |
   | `TimePrecision` | `string` | `measurement_revision.time_precision` | `Date` \| `Instant` | Non-null |
   | `FermentationContext` | `string` | `measurement_revision.fermentation_context` | `BeforeAlcohol` \| `AlcoholPresent` \| `Unknown` | Non-null |
   | `InstrumentOffset` | `decimal?` | `measurement_revision.instrument_offset` | `numeric(18,6)` in `InstrumentOffsetUnit` | Nullable |
   | `InstrumentOffsetUnit` | `string?` | `measurement_revision.instrument_offset_unit` | Unit string | Nullable |
   | `CalibrationTemperatureC` | `decimal?` | `measurement_revision.calibration_temperature_c` | `°C` (`numeric(18,6)`) | Nullable |
   | `WortCorrectionFactor` | `decimal?` | `measurement_revision.wort_correction_factor` | Dimensionless (`numeric(18,6)`) | Nullable |
   | `IsVoid` | `bool` | `measurement_revision.is_void` | Void marker | Non-null |
   | `Notes` | `string?` | `measurement_revision.notes` | Revision notes | Nullable |
   | `CreatedAt` | `DateTimeOffset` | `measurement_revision.created_at` | UTC audit recording timestamp | Non-null |
   | `Corrections` | `IReadOnlyList<BrewMeasurementCorrection>` | `measurement_correction` (`measurement_revision_id = RevisionId`) | Empty `[]` if none | Non-null |

3. **`BrewMeasurementSelection`** (used on Detail):
   - `Guid SelectionId` (`brew_measurement_selection.id`)
   - `string Role` (`brew_measurement_selection.role`: `OG`, `FG`, `PreBoilVolume`, `PostBoilVolume`, `IntoFermenterVolume`, `PackagedVolume`)
   - `DateTimeOffset CreatedAt` (`brew_measurement_selection.created_at`, UTC)
   - `DateTimeOffset UpdatedAt` (`brew_measurement_selection.updated_at`, UTC)

#### List & Detail Root Outputs

- **`BrewMeasurementPage`**: `BrewMeasurementListQuery Query` (normalized), `IReadOnlyList<BrewMeasurementSummary> Items`, `int TotalRows`, `bool HasMore` (`(long)Query.Offset + Items.Count < TotalRows`).
- **`BrewMeasurementSummary`**:
  - `Guid MeasurementId` (`brew_measurement.id`)
  - `Guid BrewSessionId` (`brew_measurement.brew_session_id`)
  - `string Kind` (`brew_measurement.kind`: `Density`, `PH`, `Temperature`, `Volume`, `Other`)
  - `Guid CurrentRevisionId` (`brew_measurement.current_revision_id`, non-null for qualifying list rows)
  - `DateTimeOffset CreatedAt` (`brew_measurement.created_at`, UTC header creation audit timestamp)
  - `DateTimeOffset UpdatedAt` (`brew_measurement.updated_at`, UTC header update audit timestamp)
  - `BrewMeasurementRevision CurrentRevision` (carries `CurrentRevision.Corrections` for `CurrentRevisionId` only)
  - `IReadOnlyList<string> SelectedRoles` (distinct canonical role strings from `brew_measurement_selection`, empty `[]` if none)
- **`BrewMeasurementDetails`**:
  - `Guid MeasurementId` (`brew_measurement.id`)
  - `Guid BrewSessionId` (`brew_measurement.brew_session_id`)
  - `string Kind` (`brew_measurement.kind`)
  - `Guid CurrentRevisionId` (`brew_measurement.current_revision_id`)
  - `DateTimeOffset CreatedAt` (`brew_measurement.created_at`, UTC)
  - `DateTimeOffset UpdatedAt` (`brew_measurement.updated_at`, UTC)
  - `BrewMeasurementRevision CurrentRevision` (the exact revision selected by `CurrentRevisionId`, with its `Corrections`)
  - `IReadOnlyList<BrewMeasurementRevision> Revisions` (all revisions of `MeasurementId`, including superseded revisions such as `R1` with `C4`, each carrying its own `Corrections`)
  - `IReadOnlyList<BrewMeasurementSelection> Selections` (all explicit selection records pointing to `MeasurementId`, empty `[]` if none)

**Excluded columns (never projected or returned):** `user_id`, `operation_id`, `concurrency_version`.

### Permissions, Validation Precedence & Error Field Names

1. **Permissions & Trusted Actor**:
   - Uses `IQueryAccessService.CheckAccess(cancellationToken)` (`IApplicationActorContext.UserId`).
   - Requires authenticated `UserId != Guid.Empty`. No `PermissionDenied` or read capability grants (`2026-10-13-basic-read-access.md`). No `UserId` argument in queries.
2. **Application Validation Precedence (0 SQL calls on failure)**:
   - **Both methods:**
     1. `cancellationToken.ThrowIfCancellationRequested()` -> `OperationCanceledException`
     2. `accessService.CheckAccess(cancellationToken)` -> `QueryFailureKind.AuthenticationRequired` (`Field = null`)
     3. `query is null` -> `QueryFailureKind.InvalidRequest`, `Field = "query"`
     4. `query.BrewSessionId == Guid.Empty` -> `QueryFailureKind.InvalidRequest`, `Field = "BrewSessionId"`
   - **`GetMeasurementAsync` step 5:**
     5. `query.MeasurementId == Guid.Empty` -> `QueryFailureKind.InvalidRequest`, `Field = "MeasurementId"`
   - **`ListMeasurementsAsync` steps 5–8:**
     5. `requestValidator.ValidatePagination(query.Offset, query.Limit)` -> `InvalidRequest`, `Field = "Offset"` (`< 0`) or `"Limit"` (`< 1` or `> 200`)
     6. `Kind`: `null`/whitespace normalizes to `null`; else `Trim()` + case-insensitive (`OrdinalIgnoreCase`) match against `["Density", "PH", "Temperature", "Volume", "Other"]`; unknown -> `InvalidRequest`, `Field = "Kind"`
     7. `Stage`: `null`/whitespace normalizes to `null`; else `Trim()` + case-insensitive (`OrdinalIgnoreCase`) match against `["Mash", "PreBoil", "Boil", "PostBoil", "IntoFermenter", "Fermentation", "Packaging", "Other", "Unknown"]`; unknown -> `InvalidRequest`, `Field = "Stage"`
     8. `ObservedFrom > ObservedThrough` (when both non-null) -> `InvalidRequest`, `Field = "ObservedThrough"`
3. **Repository Boundary Guards (0 SQL calls on failure)**:
   - `cancellationToken.ThrowIfCancellationRequested()`
   - `ownerId == Guid.Empty` -> `ArgumentException` (`nameof(ownerId)`)
   - `query is null` -> `ArgumentNullException` (`nameof(query)`)
4. **Persistence & Projection Errors**:
   - Missing session, foreign-owner session, archived session (`!IncludeArchived`), missing measurement, or wrong-session measurement -> `QueryFailureKind.NotFound` (`Field = null`) — indistinguishable across all these cases.
   - Broken/corrupt non-null `CurrentRevisionId` (empty GUID, missing revision row, mismatched `UserId`/`BrewSessionId`/`MeasurementId`, `RevisionNumber < 1`) -> `QueryFailureKind.InvalidData`, `Field = "CurrentRevisionId"` (checked **before** `IsVoid`, no partial results).
   - Corrupt revision list in Detail (missing/mismatched `CurrentRevisionId` inside `Revisions`, wrong owner/session/measurement, `RevisionNumber < 1`, duplicate revision number) -> `QueryFailureKind.InvalidData`, `Field = "Revisions"`.
   - Corrupt `measurement_correction` (`FormulaKey`/`FormulaVersion` blank, invalid `State`, violated `Calculated`/`Unavailable` nullability invariant, wrong owner/session/revision) -> `QueryFailureKind.InvalidData`, `Field = "Corrections"`.
   - Broken `OriginalExtractRevisionId` (empty GUID or target revision missing/mismatched `(UserId, BrewSessionId)`) -> `QueryFailureKind.InvalidData`, `Field = "OriginalExtractRevisionId"`.
   - Corrupt `brew_measurement_selection` (unknown `Role`, wrong owner/session/measurement) -> `QueryFailureKind.InvalidData`, `Field = "SelectedRoles"`.

### Date Bounds, Sorting, Null Ordering, and Time Field Semantics

- **Filters (`ObservedFrom`, `ObservedThrough`)**:
  - Both are **inclusive** `DateOnly?` bounds evaluated strictly against **`measurement_revision.observed_on`** (`ObservedOn >= ObservedFrom` and `ObservedOn <= ObservedThrough`).
  - `ObservedFrom == ObservedThrough` matches a single observation date. Open-ended bounds (`ObservedFrom` only, or `ObservedThrough` only) are valid.
- **Sorting (`ListMeasurementsAsync`)**:
  - Primary key: `CurrentRevision.ObservedOn DESC` (`DateOnly`).
  - Secondary key: `(CurrentRevision.ObservedAt == null) ASC` — explicit **nulls last** so `Instant`-precision observations on a given day precede `Date`-precision (`ObservedAt == null`) observations on that same day, matching EF Core/PostgreSQL and LINQ-to-Objects identically.
  - Tertiary key: `CurrentRevision.ObservedAt DESC` (`DateTimeOffset?`, UTC instant comparison).
  - Tie-breaker: `MeasurementId ASC` (`Guid`, stable deterministic tie-breaker).
- **Observation Time vs. Recording Audit Time**:
  - `ObservedOn`, `ObservedAt`, `ObservedTimeZone`, and `TimePrecision` describe **when the physical measurement was taken** and are the *only* time fields that drive filtering and sorting.
  - `Header.CreatedAt`, `Header.UpdatedAt`, `Revision.CreatedAt`, `Correction.CreatedAt`, and `Selection.CreatedAt`/`UpdatedAt` are **audit recording timestamps** (e.g., `2026-10-16` in the fixtures when observations are `2026-10-13`..`2026-10-15`); they are exposed as separate properties and **never** drive `ObservedFrom`/`ObservedThrough` or `ListMeasurementsAsync` sorting.

### Archive, Void, Unset, and Invalid Current Pointer Policy

| Condition | `ListMeasurementsAsync` | `GetMeasurementAsync` |
| --- | --- | --- |
| Session archived (`brew_session.archived_at != null`, `S4`), `IncludeArchived = false` | `NotFound` (no field, 1 SELECT) | `NotFound` (no field, 1 SELECT) |
| Session archived (`S4`), `IncludeArchived = true` | Visible (`M9` returned) | Visible (`M9` returned) |
| Source plan archived (`Plan7`), session active (`S5`, `Cancelled`) | Visible by default (`M10` returned) | Visible by default (`M10` returned) |
| Linked `measurement_device` / `equipment` archived (`R4` -> `OwnerAEquipmentDeviceArchived`) | Visible; saved snapshot unaffected | Visible; saved snapshot unaffected |
| Unset pointer (`current_revision_id == null`, `M8`) | **Omitted** from `TotalRows` and `Items` (not an error) | **`NotFound`** (no field, 1 SELECT; see Open Questions) |
| Invalid non-null `current_revision_id` (empty, missing, wrong owner/session/measurement, `RevisionNumber < 1`) | **`InvalidData` (`CurrentRevisionId`)** | **`InvalidData` (`CurrentRevisionId`)** (before `IsVoid` check) |
| Void current revision (`IsVoid == true`, `M7`/`R9`) | **Excluded** from `TotalRows` and `Items` by default | **Proposed:** Returned with `CurrentRevision.IsVoid = true` and `Revisions = [R8, R9]` (see Open Questions) |

### Consequential Open Product Questions

1. **`IncludeArchived` parameter vs. fixed policy (`S4`/`M9`):** The 2026-10-13 roadmap omitted `IncludeArchived` on `BrewMeasurementListQuery` and `BrewMeasurementDetailsQuery`, whereas `BrewSessionDetailsQuery` and `BrewPlanResourcesQuery` expose `bool IncludeArchived = false` and `BrewMeasurementFixtureData` explicitly places `M9` on archived `Session4`. Confirm adding `bool IncludeArchived = false` to both measurement queries.
2. **Voided measurement `M7` (`IsVoid = true`) in `GetMeasurementAsync`:** Confirm whether `GetMeasurementAsync(S2, M7)` returns `M7` (exposing `IsVoid = true`, `"Duplicate reading voided"`, and `[R8, R9]` history) vs. returning `NotFound` unless an explicit `bool IncludeVoid = false` flag is added (to Detail, or to both List and Detail).
3. **Unset header `M8` (`CurrentRevisionId == null`) in `GetMeasurementAsync`:** Confirm returning `NotFound` (keeping `CurrentRevision` non-null and matching `ListMeasurementsAsync` omission) vs. returning `BrewMeasurementDetails` with `BrewMeasurementRevision? CurrentRevision = null` and `Revisions = []`.
4. **Corrupt non-null pointer discovery in `ListMeasurementsAsync` with filters or `Offset >= TotalRows`:** In a disconnected unit test without DB FKs, if `CurrentRevision` is left-projected and checked on the returned page, a filter like `Kind = "PH"` or `Offset >= TotalRows` might skip a corrupt `Density` row in the same session. Confirm whether checking projected rows on the active page (matching `RecipeRepository` / `BrewPlanRepository`) is sufficient or if a session-wide pointer check is desired.

---

## 3. Projections, Ownership/Snapshot Rules, and Query Budget

### Owner, Session, and Exact Revision Predicates at Every Boundary

1. **Root session gate (`brew_session`)**:
   - `s.UserId == ownerId && s.Id == query.BrewSessionId && (query.IncludeArchived || s.ArchivedAt == null)`.
2. **Measurement headers (`brew_measurement`)**:
   - `m.UserId == ownerId && m.BrewSessionId == query.BrewSessionId` (plus `m.Id == query.MeasurementId` in Detail; `m.CurrentRevisionId != null` in List).
3. **Current revision (`measurement_revision`)**:
   - Scoped explicitly by `r.UserId == ownerId && r.BrewSessionId == query.BrewSessionId && r.MeasurementId == m.Id && r.Id == m.CurrentRevisionId` — **never** `MAX(revision_number)` or `OrderByDescending(RevisionNumber).FirstOrDefault()`.
   - In Detail (`Revisions`), all revisions of `MeasurementId` are scoped by `r.UserId == ownerId && r.BrewSessionId == query.BrewSessionId && r.MeasurementId == query.MeasurementId`, ordered `RevisionNumber ASC, Id ASC`.
4. **Corrections (`measurement_correction`)**:
   - Scoped by `c.UserId == ownerId && c.BrewSessionId == query.BrewSessionId` and `pageCurrentRevisionIds.Contains(c.MeasurementRevisionId)` (List) or `allRevisionIds.Contains(c.MeasurementRevisionId)` (Detail).
   - `OriginalExtractRevisionId` existence check (when non-null) is scoped by `oe.UserId == ownerId && oe.BrewSessionId == query.BrewSessionId && oe.Id == c.OriginalExtractRevisionId`.
   - All saved corrections for a revision (`C1`, `C2`, `C3` on `R3`; `C4` on `R1`) are preserved in `CreatedAt ASC, FormulaKey ASC, FormulaVersion ASC, Id ASC` order without collapsing multiple formulas/versions or hiding `Unavailable` rows.
   - Historical `OriginalExtractRevisionId` (even if its source revision was later superseded or voided) remains valid and is preserved with `OriginalExtractBrix`.
5. **Selections (`brew_measurement_selection`)**:
   - Scoped by `sel.UserId == ownerId && sel.BrewSessionId == query.BrewSessionId` and `pageMeasurementIds.Contains(sel.MeasurementId)` (List) or `sel.MeasurementId == query.MeasurementId` (Detail).
   - Ordered deterministically by `sel.Role ASC, sel.Id ASC`.
   - **Zero inference**: `OG`, `FG`, and the four volume roles come *only* from `brew_measurement_selection` (e.g., `M2` retains `FG` even though newer `M3` exists on `D15`; `PostBoilVolume`, `IntoFermenterVolume`, `PackagedVolume` remain absent).
6. **Zero device/equipment/plan/calculation joins**:
   - `DeviceId`, `DeviceNameSnapshot`, `TemperatureC`, `InstrumentOffset`, `InstrumentOffsetUnit`, `CalibrationTemperatureC`, and `WortCorrectionFactor` are projected solely from `measurement_revision`, ensuring independence from current `measurement_device` or `equipment` edits/archiving.

### Query Budget & Strategy Avoiding N+1 and Preserving Page Totals

- **Why two-phase bounded batching in `ListMeasurementsAsync`:**
  - Joining `measurement_correction` (`C1..C3` on `M2`) or `brew_measurement_selection` before `CountAsync()` / `Skip()` / `Take()` would multiply rows and corrupt `TotalRows` and page sizes.
  - Projecting two nested `.ToList()` collections inside a paged EF Core query risks a Cartesian join (`3 corrections × N selections`).
  - Therefore:
    1. Filter, `CountAsync()`, `OrderBy...`, and `Skip(Offset).Take(Limit)` operate strictly on the **1:1 `brew_measurement` + left-projected `current_revision`** (`WHERE (currentRev == null || (!currentRev.IsVoid && <stage/date filters>))`, ordered with `currentRev == null` first so any corrupt pointer surfaces on page 0 without skewing valid counts).
    2. Only if `pageMeasurementIds.Count > 0` (and after validating `CurrentRevision` for every page row), execute **2 batched child queries** (`IN`-list on `pageCurrentRevisionIds` for `measurement_correction`, `IN`-list on `pageMeasurementIds` for `brew_measurement_selection`) and assemble in memory via a pure `BrewMeasurementProjection` helper.
- **Exact SELECT Budget**:
  - **Rejected before persistence** (cancelled, `UserId == Guid.Empty`, `InvalidRequest`, repo `ArgumentException`/`ArgumentNullException`): **0 SELECTs**.
  - **Missing / foreign / hidden-archived session (`List` or `Get`), or unset `M8` / invalid `CurrentRevisionId` (`Get`)**: **1 SELECT** (no child queries).
  - **`ListMeasurementsAsync` empty session (`S1`/`S3`), 0 filtered rows, or `Offset >= TotalRows`**: **2 SELECTs** (`brew_session` + `CountAsync`).
  - **`ListMeasurementsAsync` non-empty page**: **at most 5 SELECTs** (`brew_session`, `CountAsync`, paged 1:1 `brew_measurement` + `current_revision`, batched `measurement_correction`, batched `brew_measurement_selection`) — strictly `O(1)` regardless of `Limit` (`1..200`).
  - **`GetMeasurementAsync` visible valid measurement**: **at most 4 SELECTs** (`brew_measurement` + `current_revision` scoped via `brew_session`, all `measurement_revision` for `MeasurementId`, batched `measurement_correction` with `OriginalExtractRevision` check, `brew_measurement_selection` for `MeasurementId`) — strictly `O(1)` regardless of revision/correction count.

---

## 4. Behavioral Test Matrix, Disconnected Cases, RED Assertions, and GET Proposal

### Behavioral Matrix (Derived from `BrewMeasurementFixtureData` & Specs)

| Case / Scenario | Input & Actor | Independent Expected Result | Target Layer |
| --- | --- | --- | --- |
| **S2 default list order, totals, precision, snapshots, roles, corrections** | `OwnerA`, `ListMeasurementsAsync(S2)` | `TotalRows = 6`, `HasMore = false`. Exact ID order: `[M3, M2, M4, M5, M1, M6]` (`D15 null` -> `D14 05:15Z` `M2 < M4` -> `D13 10:00Z` -> `D13 null` `M1 < M6`). `M2` has `RawValue = 6.234567891234m`, refractometer snapshot (`-0.25 Brix`, `19.5 C`, `1.08`, `20.5 C`), `SelectedRoles = ["FG"]`, `Corrections = [C1, C2, C3]` (`1.012345678912 SG` + `1.013 SG` both referencing `R2`/`12.375 Brix`, plus `Unavailable` `MissingReferenceTemperature`). `M3` has archived device snapshot `"Fixture Archived Hydrometer at Use"` and `SelectedRoles = []` (newer `D15` NOT inferred as FG). `M5` has `21450.125 ml` and `["PreBoilVolume"]`. `M1` has `R2` (`12.375 Brix`, `"Corrected original reading"`), `Corrections = []` (`C4` NOT leaked from `R1`), `["OG"]`. `M7` (void) and `M8` (unset) omitted. `<= 5` SELECTs. | GET (`measurements.list`) |
| **S2 inclusive date bounds** | `ObservedFrom = D14, ObservedThrough = D14`; `ObservedFrom = D13, ObservedThrough = D14`; `ObservedFrom = D15`; `ObservedThrough = D13` | `D14..D14` -> `[M2, M4]` (`TotalRows = 2`); `D13..D14` -> `[M2, M4, M5, M1, M6]` (`TotalRows = 5`); `ObservedFrom = D15` -> `[M3]`; `ObservedThrough = D13` -> `[M5, M1, M6]`. Audit `CreatedAt` (`2026-10-16`) ignored (`ObservedFrom = 2026-10-16` -> `TotalRows = 0`, 2 SELECTs). | GET (`measurements.list`) |
| **S2 Kind & Stage filters (case-insensitive trim)** | `Kind = " density "`, `Stage = " fermentation "`, `Kind = "Other"` | `Kind = " density "` -> `[M3, M2, M4, M1]` (`TotalRows = 4`, normalized `Kind = "Density"`); `+ Stage = " fermentation "` -> `[M3, M2, M4]` (`TotalRows = 3`); `Kind = "Other"` -> `TotalRows = 0` (`M8` unset omitted, 2 SELECTs). | GET (`measurements.list`) |
| **S2 stable paging & beyond-end** | `Offset = 1, Limit = 2`; `Offset = 5, Limit = 2`; `Offset = 6, Limit = 2` | Page 1: `[M2, M4]`, `TotalRows = 6`, `HasMore = true`. Page 2 (`Offset = 5`): `[M6]`, `TotalRows = 6`, `HasMore = false`. Beyond end (`Offset = 6`): `[]`, `TotalRows = 6`, `HasMore = false`, 2 SELECTs. | GET (`measurements.list`) |
| **Detail `M1` (superseded `R1` + `C4` vs current `R2`) & `M2` (3 corrections)** | `OwnerA`, `GetMeasurementAsync(S2, M1)` and `(S2, M2)` | `M1`: `CurrentRevision = R2` (`12.375 Brix`, `Corrections = []`), `Revisions = [R1, R2]` where `R1` (`12.125 Brix`, `PostBoil`) carries `Corrections = [C4]` (`12 Brix`, `fixture-instrument v1`), `Selections = [OG]`. `M2`: `CurrentRevision = R3` with `[C1, C2, C3]`, `Selections = [FG]`. `<= 4` SELECTs. | GET (`measurements.detail`) |
| **Empty sessions `S1`, `S3`** | `OwnerA`, `ListMeasurementsAsync(S1)` & `(S3)` | `Success` with `Items = []`, `TotalRows = 0`, `HasMore = false`, 2 SELECTs. | GET (`measurements.list`) |
| **Cancelled session on archived plan `S5`/`M10` (zero value & `StepId`)** | `OwnerA`, `ListMeasurementsAsync(S5)` & `GetMeasurementAsync(S5, M10)` (`IncludeArchived = false`) | Visible by default. Returns `M10`/`R11`: `RawValue = 0m` (`C`, NOT null), `Stage = "Unknown"`, `Method = "Thermometer"`, `FermentationContext = "Unknown"`, `ObservedOn = D13`, `ObservedAt = 09:20Z`, `StepId = 0000002e-...-0003`. | GET (`measurements.list`, `measurements.detail`) |
| **Archived session `S4`/`M9`** | `OwnerA`, `List(S4)` & `Get(S4, M9)` with `IncludeArchived = false` vs `true` | `IncludeArchived = false` -> `NotFound` (1 SELECT). `IncludeArchived = true` -> returns `M9`/`R10` (`1.050 SG`, `PostBoil`, `D13 09:45Z`). | GET (`measurements.list`, `measurements.detail`) |
| **Void `M7` & Unset `M8`** | `OwnerA`, `GetMeasurementAsync(S2, M7)` & `(S2, M8)` | `M8`: `NotFound` (1 SELECT). `M7`: per adopted void rule (proposed: returns `M7` with `CurrentRevision.IsVoid = true`, `Notes = "Duplicate reading voided"`, `Revisions = [R8, R9]`). | GET (`measurements.detail`) |
| **Wrong actor (`OwnerB`), missing IDs, same-owner wrong session** | `OwnerB` on `S2`/`M1`/`S4`; `OwnerA` on `missingSessionId`, `(S1, M1)`, `(S2, M9)`, `(S2, M10)` | All return `NotFound` (`Field = null`) in 1 SELECT. | GET (`measurements.list`, `measurements.detail`) |
| **Invalid, unauthenticated, repo guard, & cancelled inputs** | `UserId == Guid.Empty`, `null` query, `Guid.Empty` IDs, `Offset = -1`, `Limit = 0/201`, bad `Kind`/`Stage`, `ObservedFrom > ObservedThrough`, cancelled token | Exact precedence & field names (`AuthenticationRequired` -> `query` -> `BrewSessionId` -> `MeasurementId` / `Offset` / `Limit` / `Kind` / `Stage` / `ObservedThrough`), `0` SQL commands, empty `ChangeTracker`, zero mutations. | Unit + GET |
| **Distinct non-null `ObservedAt` same-day + offset `DateTimeOffset` ordering** | Disconnected inputs on same `ObservedOn`: `14:00Z`, `10:00+02:00` (`08:00Z`), `null` | Ordered `14:00Z` -> `08:00Z` -> `null` -> tie-breaker `MeasurementId ASC`. | **Disconnected** (`Infrastructure.Tests`) |
| **Broken non-null `CurrentRevisionId` (empty, missing, foreign, wrong session/measurement, `RevisionNumber < 1`, even with `IsVoid = true`)** | Disconnected `BrewMeasurementProjection` & `RepositoryTestUnitOfWork` | `InvalidData("CurrentRevisionId")` in both `List` and `Get`, checked before `IsVoid`, no partial results. | **Disconnected** (`Infrastructure.Tests`) |
| **Broken `OriginalExtractRevisionId`, invalid `Correction` state, invalid `Selection` role/scope, multi-role selection** | Disconnected `BrewMeasurementProjection` & `RepositoryTestUnitOfWork` | `InvalidData` on `"OriginalExtractRevisionId"`, `"Corrections"`, `"SelectedRoles"`; multi-role selection returns all roles sorted ordinally without duplicating measurement rows or skewing `TotalRows`. | **Disconnected** (`Infrastructure.Tests`) |
| **Application forwarding, DI registration, & read boundary guards** | `Application.Tests` mock repository; `Infrastructure.Tests` DI scope test | Exact owner/query/token forwarding, error pass-through, scoped `IBrewMeasurementQueries` & `IBrewMeasurementRepository` resolution. | **Disconnected** (`Application.Tests`, `Infrastructure.Tests`) |

**Why disconnected tests are required:** PostgreSQL composite FKs (`fk_brew_measurement_user_id_id_current_revision_id`, `fk_measurement_correction_user_id_brew_session_id__4fcdf2bf3286`, `fk_brew_measurement_selection_user_id_brew_session_1b6c08fe1c95`) and `CHECK` constraints forbid inserting corrupt pointers, mismatched owners/sessions, or invalid correction states into `brew-measurement-v1`; furthermore, `S2` in `brew-measurement-v1` only has tied (`05:15Z`) or single (`10:00Z`) same-day instants, so distinct non-null same-day `ObservedAt` ordering and multi-role selection require disconnected fixtures.

### Expected RED Assertions (Before Implementation)

During TDD of `APP-MEASURE-GET-01`, compiling scaffolds (empty `BrewMeasurementPage` / `NotFound` / unimplemented projection return values) must produce real behavioral assertion failures (not compile/DI errors or zero discovered tests):
- `Application.Tests`: `BrewMeasurementQueriesTests` fails expecting `InvalidRequest("Kind")`, `InvalidRequest("Stage")`, `InvalidRequest("ObservedThrough")`, and repository call forwarding instead of scaffold stub errors.
- `Infrastructure.Tests`: `BrewMeasurementProjectionTests` fails expecting `InvalidData("CurrentRevisionId")` / `InvalidData("OriginalExtractRevisionId")` and `[14:00Z, 08:00Z, null]` ordering.
- `Get.IntegrationTests`: `BrewMeasurementListReadTests` and `BrewMeasurementDetailReadTests` fail expecting `TotalRows == 6`, `[M3, M2, M4, M5, M1, M6]`, `C1..C4`, and `S4`/`M9` visibility against `brew-measurement-v1` instead of scaffold empty pages / `NotFound`.

### Targeted GET Verification Proposal (`brew-measurement-v1`)

Under [2026-10-11-targeted-integration-tests.md](file:///d:/Projects/brewbotappfromscratch/docs/decisions/2026-10-11-targeted-integration-tests.md), `brew-measurement-v1` is already provisioned and active on the persistent GET database; **no schema migration or fixture rollout is needed**. Because `IBrewMeasurementQueries` and `IBrewMeasurementRepository` are new read paths that do not modify existing session/plan/equipment/recipe/inventory/canonical queries, the affected GET selection is **`measurements.list,measurements.detail`** (executing against `.env.get-tests.local` with 14-step SELECT-only preflight and `ReadCommandRecorder` SQL boundary checks). Mutating/round-trip suites remain **not selected**.

---

## 5. Proposed Implementation Allowlist, Tool Cards, Scenarios, and Commands

### Proposed File Allowlist (`APP-MEASURE-GET-01`)

- **Application**:
  - `server/src/BrewBotApp.Application/BrewMeasurements/IBrewMeasurementRepository.cs`
  - `server/src/BrewBotApp.Application/BrewMeasurements/Queries/IBrewMeasurementQueries.cs`
  - `server/src/BrewBotApp.Application/BrewMeasurements/Queries/BrewMeasurementQueries.cs`
  - `server/src/BrewBotApp.Application/BrewMeasurements/Models/Queries/BrewMeasurementListQuery.cs`
  - `server/src/BrewBotApp.Application/BrewMeasurements/Models/Queries/BrewMeasurementDetailsQuery.cs`
  - `server/src/BrewBotApp.Application/BrewMeasurements/Models/Results/BrewMeasurementPage.cs`
  - `server/src/BrewBotApp.Application/BrewMeasurements/Models/Results/BrewMeasurementSummary.cs`
  - `server/src/BrewBotApp.Application/BrewMeasurements/Models/Results/BrewMeasurementDetails.cs`
  - `server/src/BrewBotApp.Application/BrewMeasurements/Models/Results/BrewMeasurementRevision.cs`
  - `server/src/BrewBotApp.Application/BrewMeasurements/Models/Results/BrewMeasurementCorrection.cs`
  - `server/src/BrewBotApp.Application/BrewMeasurements/Models/Results/BrewMeasurementSelection.cs`
- **Infrastructure & DI** *(flagging DI/fixture wiring explicitly: unlike `BrewSessionDetail` which extended an already-registered `IBrewSessionQueries`/`IBrewSessionRepository`, introducing the new `IBrewMeasurementQueries`/`IBrewMeasurementRepository` requires adding 2 scoped registrations in `DependencyInjection.cs` and 1 repository registration in `PersistentGetFixture.cs`)*:
  - `server/src/BrewBotApp.Infrastructure/DependencyInjection.cs`
  - `server/src/BrewBotApp.Infrastructure/Repositories/BrewMeasurementRepository.cs`
  - `server/src/BrewBotApp.Infrastructure/Repositories/BrewMeasurementProjection.cs`
- **Tests & Scenario Catalog**:
  - `server/tests/BrewBotApp.Application.Tests/BrewMeasurements/BrewMeasurementQueriesTests.cs`
  - `server/tests/BrewBotApp.Infrastructure.Tests/BrewMeasurementProjectionTests.cs`
  - `server/tests/BrewBotApp.Infrastructure.Tests/BrewMeasurementRegistrationTests.cs`
  - `server/tests/BrewBotApp.Get.IntegrationTests/PersistentGetFixture.cs`
  - `server/tests/BrewBotApp.Get.IntegrationTests/Queries/BrewMeasurementListReadTests.cs`
  - `server/tests/BrewBotApp.Get.IntegrationTests/Queries/BrewMeasurementDetailReadTests.cs`
  - `artifacts/reusable/get-test-scenarios.json` (add `measurements.list` and `measurements.detail`)
- **Tool Catalog & Report**:
  - `docs/agent-tools/README.md` (register `brew_measurement_list` and `brew_measurement_get`)
  - `docs/agent-tools/measurements/list.md` (`brew_measurement_list`, future card)
  - `docs/agent-tools/measurements/detail.md` (`brew_measurement_get`, future card)
  - `docs/superpowers/reports/<date>-brew-measurement-queries-antigravity.md`
- **Explicit Exclusions**: Measurement write/correction/selection commands, runtime calculators (`IMeasurementCorrectionCalculator`), schema/migrations, `BrewMeasurementFixtureData` / `brew-measurement-v1` maintenance, runtime API/AI adapters, and Web UI.

### Proposed Verification Commands for `APP-MEASURE-GET-01`

```powershell
dotnet tool restore
dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore
dotnet csharpier format .
powershell -NoProfile -NonInteractive -File scripts/check-code-style.ps1
dotnet build server/BrewBotApp.slnx -c Release -m

# Concurrent independent pure test projects (--no-build)
dotnet test server/tests/BrewBotApp.Application.Tests/BrewBotApp.Application.Tests.csproj -c Release -f net10.0 --no-build --no-restore --filter 'FullyQualifiedName~BrewMeasurementQueriesTests' -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0
dotnet test server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj -c Release -f net10.0 --no-build --no-restore --filter 'FullyQualifiedName~BrewMeasurementProjectionTests|FullyQualifiedName~BrewMeasurementRegistrationTests' -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0

# Targeted GET verification on brew-measurement-v1
powershell -NoProfile -NonInteractive -File artifacts/reusable/verify-get-queries.ps1 -Scenarios 'measurements.list,measurements.detail' -ReadEnvFile .env.get-tests.local -Configuration Release -NoBuild
git diff --check
```

*(Note: As recorded in `2026-12-01-brew-measurement-maintenance-execution-codex.md`, root `scripts/check-code-style.ps1` reports pre-existing findings in the standalone `Calculators/` folder; verify server style separately via `dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --verify-no-changes --no-restore` and `dotnet csharpier check server`.)*

---

## 6. Task Execution Evidence, Tool Limitations, and Cleanup

### Context7 Disclosure

- **Context7 MCP limitation:** No Context7 MCP tools are exposed in this Gemini IDE session's live toolset (`run_command`, `read_file`, `write_file`, `edit_file`, `update_steps`, `update_focus`, `ask_question`, `search_web`, etc.). Pinned EF Core (`10.0.12`) and Npgsql (`10.0.3`) behavior was verified against [Directory.Packages.props](file:///d:/Projects/brewbotappfromscratch/Directory.Packages.props) and existing repository query/projection implementations ([BrewSessionRepository.cs](file:///d:/Projects/brewbotappfromscratch/server/src/BrewBotApp.Infrastructure/Repositories/BrewSessionRepository.cs), [EquipmentRepository.cs](file:///d:/Projects/brewbotappfromscratch/server/src/BrewBotApp.Infrastructure/Repositories/EquipmentRepository.cs), [RecipeRepository.cs](file:///d:/Projects/brewbotappfromscratch/server/src/BrewBotApp.Infrastructure/Repositories/RecipeRepository.cs)).

### Commands & Results

| Check | Command | Exit Code | Result |
| --- | --- | ---: | --- |
| Initial git status & diff check | `git status --short --branch; git diff --check` | 0 | Clean diff (`git diff --check` exit 0); preserved existing modified `AGENTS.md`, `GEMINI.md`, `docs/agent-collaboration.md` and untracked `Calculators/`, `docs/architecture/2026-10-09-infrastructure-review.md`, `docs/superpowers/plans/2026-12-02-brew-measurement-query-discovery.md`, `external knowledge/`, `transcriber/`. |
| Cited path existence check | PowerShell `Test-Path -LiteralPath` over 72 cited repo files | 0 | `Checked=72 Missing=0`. |
| Final git status & diff check | `git status --short --branch; git diff --check` | 0 | Only `?? docs/superpowers/reports/2026-12-02-brew-measurement-query-discovery-antigravity.md` added; all pre-existing tracked edits and untracked directories preserved unchanged; `git diff --check` exit 0. |

### Changed Files, Cleanup, and Stop Confirmation

- **Changed/Created Files:** Only `D:\Projects\brewbotappfromscratch\docs\superpowers\reports\2026-12-02-brew-measurement-query-discovery-antigravity.md` (plus `.agent-exchange/` transport bookkeeping).
- **Cleanup:** No temporary files or directories were created in `.artifacts/` or the workspace.
- **Confirmation:** All task commands and writes stop prior to publishing `RESULT` with `commands_stopped=true`.
