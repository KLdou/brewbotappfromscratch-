# APP-PLAN-GET-02 — saved plan resource sections

User-selected next slice after accepted `9f3bc1e`. On2026-10-15 the user chose a **separate
request when opening equipment/water sections**, rather than extending the base detail response.
Automatic continuation covers this agreed slice and its bounded preparation; it does not authorize
unrelated roadmap work, database maintenance, main merge or push. Luna High remains the executor.

Authority: original requirements35–39 and51–54; fresh-start/reuse-UI decisions; UI read models;
basic-read and targeted-integration decisions; accepted persistence rows/FKs/checks; accepted
BrewPlan list/detail semantics. Existing list/detail contracts and <=2/<=4SELECT budgets stay intact.

## Read contract

Separate Application `IBrewPlanResourcesQueries.GetResourcesAsync(BrewPlanResourcesQuery,ct)`
with a scoped `IBrewPlanResourcesRepository`, composing the existing access/validation services
and one injected IUnitOfWork. No base handler or nested provider. Query: nonempty BrewPlanId,
optional nonempty RevisionId, IncludeArchived=false. Actor comes only from trusted context;
basic reads need no additional read grant. No client actor/UserId argument.

Cancellation/auth then null query/BrewPlanId/RevisionId validation match base detail. Current
means exactly root CurrentRevisionId; explicit old must match owner/plan. Validate current/frozen
root context even when selecting old; never compare old source recipe identity to root source
as an invented invariant. Missing/foreign/hidden-archive root or missing/foreign/wrong-plan
explicit revision all return identical NotFound without field. Root archive controls visibility;
archives on current source equipment/power/water profile do not hide saved resource snapshots.

`BrewPlanResources` contains Context, Equipment and WaterGroups. Context identifies PlanId,
selected RevisionId/RevisionNumber, root/selected SourceRecipeVersionId separately and ID-based
IsCurrent/IsFrozen. It does not duplicate root notes/targets/session/steps. After actual successful
queries, empty child arrays mean known absence. No paging or artificial saved Position on resources.

Equipment snapshot: linkId, EquipmentId, nullable PowerId, Role, NameSnapshot, nullable CapacityMl,
WorkingMinMl/WorkingMaxMl/FermentationMaxMl, nullable integer Watts, nullable decimal
HeatingCPerSecond/BoilOffMlPerHour, CreatedAt. All come from BrewPlanEquipment, including optional
stored rates. No current Equipment values or EquipmentPerformance lookup/calculation. Sort Role
ordinally then linkId; an equipment may occur under multiple different roles without deduplication.

Water group: WaterGroupId, Kind (Mash/Sparge), optional WaterProfileId/SourceName, nullable VolumeMl;
Source six nullable ions in ppm plus nullable pH; Target six independent nullable min/max ranges
in ppm; Predicted six nullable ions in ppm; TreatmentState, nullable CalculationMethod/Notes,
CreatedAt and Additions. Sort Mash then Sparge thenID. Preserve source/target/predicted meanings,
partial bounds and unknowns; do not choose target midpoints, default ions or calculate missing
predictions. These are stored facts, not a water optimizer invocation.

Each addition contains AdditionId/CreatedAt and the linked selected-revision saved
`BrewPlanIngredient` DTO, including dose/unit/concentration/bases/identity/provenance. This makes
the separately loaded treatment section usable without returning all unrelated ingredient lines.
Sort ingredient Position, IngredientId, AdditionId. One ingredient line can belong to only one
water group in a revision; do not split its dose or duplicate it across Mash/Sparge. Two doses of
the same chemical require two saved ingredient lines. No current inventory substitution.

All root/revision/child/link predicates include trusted owner, plan and revision in SQL. Corrupt
context errors: CurrentRevisionId/FrozenRevisionId/RevisionId; Equipment, WaterGroups or
WaterAdditions for inconsistent projected snapshot/link context. Do not fetch foreign records to
diagnose them or insert FK-invalid fixtures. Snapshot integrity is not inferred from parent status.

Budget <=5SELECT: root/current and selected context (one or two), equipment, water groups and
additions joined to saved ingredients. Project known scalar fields before materialization; no full
entities, lazy loading, N+1 or tracking. Invalid/auth requests execute0SQL. No live water-profile
or equipment join to refresh saved data. Synchronize the future `brew_plan_get_resources` tool
card with the Application change; no runtime adapter implementation is claimed.

Excluded: mutations, reservations, deficits/availability, equipment booking/performance generation,
calculators, source-water mixing, session actuals, revision history and other query roadmap items.

## Verified fixture gap and rollout

Codex's SELECT-only inspection on2026-10-15 validated the exact existing brew-plan-v1 store through
its reader (14-step preflight8166ms). All four tables exist: brew_plan_equipment, brew_plan_water,
brew_plan_water_addition, water_profile. Reader SELECT is false on each. Exact row counts are
**unknown**, not zero; no admin fallback or database write was performed. Successful inspection
took12.590seconds on16logical CPUs. It used the pinned SDK10.0.401/Npgsql10.0.3 through a temporary
file-based verifier. Initial AOT-analysis/locked-restore setup failures occurred before database
access and are not fixture evidence. Context7 resolved `/dotnet/docs`, then documented .NET10
file-based project references/directives; temporary verifier settings do not change project pins.

Separate bounded sequence: candidate pure fixture core; combined profile/live projections;
disconnected typed insert batch; reviewed recoverable maintenance wiring; explicit user approval
for concrete in-place fixture/ACL operation; only then client RED tests and implementation. Each
step is independently accepted, cleaned and committed before the next assignment. No GET test
provisions data or silently switches to admin. Existing databases are preserved.

The proposed candidate adds28synthetic rows:8equipment snapshots,2water profiles,8water groups,
5saved treatment ingredients and5addition links; existing facts are not updated. A later candidate
profile includes22tables (the current18 plus4). Four SELECT grants serve exact fixed-fixture
preflight as well as resource reads; source water profiles are verified fixture facts, not runtime
refreshes of snapshot values. This is a proposal for prepared code, **not approval to execute it**.
Before any actual insert, approved maintenance must independently inventory/validate those tables;
nonempty unknown/mixed predecessor state must fail closed rather than reset or overwrite data.

The five new treatment lines legitimately become part of base detail's complete ingredient list.
Before profile rollout, Codex must independently update only the affected exact fixture-ID
expectations for the new profile while retaining the original v1 expectations: P2/R2 appends I1,
P2/R3 appends I2/I3, P3/R5 appends I4 and P8/R10 appends I5 (new resource ingredient namespace).
Position10 keeps original Position1 lines first. Do not weaken assertions to merely contain old
lines or derive expected IDs from query output. Root plans/revisions, list counts, targets and
steps stay unchanged. This is an explicit fixture-version evolution, not a behavior correction.

Source-provenance caution for the profile step: the v1 fingerprint includes the closed profile
selector. Adding another selector changes source provenance even with identical v1 data. Plan an
explicitly reviewed source-only manifest provenance update preserving every old table/count/hash,
schema/migration/fixture hash and prior evidence; do not blindly regenerate assets to hide drift.
All affected existing preflight readers require targeted verification when that shared code changes.
