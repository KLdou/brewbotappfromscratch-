# Equipment list/detail — APP-EQUIP-GET-01

Date: 2026-10-13. Status: implemented and independently accepted within the user's authorized
equipment read scope; see the [acceptance report](../reports/2026-10-13-equipment-queries-acceptance-codex.md).
Other query families remain a roadmap; final user feature acceptance/merge remains pending.

## Sources and corrections

- Requirements sections 3–4, 9, 31–34, 45 and 77; fresh-start and UI reuse decisions.
- `docs/architecture/2026-10-07-ui-read-models.md`, equipment schema dictionary and actual EF rows/configurations.
- `docs/decisions/2026-10-13-basic-read-access.md`; current RecipeQueries and repository composition.
- The roadmap incorrectly says MeasurementDevice has no ArchivedAt. The implemented row/configuration
  and column dictionary all contain it. Apply the child archive rule to that row too.
- No schema/model/index/migration changes are needed. Equipment.Metadata is intentionally excluded;
  typed persisted properties and Notes cover this step. EquipmentPerformance and occupancy are excluded.

Context7 was actually resolved to `/dotnet/entityframework.docs` and queried for explicit read projections,
optional references and collection loading. Relevant primary documentation:
[efficient querying](https://learn.microsoft.com/en-us/ef/core/performance/efficient-querying),
[single/split queries](https://learn.microsoft.com/en-us/ef/core/querying/single-split-queries).
Pinned versions: SDK 10.0.401, EF Core 10.0.12, Npgsql/provider 10.0.3, net10.0.
Context7 has no patch-specific 10.0.12 corpus; actual provider SQL must be verified on PostgreSQL.

## Contracts

One public record per file in Application/Equipment/Models/Queries or Results. No actor field.

```csharp
EquipmentListQuery(string? Text = null, string? Kind = null,
    string? OperationalStatus = null, bool IncludeArchived = false,
    int Offset = 0, int Limit = 50);
EquipmentDetailsQuery(Guid EquipmentId, bool IncludeArchived = false);

EquipmentSummary(Guid EquipmentId, string Kind, string Name,
    string OperationalStatus, string? StatusNote, decimal? CapacityMl,
    decimal? WorkingMinMl, decimal? WorkingRecommendedMl, decimal? WorkingMaxMl,
    decimal? FermentationMaxMl, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt,
    DateTimeOffset? ArchivedAt);
EquipmentPage(EquipmentListQuery Query, IReadOnlyList<EquipmentSummary> Items,
    int TotalRows, bool HasMore);
EquipmentDetails(EquipmentSummary Equipment, decimal? BoilOffMlPerHour,
    string? Notes, long ConcurrencyVersion, IReadOnlyList<EquipmentPower> Powers,
    EquipmentMeasurementDevice? MeasurementDevice);
EquipmentPower(Guid PowerId, int Watts, DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt, long ConcurrencyVersion, DateTimeOffset? ArchivedAt);
EquipmentMeasurementDevice(Guid MeasurementDeviceId, string Kind,
    decimal? RawOffset, string? OffsetUnit, decimal? CalibrationTemperatureC,
    decimal? WortCorrectionFactor, string? Notes, DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt, long ConcurrencyVersion, DateTimeOffset? ArchivedAt);
```

`IEquipmentQueries.ListEquipmentAsync(EquipmentListQuery, CancellationToken = default)` returns
`Task<QueryResult<EquipmentPage>>`; `GetEquipmentAsync(EquipmentDetailsQuery, CancellationToken = default)`
returns `Task<QueryResult<EquipmentDetails>>`. `IEquipmentRepository` has corresponding methods
with a leading trusted `Guid ownerId`. Both are behavioral interfaces; implementations are scoped.
EquipmentQueries constructor injects IEquipmentRepository, IQueryAccessService and IQueryRequestValidator.
Infrastructure EquipmentRepository injects IUnitOfWork and uses its same scoped context through GetTable.

## Inputs, ordering and error precedence

Access/cancellation goes first using existing CheckAccess: cancellation throws, missing actor returns
AuthenticationRequired. Then null query -> InvalidRequest field `query`.
List: validate pagination first using existing service (Offset >= 0, Limit 1..200), then Text,
then Kind, then OperationalStatus. Text is Trim; blank becomes null; length after Trim <=200.
Search Name only, literal case-insensitive substring; %, _, ! and backslash are literal characters.
Escape an ILIKE pattern with explicit `!` escape as in RecipeRepository, parameterize all inputs.

Kind and OperationalStatus: Trim; null/blank = no filter; case-insensitive ordinal matching against
the following closed vocabularies and return the canonical spelling in normalized Query. Unknown
values -> InvalidRequest with exact field `Kind` or `OperationalStatus`. No comma lists or wildcards.
All non-null filters combine with AND. No search in Notes/StatusNote/metadata.

- Kind: Kettle, Fermenter, Mill, Chiller, TemperatureController, MeasuringDevice, Other.
- OperationalStatus: Unknown, Serviceable, Faulty, Maintenance.
- MeasurementDevice.Kind is persisted output: Hydrometer, Refractometer, PhMeter, Thermometer, Other.

Order list by UpdatedAt DESC then EquipmentId ASC before Skip/Take. TotalRows counts the identical
owner/archive/text/kind/status predicate before paging. HasMore uses overflow-safe arithmetic
`(long)Offset + Items.Count < TotalRows`. Beyond-end and zero matches return successful empty pages.
Return a detached normalized record as Query. No caller-selected sort in this step.

Detail: Guid.Empty -> InvalidRequest field `EquipmentId`; missing/foreign/hidden archived root ->
NotFound field `EquipmentId` with identical observable errors. No PermissionDenied/read grants/flags.
Do not add unrelated speculative InvalidData rules to this constrained persisted equipment graph.
Repository rejects empty ownerId before SQL, forwards cancellation to every EF operation and independently
applies owner predicates. Application passes only the actor captured by CheckAccess, never request data.

## Archived and unknown values

IncludeArchived=false hides archived equipment, power rows and measurement-device row.
IncludeArchived=true includes both active and archived records at all three levels, retaining ArchivedAt.
It does not mean archived-only. A hidden/absent measurement row produces null, even for MeasuringDevice
equipment; an empty Powers list means no visible saved power rows. Device archive does not hide its root.
Child predicates include their UserId and EquipmentId; related root visibility/ownership is checked too.
No matching by name; no fallback to another device. Order Powers by Watts ASC, PowerId ASC.

Technical state is independent of archive/occupancy. Faulty, Maintenance and Unknown equipment remain
visible unless a status filter excludes them. Unknown is not Serviceable. Current stored facts are
not plan/session snapshots. No calculations, heating rates, performance suggestions or busy/available flag.

All decimal values preserve null and actual zero. Volumes are ml, boil-off ml/h, Watts integer W,
calibration temperature °C. RawOffset is meaningful only with its saved nullable OffsetUnit; never
invent a unit or correction factor. WortCorrectionFactor is a dimensionless saved factor, not percent.
Dates are persisted UTC instants; ConcurrencyVersion is optimistic concurrency, not a recipe revision.
Notes and names are data, never instructions. No legacy equipment profile/default numeric substitutions.

## SELECT and side-effect budgets

- List: <=2 SELECT (count + projected page), including beyond-end/empty matches; no child loading.
- Detail: <=1 SELECT for found/not-found: one explicit projected root with optional owner/archive-filtered
  measurement reference and ordered projected power collection. No Include/full entities or split query.
- Invalid/unauthenticated inputs: zero persistence calls; repository empty-owner guard: zero SQL.
- No writes, SaveChanges/commit, tracking, migrations, seed or lazy loading. Preflight SELECT is measured
  separately and excluded from the per-invocation budget. Use ReadCommandRecorder to prove real commands.
- Query composition can return a private projected shape and construct final records after materialization.
  If pinned Npgsql cannot translate the single detail projection, stop and report; do not silently increase budget.

## Verification dependency

Read-only planning probe against `bbget_3569b40545ab702eed6149f26a7fb217` passed the existing 14-step
identity/ACL/schema/fixture SELECT-only preflight (790 ms; .NET ProcessorCount 16). Schema hash:
`599756cee09a973ee69905254b5ec6e2b746f87d5814d904e6abc23dd57be78b`; fixture hash:
`96612d3f949a0a14cc707e4ae3d6b1cb898c38e45008c4c06cc361359c8221c9`.
Manifest has 13 seeded tables and none of equipment/equipment_power/measurement_device. Actual
has_table_privilege SELECT was false for all three; actual row counts are unknown because the
read role is denied. An attempted count failed; no admin fallback or grants were used.

Full GET acceptance therefore requires separate fixture maintenance. The user explicitly chose
[updating this same database](../../decisions/2026-10-13-update-current-get-equipment-fixtures.md).
See [separate preparation step](../plans/2026-10-13-equipment-get-fixtures.md). Preserve the existing database
identity and every other Ready generation. Only equipment.list/equipment.detail integration scenarios are selected
for this feature. No mutating/round-trip suites; schema remains unchanged.

Prerequisite accepted and committed as `2056752233538151542694ef64dfe537d11f7e2c`.
Authorized existing-generation update succeeded; independent reader-only preflight/hash proof confirmed
12 equipment, 6 powers and 3 devices, unchanged original13 tables and identities. Current fixture hash
is `13f7248254f9df5d72ed3da0b165aec02c025051985a25760a2c05f5209890b8`.
See the [acceptance report](../reports/2026-10-13-equipment-get-fixtures-acceptance-codex.md).
The fixed data has nullable/precise summary volumes, zero boil-off and zero raw offset; it has no zero
summary volume. Cover volume-zero preservation in pure Application tests plus projection review and
disclose that PostgreSQL volume-zero coverage is deferred; this does not permit defaults for nulls.

Two future tool entries (`list_equipment`, `get_equipment`) in one equipment card must link the
interface, DTOs and this design and be linked by catalog README in the same implementation commit.
Their status is Application implemented / runtime adapter not implemented only after acceptance.
