# Application query reuse audit and proposed next task

Status note 2026-10-13: the inventory below describes the audited baseline. The user subsequently
approved removing per-domain read permissions and using two shared services. The authoritative
scope/signatures are now [the basic-read decision](../../decisions/2026-10-13-basic-read-access.md)
and [APP-QUERY-COMMON-01](../plans/2026-10-13-query-common-services.md); permission-preserving
recommendations below are historical. Recipe PostgreSQL acceptance is complete in commit
667c3e899aacbba98837a3353cf4fe8982442cea, including46 passing GET tests and explicit retirement of
the previous GET generation. The next refactor does not require a fixture refresh.

Date: 2026-10-13. Requested by user while APP-REC-01-C2 source acceptance was completing.
Read-only Codex audit; no refactor implementation or Gemini assignment has been published.

## Complete inventory

| Query class | Methods | Permission | Current validation order after access |
| --- | --- | --- | --- |
| InventoryQueries | GetCommonAsync, GetDetailedAsync | InventoryRead | common: null, paging; detailed: null, ingredient snapshot, paging |
| InventoryPackageQueries | ListPackagesAsync, GetPackageAsync | InventoryRead | list: null, ingredient snapshot, paging; detail: null, PackageId |
| InventoryReservationQueries | ListActiveReservationsAsync | InventoryRead | null, optional InventoryItemId, ingredient snapshot, paging |
| CanonicalIngredientQueries | SearchAsync | CanonicalRead | null, required Text, ingredient snapshot, paging |
| RecipeQueries | ListRecipesAsync, GetVersionAsync | RecipesRead | list: null, paging, optional Text; detail: null, RecipeId, optional VersionId |

All 5 current concrete Query classes and 8 scenarios were read. Four private CheckAccess copies
plus canonical's inline equivalent implement the same cancellation/authentication/permission
sequence. Six paging validators repeat Offset>=0 and Limit1..200. Four ingredient-filter paths
repeat pre-copy length checks, ToArray, IngredientSelectionValidation.Validate and query snapshot
construction. Six HasMore calculations repeat safe widening to long before addition (five in
Application, recipe list in Infrastructure).

## Recommended first refactor

Use two explicit Application services with constructor DI and interfaces, registered in
AddBrewBotApplication. This follows the user's requested common-service direction while preserving
the existing local order of scenario checks.

1. **IQueryAccessService / QueryAccessService**, Common/Identity:

   `(Guid UserId, QueryError? Error) CheckAccess(ApplicationPermission permission,
   CancellationToken cancellationToken = default)`.

   Constructor consumes IApplicationActorContext. Permission is chosen by each query class,
   never supplied by an API/AI caller. Check cancellation first, then read trusted UserId once;
   Guid.Empty -> AuthenticationRequired; denied permission -> PermissionDenied; success returns
   trusted actor. No UserId input, actor caching or permission widening. All eight scenarios use
   the service, including canonical. Existing persistence owner predicates stay intact.

2. **IQueryRequestValidator / QueryRequestValidator**, Common/Validation:

   `QueryError? ValidatePagination(int offset, int limit)` and
   `(IReadOnlyList<IngredientIdentity>? Snapshot, QueryError? Error)
   SnapshotIngredients(IReadOnlyList<IngredientIdentity>? ingredients)`.

   Preserve exact error fields Offset, Limit, Ingredients and indexed IngredientSelection errors.
   Null ingredients remains null; empty input becomes a detached empty snapshot. Check max100
   before allocation, copy once, then use existing IngredientSelectionValidation rules on the
   copy. Never sort/deduplicate/reinterpret the OR list or the AND pair. Six paging callers and
   four ingredient-selection callers share these primitives. Both services can be scoped like
   the existing Application query dependencies.

Local query validators retain their specific null-query/required ID/text rules, sequence and
construction of query with applied normalized fields. Canonical requires nonblank exact text;
recipes treat blank text as no filter and search a literal substring. This distinction is part
of the existing contracts. Do not move all validation into a generic pipeline/base Query class,
decorator or default ordering. A shared service must not silently change which error wins.

## Other opportunities and boundaries

- HasMore's widened arithmetic is already correct. A shared pagination policy could eventually
  own it, but moving one-line arithmetic across Application/Infrastructure is not necessary to
  deliver this first task. Keep it unchanged to limit affected read code.
- Text trimming is duplicated only across two intentionally different contracts; retain local
  semantics in this first refactor. Later extraction must represent required vs optional text
  explicitly, without changing validation precedence or search behavior.
- Root hierarchy resolution, inventory aggregation, selected-version validation and SQL
  projections are scenario/domain-specific. They are not common request validation.
- CountMatchesAsync and ListMatchesAsync remain separate. The previously cancelled canonical
  optimization is not revived. No query-count or database performance claim is made by this audit.
- Public Application inputs/results/errors remain unchanged, so no artificial tool-card edit
  is required. Any discovered observable contract change must be excluded or designed separately
  with all affected cards updated; this task is behavior-preserving.

## Concrete prospective implementation scope

New interface/implementation files for the two services, the five Query classes listed above,
Infrastructure/DependencyInjection.cs, their Application tests/fakes and affected DI registration
tests. Adapt direct construction sites (currently many existing tests create query objects with
actor contexts) without changing scenario expectations or weakening ownership checks. Do not
edit repositories, DTOs, database/fixture/runner/schema code, adapters or dependency versions.
Actual exact-file allowlist belongs in the bounded Gemini assignment after the previous task's
commit/hash is recorded. Same Antigravity/file executor; no new model selection or worktree.

## Verification to require in the next assignment

- Characterize multiple simultaneous invalid inputs before extraction, preserving the inventory/
  canonical/recipe validation order and exact field names.
- Check canceled token before actor access; unauthenticated before permission lookup; denied
  access before request validation/repository invocation; all three permission choices.
- Pagination boundaries: Offset0/-1, Limit1/200/0/201, both invalid -> Offset.
- Ingredient null/empty/max100/101, invalid pair/kind/empty canonical ID, exact indexed errors
  and detached snapshot under later caller mutation. Keep pre-copy length guard.
- Keep existing end-to-end Application scenario tests, trusted owner/cancellation forwarding,
  DI missing-actor behavior, scoped actor/service lifetime and registration.
- Final prescribed formatting + one Release solution build bare -m. Run affected Application
  and Infrastructure pure projects concurrently --no-build/net10.0, parallel0, record actual CPU,
  exits, logs and whole-command timings. No legacy test-count target.
- No database read path/SQL changes are planned: under targeted integration policy select no
  GET or mutating suites for this refactor. The previous recipe task's pending PostgreSQL gate
  still must be completed separately; this audit does not bypass it.

Next task candidate: APP-QUERY-COMMON-01. This is prepared scope, not an active assignment.
