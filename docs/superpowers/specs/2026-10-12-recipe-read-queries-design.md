# Owner recipe list and full version reads

Date: 2026-10-12. Status: design for the user's approved list + detailed-page scope.
The user selected these two scenarios together; a version-history listing is excluded.
Codex owns design/review/commits; Antigravity implements in the primary checkout.

## Purpose and boundaries

An owner can browse/search saved recipes and open the complete current or explicitly selected
accepted version. These are reusable Application queries, used later by API and AI adapters.
RecipeVersion remains separate from adapted BrewPlan revisions and actual BrewSession facts.
No calculation, recipe creation/editing, adaptation, stock read/write, public sharing, API,
authentication infrastructure, runtime tool adapter, migration or production schema change.

Authority: AGENTS.md; requirements sections 21–29 and 89;
docs/decisions/2026-10-07-fresh-start.md;
docs/decisions/2026-10-07-product-clarifications.md;
docs/decisions/2026-10-07-reuse-existing-ui.md;
docs/architecture/2026-10-07-ui-read-models.md;
docs/architecture/2026-10-07-database-design.md (recipe candidates/finalization);
docs/decisions/2026-10-11-targeted-integration-tests.md.

## Public Application contracts

Namespace root: BrewBotApp.Application.Recipes. One public DTO per file.

```csharp
public interface IRecipeQueries
{
    Task<QueryResult<RecipePage>> ListRecipesAsync(
        RecipeListQuery query, CancellationToken cancellationToken = default);
    Task<QueryResult<RecipeDetails>> GetVersionAsync(
        RecipeVersionQuery query, CancellationToken cancellationToken = default);
}

public sealed record RecipeListQuery(
    string? Text = null, bool IncludeArchived = false, int Offset = 0, int Limit = 50);
public sealed record RecipeVersionQuery(
    Guid RecipeId, Guid? VersionId = null, bool IncludeArchived = false);
public sealed record RecipePage(
    IReadOnlyList<RecipeSummary> Items, RecipeListQuery Query, int TotalRows, bool HasMore);
```

Queries never accept or assign UserId. `IApplicationActorContext` provides the immutable actor;
new `ApplicationPermission.RecipesRead` authorizes these owner reads. Order of processing:
throw if cancelled; require nonempty actor ID; check permission; validate/normalize query;
call repository with that actor ID. Invalid requests must not touch persistence.
Existing QueryResult/QueryError/QueryFailureKind are reused; cancellation is not converted to a
domain failure. Validate null query, nonempty RecipeId, nonempty supplied VersionId, Offset >= 0,
Limit in 1..200, trimmed Text length <= 200. Null/empty/whitespace Text becomes null.

## List behavior

Only actor-owned roots with State=Saved are eligible. Exclude ArchivedAt != null unless
IncludeArchived=true (which includes both archived and active). Visibility never grants access
to another owner's recipe. Search is literal case-insensitive substring of current Recipe.Name,
not version names, ingredients, notes or raw source. Percent, underscore and the chosen escape
character are escaped; parameterize the pattern. No wildcard, fuzzy or transliteration API.

Ordering is UpdatedAt descending then RecipeId ascending, before Skip/Take. TotalRows counts
eligible recipe roots with the same search/archive predicates, independently of the page.
HasMore uses a long intermediate: Offset + Items.Count < TotalRows. Empty and beyond-end pages
are successful. Separate count and page SELECTs are acceptable; do not promise a transactionally
frozen count/page snapshot under concurrent writes or change canonical search's count/list design.

RecipeSummary fields:
- RecipeId (Guid), Name (string), Visibility (string), CreatedAt/UpdatedAt (DateTimeOffset),
  ArchivedAt (DateTimeOffset?), CurrentVersion (RecipeVersionSummary, nonnull).
- RecipeVersionSummary: VersionId/RecipeId (Guid), RevisionNumber (int), NameSnapshot (string),
  ParentVersionId (Guid?), CreatedAt/AcceptedAt (DateTimeOffset, accepted only),
  BeerStyle (RecipeBeerStyle?, see below), Targets (RecipeTargets), CalculationPolicyId (Guid?).

Saved roots must point to an existing accepted version belonging to the same actor/recipe.
Do not select MAX(RevisionNumber) and do not silently replace or filter a malformed pointer.
If a materialized page root violates this invariant, return InvalidData for that page.

## Detail behavior

RecipeDetails contains Recipe (RecipeMetadata), CurrentVersionId (Guid), IsCurrent (bool),
Version (RecipeVersionSummary), Source (RecipeSource), Ingredients (IReadOnlyList<RecipeIngredient>),
and Steps (IReadOnlyList<RecipeStep>). RecipeMetadata contains the summary's root fields plus
InternalNotes/PublicNotes (string?) and CopiedFromRecipeId (Guid?). Notes/name here are current
root metadata, not immutable version history. Do not load another owner's copied-from recipe.

Resolve the saved owner recipe first within a bounded projection. For VersionId=null resolve
exactly CurrentVersionId. For an explicit VersionId, require same owner/recipe and AcceptedAt !=
null. Other owner, missing/proposed recipe, excluded archive, missing/wrong-recipe/unaccepted
explicit version return NotFound without revealing existence. A malformed current pointer gives
InvalidData, even when an older explicit version was requested. The DTO never returns a candidate.

RecipeTargets consists of decimal? TargetVolumeMl/TargetOgBrix/TargetFgBrix/TargetAbvPercent/
TargetIbu/TargetColorEbc/EfficiencyPercent and string? TargetVolumeBasis/EfficiencyBasis.
Return stored values only. Bases retain their existing vocabulary; volume is ml, gravity Brix,
alcohol/efficiency percent, bitterness IBU, color EBC. Preserve nulls and the persisted volume/
efficiency value/basis pairs; no default IntoFermenter, efficiency, alpha acid or zero.

RecipeBeerStyle: BeerStyleId (Guid), Standard/StandardVersion/DatasetRevision/Code/Name (string).
Project the referenced style identity, including inactive styles; this step does not expose ranges.
RecipeSource: SourceKind (string), SourceUrl/SourceName/SourceAuthor/SourceFormat (string?).
Do not expose SourceRaw, ProposalOperationId or an operation graph. CalculationPolicyId is a
reference only; no calculated result or formula/version claim is manufactured.

RecipeIngredient fields: IngredientId (Guid), Identity (existing IngredientIdentity),
DeclaredIngredientKind (string?), CanonicalName (string?), OriginalName (string), Amount (decimal),
Unit (string), Position (int), Stage (string), Notes (string?), ManufacturerName/CountryOfOrigin/
Form (string?), CropYear (int?), AlphaAcidPercent/ColorEbc/ExtractPercent/MoisturePercent/
ConcentrationPercent/DensityGPerMl (decimal?), ExtractBasis/ConcentrationBasis/GrainState (string?).
Identity uses canonical Kind when CanonicalIngredientId is known, otherwise the stored declared
kind; preserve DeclaredIngredientKind separately, including mismatches. CanonicalName is explicitly
the current dictionary name; OriginalName and every concrete property come from this version's
ingredient row. Never fill properties from current inventory/reference data. Unmapped ingredients
and unknown kinds remain representable. Amount uses stored g/ml/each, no conversion or grouping.
Order ingredients by Position ascending then IngredientId ascending.

RecipeStep fields: StepId (Guid), ParentStepId/IngredientId (Guid?), Kind (string), Position (int),
Name (string), Description (string?), DurationSeconds/RelativeOffsetSeconds (int?),
TemperatureMinC/TemperatureMaxC/PhMin/PhMax (decimal?), ExpectedMeasurement (string?).
Return all steps flat; ParentStepId retains hierarchy and IngredientId references this version's
ingredient collection. Deterministic transport order: ParentStepId nulls first then ascending,
Position ascending, StepId ascending. Position orders siblings; transport order does not assert
a global execution schedule. Time is seconds, temperature Celsius, pH unchanged.

## Persistence and composition

IRecipeRepository is an Application-owned interface returning QueryResult<RecipePage> and
QueryResult<RecipeDetails> for ListRecipesAsync(ownerId, normalizedQuery, ct) and
GetVersionAsync(ownerId, normalizedQuery, ct). Returning typed failure permits InvalidData without
nullable successful version DTOs or domain exceptions. RecipeQueries checks access/validation;
RecipeRepository owns persisted-invariant detection and projections. Constructors use typed DI.
Register both scoped in existing Infrastructure.DependencyInjection methods.

Use AsNoTracking and explicit Select before materialization. Apply actor predicates to roots,
versions and children. Do not expose EF rows/IQueryable to Application. List: count + bounded
page projection, no per-row lookup. Detail: at most four SELECTs (root/current validation,
selected version/style/source, ingredients, steps); this deliberate collection separation avoids
the ingredients × steps cartesian product. All child reads use the resolved immutable version ID.
No lazy loading, SELECT *, source_raw fetch, SaveChanges, migration or seeding in query execution.
DTOs retain enough identity to distinguish current root metadata, version snapshots and current
dictionary labels; no optimistic concurrency token is presented as RevisionNumber.

## Verification and fixed-fixture preparation

Current fixed source contains Saved roots whose versions have null AcceptedAt and lacks recipe
ingredient/step rows. New synthetic fixture source must cover two owners, accepted old/current
versions and a newer unaccepted candidate; proposed and archived roots; tied ordering/paging;
literal punctuation/wildcards; mapped/unmapped/mismatched-kind ingredients; null targets/properties;
full decimal targets/bases; sibling/nested steps and source/root-vs-version names/notes.
Include a separate malformed-current fixture for explicit InvalidData checks, with a distinctive
search name so ordinary successful list tests can target valid rows. Keep existing owners/IDs,
inventory/reservation/plan facts and exact Unified source/provenance untouched.

Persisted fixture manifests must cover all exposed recipe/version/ingredient/step/style facts,
not just the old subset of recipe columns. Add explicit table entries for recipe_ingredient,
recipe_step and beer_style. Reuse table-by-table reader ACL generation from the manifest; do not
widen ACLs or add hidden provisioning to GET. Current migration/schema hashes remain unchanged.
Database refresh is a SEPARATE operation requiring an explicit user request; this source task
must not run prepare-get-database, create/drop/write databases, read admin credentials, publish
new settings or retire old Ready generations. Existing GET settings and all databases are retained.

Pure behavioral tests cover access before persistence, query validation/normalization, result/error
forwarding and cancellation. Real GET tests cover SQL filtering/order/paging, ownership, accepted
selection, null/property/history semantics, zero writes, empty tracking and bounded command counts.
Requested new traits are recipes.list and recipes.detail. Until a separately approved refresh,
attempt these selected GET scenarios once, report stale preflight as pending verification and do
not bypass it. Full acceptance/commit requires their successful PostgreSQL execution afterwards.
Because source/live manifest preflight changes affect every reader, the post-refresh maintenance
check also selects the existing five GET families; this is shared-fixture impact, not permission
for any mutating/round-trip suite. Record exact discovered tests, CPU, settings, time and cleanup.

## Tool documentation

Create docs/agent-tools/recipes/list-details.md with future recipe_list and recipe_get_version
cards and link both in docs/agent-tools/README.md. Specify exact inputs/defaults/errors/permissions,
units/null/current-version semantics and examples; tools never accept actor UserId. Runtime
adapters remain unimplemented. Both cards travel with these Application contracts in one commit.

## Library evidence

Context7 resolved /npgsql/efcore.pg and queried the explicit ILike escape-character overload on
2026-10-12. Its main-branch examples are not a version pin. The overload is independently present
in the installed Npgsql.EntityFrameworkCore.PostgreSQL 10.0.3 XML, member
NpgsqlDbFunctionsExtensions.ILike(DbFunctions,string,string,string). EF Core is pinned 10.0.12,
Npgsql/provider 10.0.3, SDK 10.0.401; no dependency changes.
Reference: https://github.com/npgsql/efcore.pg/blob/main/src/EFCore.PG/Query/ExpressionTranslators/Internal/NpgsqlLikeTranslator.cs
Use an explicit escape such as !, escaping ! then % then _ before wrapping in %; backslash is
literal with that explicit escape. Confirm translation by compiled tests and real PostgreSQL.
