# Inventory ingredient selections implementation plan

> **For agentic workers:** Execute this single bounded task through the selected Antigravity/Gemini file transport. Follow executing-plans and test-driven-development without spawning or launching agents. Repository ownership and commit rules override generic skill defaults.

**Goal:** Accept a list of ingredient selections, each containing an optional kind and canonical ID, so one inventory read can select all hops plus one specific malt without double counting.

**Architecture:** Within one selection combine supplied fields with AND; combine selections with OR. Apply the resulting predicate inside the existing owner/archive/status constraints before aggregation, counts and pagination. Separate common and detailed query inputs and pages while retaining the three handler classes and folder organization.

**Tech stack:** Existing pinned SDK 10.0.401, EF Core 10.0.12, Npgsql/provider 10.0.3, xUnit 2.9.3 and CSharpier 1.3.0; no dependency changes.

**Spec:** User-approved chat design of 2026-10-11: a list of `InventoryIngredientReference` pairs; AND within each element, OR between elements; unspecified/empty list means all; empty elements invalid; overlaps do not duplicate stock. The user explicitly confirmed the list. This plan specifies that approved change to the existing [stock scenarios](../specs/2026-10-10-application-inventory-queries-design.md), [package/reservation scenarios](../specs/2026-10-10-application-inventory-packages-reservations-design.md) and [folder structure](2026-10-11-inventory-contract-folders.md). Existing unrelated invariants remain authoritative.

## Global constraints and ownership

- ID: `APP-INV-SELECT-01`, round 0. Primary root `D:\Projects\brewbotappfromscratch`, ordinary branch `feat/application`, baseline commit in mailbox. Do not create worktrees.
- Selected executor remains Antigravity/Gemini in file mode. Check session, STOP, exact task/root/branch/baseline and atomically claim READY before editing. Only Gemini writes task files while RUNNING.
- Preserve trusted actor identity: one actor UserId read per operation, never an input or selection property; authentication/permission/cancellation checks precede query validation; enforce ownership at persistence boundaries independently of OR branches.
- Preserve default archive/empty/status rules, canonical units, amount meanings, root grouping, deterministic ordering, cancellation propagation, same-context scoped DI and read-only operation. `GetPackageAsync` is unchanged.
- No alias/name lookup, fuzzy search, descendants, calculators, SQL tools, runtime AI adapters, schema/migrations, database map changes, legacy data, dependencies, Cloud work or handler consolidation.
- Preserve unrelated local AGENTS.md edits, infrastructure review and canonical search drafts. Do not edit/stage/format or attribute these files. Do not rewrite historical reports/specs.
- Implementer does not commit/merge/push/publish. Only Codex accepts and commits after a stopped RESULT. Main integration requires final user acceptance.

## Contract design

All Application paths in this section are relative to `server/src/BrewBotApp.Application/Inventory/`. Keep matching namespaces and one main responsibility per file.

### Inputs

Create `Models/Ingredients/InventoryIngredientReference.cs`:

```csharp
namespace BrewBotApp.Application.Inventory.Models.Ingredients;

public sealed record InventoryIngredientReference(
    string? IngredientKind = null,
    Guid? CanonicalIngredientId = null
);
```

Rename `Models/Queries/InventorySummaryQuery.cs` to `Models/Queries/InventoryDetailedQuery.cs` and replace its scalar subject fields with a collection. Add a separate common query:

```csharp
// Models/Queries/InventoryDetailedQuery.cs
public sealed record InventoryDetailedQuery(
    IReadOnlyList<InventoryIngredientReference>? Ingredients = null,
    bool IncludeArchived = false,
    bool IncludeEmpty = false,
    int Offset = 0,
    int Limit = 50
);

// Models/Queries/InventoryCommonQuery.cs
public sealed record InventoryCommonQuery(
    bool IncludeArchived = false,
    bool IncludeEmpty = false,
    int Offset = 0,
    int Limit = 50
);
```

Update existing `Models/Filters/` records:

```csharp
public sealed record InventoryBalanceFilter(
    IReadOnlyList<InventoryIngredientReference>? Ingredients = null,
    bool IncludeArchived = false,
    bool IncludeEmpty = false
);

public sealed record InventoryPackageFilter(
    IReadOnlyList<InventoryIngredientReference>? Ingredients = null,
    bool IncludeArchived = false,
    int Offset = 0,
    int Limit = 50
);

public sealed record InventoryReservationFilter(
    Guid? InventoryItemId = null,
    IReadOnlyList<InventoryIngredientReference>? Ingredients = null,
    int Offset = 0,
    int Limit = 50
);
```

No parallel scalar kind/ID properties or compatibility overloads remain on these inputs. `InventoryItemId` stays an independent AND filter for reservations. Selection IDs are exact canonical IDs; never infer descendants, IDs from names, or IDs from linked packages/plan ingredients.

### Results and methods

Replace `Models/Results/InventorySummaryPage.cs` with `InventoryDetailedPage.cs`; add `InventoryCommonPage.cs`:

```csharp
public sealed record InventoryCommonPage(
    IReadOnlyList<InventoryCommonBalance> Items,
    InventoryCommonQuery Query,
    int TotalRows,
    bool HasMore
);

public sealed record InventoryDetailedPage(
    IReadOnlyList<InventoryIngredientBalance> Items,
    InventoryDetailedQuery Query,
    int TotalRows,
    bool HasMore
);
```

Update `Queries/IInventoryQueries.cs` and `InventoryQueries.cs`:

```csharp
Task<QueryResult<InventoryCommonPage>> GetCommonAsync(
    InventoryCommonQuery query, CancellationToken cancellationToken = default);

Task<QueryResult<InventoryDetailedPage>> GetDetailedAsync(
    InventoryDetailedQuery query, CancellationToken cancellationToken = default);
```

Common accepts no subject filters by construction. Preserve common grouping by top root within kind and unit, totals computed before paging and errors for invalid hierarchy. The other handler interface method names and result types remain unchanged; their filter types now carry selections. Package and reservation pages still echo their typed query. Repository interface method names and return DTO type names stay unchanged; their filter and nested ingredient field shapes change as specified here and in the user amendment below. Preserve all non-ingredient payload fields and values.

### Validation, snapshots and semantics

- `Ingredients=null` and `[]` both impose no subject restriction. Echo null versus empty as supplied.
- Maximum 100 entries before any deduplication. Duplicates are valid but must never duplicate rows, sums, package counts or TotalRows.
- Null elements are invalid despite nullable annotations; an element with both fields null is invalid.
- Valid kinds are the same seven ordinal, case-sensitive values: Malt, Hop, Yeast, WaterAddition, Adjunct, FiningOrProcessingAid, Other. Empty/whitespace/unknown/wrong-case values are invalid; do not silently trim/normalize them.
- `Guid.Empty` is invalid. A syntactically valid unknown ID, or a kind/ID pair that does not match data, yields an empty match, not an extra lookup or error. An inconsistent branch must not suppress another matching OR branch.
- Shared selection validation belongs in `Validation/InventoryIngredientSelectionValidation.cs`, a public static utility (no artificial interface/DI for a static utility). It returns `QueryError?` through `Validate(IReadOnlyList<InventoryIngredientReference>? ingredients)` and exposes `public const int MaxSelections = 100`.
- Application validation order: access/cancellation, null query; reservation `InventoryItemId` if applicable; collection size; entries in order (null/empty pair, then kind, then ID); Offset; Limit. Common: access/cancellation, null query, Offset, Limit. Card validation is unchanged.
- Error kind is InvalidRequest. Error Field paths are `Ingredients` for oversized lists; `Ingredients[i]` for null/empty elements; `Ingredients[i].IngredientKind` and `Ingredients[i].CanonicalIngredientId` for individual fields. Use invariant decimal index formatting. Keep existing `query`, `InventoryItemId`, `Offset`, `Limit` paths.
- After access and null-query checks, copy the supplied collection once (`ToArray`) before validating entries and using it. Reject oversize before allocation. Use a query/filter `with` snapshot for persistence and echoed Query so original caller list mutations cannot change the selection between count and list. Preserve supplied order/duplicates; selection records are immutable. Auth failures must not enumerate the caller's collection. Snapshot is not a claim of atomic cross-command database consistency; preserve the existing transaction/isolation behavior.
- Persistence methods retain nonempty owner/null-filter guards and also reject malformed selection lists with `ArgumentException` before any database command, using the same validation utility. Do not allow an invalid empty element to become an unrestricted predicate when called directly. Preserve cancellation forwarding.

### Matching fields

| Scenario | Canonical ID compared | Kind compared |
| --- | --- | --- |
| Detailed balance | InventoryItem.CanonicalIngredientId | CanonicalIngredient.Kind when canonical-linked, otherwise stored InventoryItem.IngredientKind (existing semantics) |
| Package list/count | InventoryItem.CanonicalIngredientId | Stored InventoryItem.IngredientKind (existing semantics) |
| Reservation list/count | InventoryReservation.CanonicalIngredientId | CanonicalIngredient.Kind when canonical-linked, otherwise BrewPlanIngredient.IngredientKind |

The reservation fallback is the plan requirement's stored type, not the package's stored type: a reservation need not be bound to a package. A null effective kind never matches a kind-constrained selection, but may match a canonical-ID-only selection where applicable; null kind rows remain in unfiltered results. Never replace a missing reservation canonical ID with a plan/package canonical ID.

### Examples

```csharp
// All hops plus the exact Pilsner ingredient; no positional relation.
new InventoryDetailedQuery(Ingredients:
[
    new(IngredientKind: "Hop"),
    new(IngredientKind: "Malt", CanonicalIngredientId: pilsnerId),
]);

// All owned stock, grouped by top root and unit.
new InventoryCommonQuery();
```

Logical form: `owner AND archive/empty/status AND independent filters AND ((kindA AND idA) OR (kindB AND idB))`; absent fields within a valid element do not constrain that element. Paging and grouping follow filtering.

## Persistence implementation constraints

Modify only `server/src/BrewBotApp.Infrastructure/Repositories/InventoryRepository.cs` and, if useful, a private/internal static predicate helper under the same `Repositories/` directory. Build typed expression trees containing OR/AND and captured scalar values; combine/rebind lambda parameters without `Expression.Invoke`, `Compile`, delegates inside LINQ, raw SQL, string interpolation, external predicate libraries, client filtering, Union/Concat per selection, or per-selection database calls. Root owner/archive/status constraints must enclose every OR alternative.

Preserve one SELECT for detailed balance before Application grouping/paging; package and reservation list operations each execute exactly two SELECTs (count + page) regardless of selection count; card remains one. Use the same predicate builder for count/list parity. Filter before GroupBy/Select/materialization. No lazy loading, N+1, tracker changes or writes.

Codex resolved Context7 library `/dotnet/entityframework.docs` and queried dynamic, parameterized expression construction. The returned primary [EF performance guidance](https://github.com/dotnet/entityframework.docs/blob/main/entity-framework/core/performance/advanced-performance-topics.md) explains captured parameters versus literal constants; it does not prove this exact OR tree on pinned Npgsql 10.0.3. Real PostgreSQL translation tests below are mandatory. Implementer uses its own Context7 MCP first for any additional library/tool questions, and reports unavailability/coverage limits before official primary fallback.

## Exact change allowlist

- Application Inventory: the input/result moves/additions above; `IInventoryRepository.cs` only as necessary for documentation/imports; all three existing handler interfaces/classes for the approved behavior; new static selection validation utility; Inventory README. No other Application subsystem.
- Infrastructure: existing InventoryRepository and optional focused internal/static predicate helper; `DependencyInjection.cs` only if imports require it (no constructor/provider/context lifetime redesign).
- Existing inventory tests/fakes in `server/tests/BrewBotApp.Application.Tests/Inventory/`, plus `Common/QueryResultTests.cs` for changed DTO references; add focused selection tests there.
- Existing inventory repository/DI tests under `server/tests/BrewBotApp.Infrastructure.Tests/` and inventory PostgreSQL repository test files under `server/tests/BrewBotApp.Postgres.IntegrationTests/Repositories/`. Add focused selection cases/files in those directories. Reuse existing owned fixtures, locks, test support and maintained runner unchanged.
- Current tool catalog `docs/agent-tools/README.md`, `inventory/stock-summaries.md`, `inventory/packages-reservations.md`; this plan and assigned report. No runtime adapter.
- File transport bookkeeping outside Git. Unlisted required changes must be reported before scope expansion.

## Implementation and acceptance checklist

- [x] Read authority/contracts, verify baseline and exact selection, check STOP, atomically claim READY. Inventory all usages with `rg` before editing.
- [x] Adapt contract records, pages and compile-time consumers; establish a meaningful failing behavioral test for mixed OR selections before implementing predicate support. Compile failures alone are not red evidence. Intermediate focused builds/test runs are allowed before the final source edit; keep the red evidence under ignored `.artifacts/inventory-selections/`.
- [x] Implement snapshots/shared validation, handler forwarding and typed pages, then SQL-translatable predicates. Keep original physical amount/unit/unmapped identity semantics and all owner guards.
- [x] Adapt old single-filter tests using one selection per former kind/ID pair. Replace the old impossible common-subject-filter test with common query/behavior coverage; do not delete other assertions or weaken count/isolation/read-only checks.
- [x] Add behavioral tests for all three list handlers: null/empty list; one kind; one ID; mixed kind-only + different-kind exact ID; within-element AND mismatch; mismatch plus valid OR branch; duplicate/overlapping selections; no match; invalid kind/ID/null/empty element at nonzero indices; 100/101 boundary; field precedence and zero repository calls on invalid input.
- [x] Prove access failure precedes collection enumeration and validation, actor UserId is read once, and the original mutable list cannot alter persisted/echoed selection between count/list. Preserve and assert repository-origin cancellation propagation and same token, including count cancellation preventing list. Verify units, null fields and paging metadata remain intact.
- [x] Add Infrastructure tests for the same OR/AND outcomes, null/unmapped kinds, duplicate handling, direct invalid-filter rejection and count/list parity. Keep DI scope separation assertions and GetPackage tests.
- [x] Prove real PostgreSQL selection semantics with fixtures containing Hop Magnum, another Hop, Malt Pilsner, another Malt, Yeast and unmapped rows plus foreign-owner rows matching each OR branch. Seed exact names/IDs deliberately; no ambiguous inferred dictionary identities.
- [x] On real PostgreSQL, test detailed/package/reservation mixed selection, ID-only, within-pair mismatch, duplicate/overlapping alternatives, null/empty no filter, no-match, exact-ID/no-descendant semantics, archive/empty/status rules and independent reservation InventoryItemId AND. Check total counts, sums, package counts and first/next/beyond-end pages with HasMore and no overlap. Overlapping selections must not inflate any values.
- [x] Prove the three Kind sources in the table using deliberate stored/canonical mismatches. Include canonical-only reservations and unmapped reservations whose plan kind differs from their package kind (and a null plan kind), without changing database schema. The plan kind controls the fallback; reserved/fulfilled amounts and past ExpiresAt remain unchanged.
- [x] Record sync and async reader/scalar/nonquery execution as needed to assert exact total command/SELECT counts, zero writes and empty tracker after each exercised operation. Detailed balance: one SELECT; package/reservation handlers: two; card: one. No hidden canonical lookups or per-selection commands.
- [x] Synchronize all five tool cards with new query/page type links, `ingredients` array of objects, defaults, max 100, exact fields/validation paths, OR/AND logic, source-specific kind semantics and complete examples. Common arguments have no Ingredients or scalar subjects; card arguments unchanged. Keep tool names/routing unchanged and adapters explicitly deferred. Update Inventory README and catalog revision guidance; verify changed Markdown local links/anchors.
- [x] Run the final gates below after the final source edit; inspect actual TRX and owned cleanup results. Mark only verified checklist items complete; report unmet criteria honestly.
- [x] Save the full assigned report with changed files, exact commands/exits/results and red/green evidence, actual CPU/concurrency/time, limitations, retained evidence and cleanup. Stop all task commands/writes, publish RESULT atomically with the exact report path and `commands_stopped=true`, then repeat shared scripted wait after TIMEOUT; report if the IDE cannot keep waiting.

## Final gates and evidence

Run sequentially from the primary root after final source edits:

```powershell
dotnet tool restore
dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore
dotnet csharpier format .
powershell -NoProfile -ExecutionPolicy Bypass -File artifacts/reusable/verify-inventory-queries.ps1 -EnvFile D:/Projects/brewbotappfromscratch/.env
git diff --check
```

The maintained runner checks style, performs one Release solution build with bare `-m`, then concurrently runs Application, Infrastructure and real PostgreSQL net10.0 projects with `--no-build --no-restore` and both test concurrency settings 0. Record actual logical processors and elapsed time. No test count target replaces behavioral coverage; current baseline is 278 tests. Fail on missing/malformed PostgreSQL configuration, never fake provider proof. Credentials stay outside Git/output. Every created database is exactly owned, <=63 bytes, with independent cleanup and maintained interruption-recovery support.

Raw logs/TRX remain in ignored `.artifacts/inventory-selections/` or the maintained runner's unique directory until acceptance. Clean only verified step-owned unnecessary resources; preserve evidence needed for unresolved checks and report cleanup failures. A prior task's filesystem deletion was rejected by automatic policy; do not retry that action or delete those retained directories.

**Assigned report:** `docs/superpowers/reports/2026-10-11-inventory-ingredient-selections-antigravity.md`.

## Codex acceptance and next step

Codex reviews only the stopped RESULT, checks every criterion against actual diff/evidence, independently runs final verification and commits reviewed source/tests/tool docs together. Record commit hash and cleanup outcome before any next assignment. Preserve unrelated local files and deferred search drafts. No main merge or push is part of this task.

## User amendment before implementation claim: shared ingredient reference in requests and responses

The user explicitly clarified that all related request AND response models must use the same type/canonical-ID value object. This amendment is part of the approved task, not a follow-up compatibility layer. Codex revised READY before Gemini claimed it. Re-read this complete current plan after claiming its current sequence; do not implement the previous draft.

### Shared model and list element

Use `Models/Ingredients/InventoryIngredientReference.cs`, namespace `BrewBotApp.Application.Inventory.Models.Ingredients`, as the neutral shared record containing `string? IngredientKind` and `Guid? CanonicalIngredientId` with null defaults. All three input selection collections and the balance filter are `IReadOnlyList<InventoryIngredientReference>? Ingredients`. Do not create or retain a second InventoryIngredientSelection type or duplicate kind/ID properties for compatibility. Query selection validation remains the static utility `InventoryIngredientSelectionValidation` in `Inventory/Validation`; its stricter selection rules apply only to inputs, never to database output identities. A result reference may legitimately have null fields or an unknown historical kind, which must be preserved rather than validated as a query selection.

### Exact response model changes

Paths are under Inventory/Models/Results. Replace the listed fields with one reference, leaving every other field in the same order/meaning:

- `InventoryIngredientBalance`: replace `Guid? CanonicalIngredientId` with `InventoryIngredientReference Ingredient`; remove the separate `string? IngredientKind`. Keep InventoryItemId, Name, Unit, Amount and PackageCount. Reference fields contain the same ID and effective kind previously returned.
- `InventoryPackageSummary`: replace `Guid? CanonicalIngredientId` with `InventoryIngredientReference Ingredient`; remove separate IngredientKind. Keep Id, CanonicalName, OriginalName, CurrentAmount, Unit and every property/date/concurrency field. Reference kind remains the stored package kind.
- `InventoryPackageDetails`: already contains InventoryPackageSummary; reuse that nested reference through Package.Ingredient, without another copy.
- `InventoryReservationSnapshot`: replace `Guid? CanonicalIngredientId` with `InventoryIngredientReference Ingredient`. Supply its kind using the reservation matching rule (canonical Kind if linked, otherwise plan-ingredient Kind). Keep all other fields and values, including optional package identity and amounts/status-time semantics. This adds a visible kind to the reservation result; project it in the same SELECT rather than loading entities or issuing lookups.
- `InventoryCommonBalance`: replace separate IngredientKind and RootIngredientId with `InventoryIngredientReference RootIngredient`. Its CanonicalIngredientId is the TOP ROOT group's canonical ID, not the leaf's ID. Keep RootName, Unit, Amount, PackageCount and IsUnmapped. For unmapped groups preserve their kind and a null canonical ID. Keep root/leaf identity explicit in naming/docs.
- All four page DTOs contain rows using these models and typed Query, so they reuse the same model transitively. There must be no parallel flattened scalar ingredient pair on these public inventory query/result records. Physical package IDs, InventoryItemId, PlanIngredientId, RootName and CanonicalName are distinct data and remain separate.

### Consumers, tests and tool cards

Update all affected projections, aggregation code, fakes, DI tests, Application/Infrastructure/PostgreSQL assertions and current tool cards in this task. Use `Ingredient.CanonicalIngredientId`, `Ingredient.IngredientKind`, or common `RootIngredient.*`; verify every public inventory input/output is covered, including card results via Package.Ingredient. Do not rewrite persistence rows, Domain, Canonical hierarchy node contracts or unrelated modules to fit this DTO shape. Existing hierarchy repository data remains a different internal read contract.

Add behavioral assertions that the same shared record type is used by all relevant request and response shapes, by consuming typed references in real scenarios rather than reflection-only shape tests. Verify projected reference values for mapped/unmapped/unknown kinds and null IDs, common top-root vs leaf, package stored-vs-canonical mismatches and reservation canonical/fallback/null plan kinds. Preserve exact query counts, paging, owner boundaries, aggregate sums, null/unknown information and cancellation. No new per-row lookups or tracker effects.

Update all five tool descriptions, source links, successful-response field paths, sample outputs and routing examples. Document input `ingredients` arrays and response `ingredient` / common `rootIngredient` fields, with root-vs-leaf semantics. Adapter JSON names remain a proposal because runtime tools are deferred. Replace stale scalar canonicalIngredientId/ingredientKind input examples; keep query error paths indexed by Ingredients and unchanged general fields. GetPackage input stays PackageId, but its output uses Package.Ingredient.

After the final source edit execute the original final gates and full behavioral matrix. The assigned report must include this user amendment and a coverage map from each affected input/output record to its shared-reference use. Stop all writes/commands before RESULT as before.