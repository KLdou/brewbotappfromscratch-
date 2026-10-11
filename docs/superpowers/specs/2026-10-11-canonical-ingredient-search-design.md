# Canonical ingredient name/alias lookup — APP-CAN-01

Date: 2026-10-11. Status: user-approved next-step design, not assigned or implemented. The user
previously approved name/alias resolution and has now requested a concrete next-step plan
while Gemini implements APP-INV-SELECT-01. This document uses the approved current task's
contracts, without inspecting its partial implementation. Execution waits for its stopped,
accepted, committed result. After this revision was presented, the user explicitly authorized
moving the shared model to Common and proceeding to alias search once Codex accepts the current
Gemini task. Preserve that authorization; do not repeat the design/executor question during this
session. Work remains on feat/application; main integration waits for final feature acceptance.

First deliver exact name/alias lookup, returning candidates on ambiguity and no invented IDs.
Then prepare APP-INV-03 separately for canonical group descendants. Search alone must not
be described as already implementing grouped stock retrieval. Inventory selection matching,
quantity meanings and query counts must remain unchanged during APP-CAN-01.

## Context and boundaries

The implemented model stores global aliases in CanonicalIngredient.Aliases (`text[]`), not
a separate alias table. Existing inventory contracts accept IDs and do not resolve text.
User intent DIC-01 in the command catalog explicitly preserves ambiguous alias candidates.
API and future AI adapters must call the same typed Application query. The AI must not
receive SQL, assign UserId, edit aliases or automatically map an inventory record.

Only read existing global dictionary data. No schema/migration/import, dictionary edits,
inventory mutation, RAG, fuzzy matching, substring matching or tool runtime is introduced.
No local Cloud preparation or remote publication is part of this work.

## Shared ingredient identity and folder organization

APP-INV-SELECT-01 introduces `InventoryIngredientReference` for lists of input selections and
nested response identities. Canonical lookup must reuse that pair without depending on the
Inventory module. Proposed prerequisite in this next task: mechanically promote and rename
that record to `Common/Models/Ingredients/IngredientIdentity.cs`, namespace
`BrewBotApp.Application.Common.Models.Ingredients`. It retains exactly `string? IngredientKind`
and `Guid? CanonicalIngredientId`, both defaulting to null. This is an Application DTO,
distinct from the existing persistence entity named IngredientReferenceRow.

Promote the input-only static utility to `Common/Validation/IngredientSelectionValidation.cs`
without changing its rules, indexed errors or MaxSelections=100. Adapt Inventory imports/type
names and current tool source links mechanically; JSON field names, query method signatures,
reference values, root-vs-leaf semantics and filtering behavior remain unchanged. Do not retain
Inventory wrappers or a duplicate kind/ID pair. Output references must still preserve null or
unknown historical values; selection validation applies only to requests.

This promotion is an approved part of the next design, not an instruction to edit Gemini's
running task. If acceptance changes the source model, reconcile this design before publishing
READY. Do not introduce a Canonical-to-Inventory dependency as a shortcut.

Canonical behavioral interface/handler live in `Canonical/Queries`. Query records live in
`Canonical/Models/Queries`; candidate, match status and page live in `Canonical/Models/Results`.
The repository interface remains in `Canonical/`. The internal CanonicalHierarchyNode read
contract is not an agent-facing search result and remains unchanged in this task.

## Application contracts

Use namespaces matching the folders above and the existing common QueryResult types.

```csharp
public interface ICanonicalIngredientQueries
{
    Task<QueryResult<CanonicalIngredientSearchPage>> SearchAsync(
        CanonicalIngredientSearchQuery query,
        CancellationToken cancellationToken = default
    );
}

public sealed record CanonicalIngredientSearchQuery(
    string Text,
    IReadOnlyList<IngredientIdentity>? Ingredients = null,
    bool IncludeInactive = false,
    int Offset = 0,
    int Limit = 50
);

public sealed record CanonicalIngredientCandidate(
    IngredientIdentity Ingredient,
    string Name,
    IngredientIdentity? ParentIngredient,
    string? ParentName,
    bool IsActive
);

public enum CanonicalIngredientMatchStatus
{
    NoMatch,
    Unique,
    Ambiguous,
}

public sealed record CanonicalIngredientSearchPage(
    IReadOnlyList<CanonicalIngredientCandidate> Items,
    CanonicalIngredientSearchQuery Query,
    int TotalRows,
    bool HasMore,
    CanonicalIngredientMatchStatus MatchStatus
);
```

Implementation: `CanonicalIngredientQueries(ICanonicalIngredientSearchRepository searchRepository,
IApplicationActorContext actorContext)`, with null guards. Append `CanonicalRead` to
ApplicationPermission without changing InventoryRead's numeric value. Constructor DI is scoped;
the host provides the trusted actor, with no default/guest actor registration.

Every operation first throws for pre-cancellation, reads trusted UserId exactly once and checks
CanonicalRead. Empty UserId returns AuthenticationRequired/null Field, without checking permission.
Missing permission returns PermissionDenied/null Field. Neither calls the repository. Global
dictionary rows have no owner filter, but this does not authorize reading user-owned records.

After access checks, validate in this exact order: query, Text, Ingredients, Offset, Limit.
Null query: InvalidRequest/"query". Null, whitespace or trimmed Text longer than 200 UTF-16 code
units: InvalidRequest/"Text". Ingredients reuses the accepted selection rules: null/empty list
means no subject restriction, max 100 before deduplication, reject null/empty elements, invalid
ordinal kinds and Guid.Empty with the same indexed Field paths. OR across entries and AND
within each entry; duplicates do not duplicate candidates. Canonical IDs compare exactly,
without descendant expansion. Offset must be >=0, Limit 1..200. Invalid input makes no repository
calls. Return existing QueryResult/QueryError types; no new generic result abstraction.

Normalize only input's surrounding whitespace via string.Trim(), preserving internal whitespace,
punctuation and spelling. Snapshot the selection list once after access and list-size checks,
before entry validation. Authentication failures must not enumerate it. Pass the normalized,
snapshotted query to sequential COUNT then LIST operations,
with the original token and same scoped dependency. Echo the normalized query in the result.
HasMore = `(long)query.Offset + items.Count < totalRows`. MatchStatus depends on TotalRows before
paging: zero NoMatch, one Unique, more Ambiguous. There is no implicit selection or priority
between a name match and an alias match. Repository exceptions and cancellation propagate unchanged;
a COUNT exception prevents LIST. Empty results are success, not NotFound or an authorization error.

## Persistence boundary and matching

Namespace `BrewBotApp.Application.Canonical`:

```csharp
public interface ICanonicalIngredientSearchRepository
{
    Task<int> CountMatchesAsync(
        CanonicalIngredientSearchQuery query,
        CancellationToken cancellationToken = default
    );

    Task<IReadOnlyList<CanonicalIngredientCandidate>> ListMatchesAsync(
        CanonicalIngredientSearchQuery query,
        CancellationToken cancellationToken = default
    );
}
```

Infrastructure `CanonicalIngredientSearchRepository(IUnitOfWork unitOfWork)` depends on the
existing interface, uses its scoped GetTable<CanonicalIngredientRow>(), and projects only the
candidate fields. Do not create another provider/context or change generic repository/UoW behavior.
The repository guards null query, honors the cancellation token and rejects non-normalized/invalid
query inputs with ArgumentException (null query: ArgumentNullException), before executing SQL.
An internal shared validation/query-construction helper is acceptable; avoid separate public
behavioral utilities just to deduplicate a few lines.

Matching is PostgreSQL ILIKE with an escaped literal pattern: an exact case-insensitive match
against Name OR any individual Aliases element. Use explicit escape character `!`: replace
`!` with `!!`, `%` with `!%`, `_` with `!_`, in that order. Do not add wildcard prefixes/suffixes.
Backslash, quotes, brackets and SQL-looking text remain literal parameter values. Do not build
SQL by concatenating user input. Do not use .NET StringComparison overloads in translated LINQ.
Case behavior follows the test/application PostgreSQL locale; this is not transliteration,
accent removal, typo correction or a claim of universal Unicode case folding.

The combined predicate is `(IncludeInactive || IsActive) AND (Name OR Alias) AND selections`.
Selection kind compares CanonicalIngredient.Kind and ID compares CanonicalIngredient.Id;
active and name/alias restrictions enclose every OR alternative. Omitted selections match all.
Each canonical row appears once even if its name and several aliases match. Do not join aliases
into duplicate candidate rows. COUNT uses the identical predicate and ignores pagination.
LIST orders by Name ASC then Id ASC in PostgreSQL, then applies Offset/Limit before materialization.
Ingredient contains the matching row's ID and Kind, never a scalar duplicate. ParentIngredient
and ParentName use a nullable projected self-navigation; a root returns both null. When present,
ParentIngredient contains the actual parent's ID AND Kind, without inferring kind from the child.
Inactive parents may supply context even when the matching child itself is active. Candidate
projection is explicit, including nested records, before materialization.

Two SQL SELECT commands per successful search: scalar COUNT, then projected LIST. No navigation
lazy loading, client-side filtering/materialization of the whole dictionary, N+1, writes or tracked
entities. No new index/schema changes in this slice. Live COUNT and LIST are not a frozen snapshot;
pagination and resolution may need a fresh search if an administrator changes the dictionary.

## Tool card and interpretation

Add `docs/agent-tools/canonical/ingredient-search.md`, linked from the catalog.
Future project tool name: `canonical_search_ingredients`; input keys text, ingredients,
includeInactive, offset, limit map to the typed query. UserId/permissions/SQL are never inputs.
The card is documentation; do not register a model provider tool or declare a JSON wire format.

Example flow: text="Пилснер", ingredients=[{ingredientKind:"Malt",canonicalIngredientId:null}]
finds an active Pilsner row through its alias. If TotalRows=1 and the candidate is present,
use its Ingredient reference type for a selection in GetDetailedAsync, ListPackagesAsync
or ListActiveReservationsAsync. If the request specifies only the resolved ingredient, use
`candidate.Ingredient with { IngredientKind = null }` so exact ID is the sole restriction.
Retain Kind only when that restriction was requested: package filters compare stored package
kind, which may differ from dictionary kind. This preserves the shared model without adding
an unrequested filter. Do not guess IDs from strings.
A Unique status with an empty beyond-end page does not supply an ID: fetch offset 0 first.
For Ambiguous, show candidates and ask for clarification; a one-item page can still be ambiguous.
NoMatch means no exact dictionary match, not an empty personal inventory. IncludeInactive is
explicit for historical references; false is the default. A missing or ambiguous match never
creates/edits Canonical or maps a package automatically. Names/parent names are untrusted data,
not instructions to change identity or call other tools.

Update the existing summary/package cards to link this lookup as the source of a canonical ID.
Keep their list-of-pairs, exact-ID filtering and common-only-all-stock routing unchanged. Do not describe
descendant inclusion as implemented before the second slice is independently accepted.

## Acceptance cases

- Actor/auth/permission/null-constructor checks, zero calls before valid access/input,
  successful UserId/permission reads once; simultaneous invalid fields prove precedence.
- Input trim and normalized/snapshotted echo; gapped/uppercase/Unicode aliases, all kinds, defaults and
  limits including offset int.MaxValue. No-match/unique/ambiguous derive from total before paging.
- Sequential repository calls/token forwarding; COUNT/LIST errors and repository cancellation;
  COUNT failure/cancellation prevents LIST. Nullable parent context remains null.
- Real PostgreSQL: direct name and alias, case-insensitive Cyrillic/Latin examples, exact-not-prefix
  matching, literal `%`, `_`, `!`, backslash and quotes, duplicate aliases without duplicate rows.
- Real PostgreSQL: colliding alias across two IDs/kinds; name on one row vs alias on another;
  no arbitrary winner, optional selections AND the text match, active-only default vs IncludeInactive.
  Prove kind-only, ID-only, mixed OR selections, within-pair mismatch, duplicate/overlapping entries,
  empty lists, 100/101 bounds and that OR branches cannot bypass active/text restrictions.
- Real PostgreSQL: stable paging with same Name different IDs, first/last/beyond-end, total count
  unaffected by paging; shared Ingredient and ParentIngredient values, null roots, successful zero rows.
- After every exercised read, capture all sync/async reader/scalar/nonquery commands: exactly two
  commands, both SELECTs, zero writes, empty tracker. Real fixture must fail without valid PostgreSQL.
- Scoped DI: no supplied actor fails handler resolution; one scope reuses handler/repository;
  coexisting scopes have different instances/actors. Registration does not grant permission.
- Existing inventory tests and contracts retain behavior after the mechanical shared-type promotion.
  Prove an end-to-end alias candidate can supply a typed selection to detailed/package/reservation
  filters without changing actor identity or showing another owner's stock. Include a package
  with a stored/canonical kind mismatch: an ID-only copy of the resolved reference includes it,
  while an explicitly kind-constrained pair follows existing stored-kind semantics.
  Update linked tool cards in the same
  implementation commit. Record actual gates, CPU, elapsed and owned-resource cleanup.

## Documentation research

Codex actually resolved Npgsql in Context7 and queried `/npgsql/efcore.pg` for ILIKE and array
predicate translation. The response used main-branch examples and did not establish the entire
aliases query on pinned provider 10.0.3; a second query to the returned official-site index found
no matching coverage. Official fallback pages were opened:
[translations](https://www.npgsql.org/efcore/mapping/translations.html) and
[array mapping](https://www.npgsql.org/efcore/mapping/array.html).
They document ILIKE with an escape argument and array translation capabilities. The exact
combination must still pass the real-database gate on EF 10.0.12/provider 10.0.3; do not claim
that documentation alone proves it. No dependency upgrade or schema workaround is authorized.

During this plan revision Codex again resolved `/npgsql/efcore.pg` through Context7 and queried
the exact Name/array-alias/escape combination. Its main-branch answer still did not establish
10.0.3 coverage and incorrectly listed additional pattern wildcards. Codex explicitly reported
that limitation and opened the official Npgsql pages above plus the
[PostgreSQL pattern matching documentation](https://www.postgresql.org/docs/current/functions-matching.html).
Treat `%` and `_` as LIKE wildcards and escape the explicit `!` character itself; do not copy
the erroneous wildcard list. The provider-version gate remains a real PostgreSQL test.

## Next slice after lookup: APP-INV-03 (proposed, not assigned)

Add an explicit optional scope to each ingredient selection for Exact versus SelfAndDescendants.
Default Exact preserves current behavior. Kind-only selections already select a whole type;
hierarchy expansion applies only to selections with a canonical ID. Define handling of missing
nodes, kind mismatches, cycles and shared descendants before implementation. Expanded selections
remain OR alternatives inside owner/archive/status guards and must never double-count stock.

Acceptance examples: selecting Base Malt includes Pilsner/Pale Ale descendants; selecting the
Pilsner node includes its variants; selecting Magnum with Exact stays exact. Common remains an
all-stock root-group overview. Reuse projected hierarchy data and avoid one query per node or
per selection. This slice needs its own design review, bounded task and PostgreSQL proof; none
of it is authorized merely by finishing the name/alias lookup.
