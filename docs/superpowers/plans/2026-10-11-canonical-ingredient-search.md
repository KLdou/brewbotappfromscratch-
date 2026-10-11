# Canonical ingredient search implementation plan — APP-CAN-01

> For agentic workers: use executing-plans for this single bounded task. The repository's
> selected Gemini/file workflow overrides skill defaults: do not spawn extra workers, launch
> an agent CLI/API or commit. Codex independently reviews, verifies and commits the result.

**Goal:** Resolve exact case-insensitive canonical names/aliases into paged candidates, preserving
ambiguity, for API and future AI reuse.

**Architecture:** A scoped Application query authorizes/validates and calls a global projected
search repository; the existing scoped UoW/Npgsql implements COUNT and LIST. No LLM dependency.

**Tech stack:** SDK 10.0.401/net10.0; EF Core 10.0.12; Npgsql and EF provider 10.0.3;
xUnit 2.9.3; pinned CSharpier 1.3.0. Keep lockfiles/dependencies unchanged.

**Spec:** [canonical ingredient search design](../specs/2026-10-11-canonical-ingredient-search-design.md).

**Status:** user-authorized next step, reconciled against accepted selector commit
`6022bd4c584a59eb0aa5e5b78ffebda8904deade` after APP-INV-SELECT-01-C1.
Execute only after a separate READY for APP-CAN-01 with the actual baseline hash. The user
explicitly authorized the Common promotion and alias-search implementation after current-task
acceptance. Do not repeat that approval question. Stay on feat/application; no main merge before
final feature acceptance.

## Assignment and global constraints

- Proposed task APP-CAN-01, round 0, Antigravity/Gemini file transport if the existing continuous
  session remains active. Current session is 8de39634-c182-4c3c-9a46-e1d5dfe3d8ff; preserve its
  explicit choice. The selector family, including correction C1, is independently accepted
  and committed; its DONE/acceptance record must precede this task's READY.
- Primary checkout `D:/Projects/brewbotappfromscratch`,
  branch `feat/application`. Resolve the accepted selector commit from its acceptance ledger
  and verify HEAD before assigning; record the actual READY baseline hash in the mailbox.
- Read AGENTS.md, GEMINI.md, collaboration/file protocol, the spec, fresh-start decision,
  source requirements §§2–7/71/88/89, UI read-model rules and current tool catalog.
- Preserve existing unaccepted feature commits. Do not merge main or create linked worktrees.
- Only one implementer edits assigned files during RUNNING; stop commands/writes before RESULT.
- No Cloud work, schema/migrations/imports, dictionary/stock writes, dependencies/lockfile changes,
  inventory filtering behavior/descendant changes, generic UoW/repository changes, API or runtime AI adapters.
  Only the specified mechanical shared-model promotion may touch existing inventory code.
- Context7 first for documentation, resolve before query and verify against pinned versions.
  If unavailable/insufficient, report the limitation and use official sources.
- Braces on every body, lowerCamel private fields without underscore, instance fields with this,
  interfaces/constructor DI for behavioral dependencies. No default actor or nested provider.
- Keep artifact logs/evidence in ignored `.artifacts/canonical-ingredient-search/` or the runner's
  unique ignored run directory; preserve relevant evidence until independent acceptance.

## Exact file ownership

Create Application:

- `server/src/BrewBotApp.Application/Common/Models/Ingredients/IngredientIdentity.cs` — promote
  and rename the accepted InventoryIngredientReference record, preserving fields/defaults.
- `server/src/BrewBotApp.Application/Common/Validation/IngredientSelectionValidation.cs` —
  promote the accepted input-only static validator without semantic changes.
- `server/src/BrewBotApp.Application/Canonical/ICanonicalIngredientSearchRepository.cs`
- `server/src/BrewBotApp.Application/Canonical/Queries/ICanonicalIngredientQueries.cs`
- `server/src/BrewBotApp.Application/Canonical/Queries/CanonicalIngredientQueries.cs`
- `server/src/BrewBotApp.Application/Canonical/Models/Queries/CanonicalIngredientSearchQuery.cs`
- `server/src/BrewBotApp.Application/Canonical/Models/Results/CanonicalIngredientCandidate.cs`
- `server/src/BrewBotApp.Application/Canonical/Models/Results/CanonicalIngredientMatchStatus.cs`
- `server/src/BrewBotApp.Application/Canonical/Models/Results/CanonicalIngredientSearchPage.cs`

Create implementation and tests:

- `server/src/BrewBotApp.Infrastructure/Repositories/CanonicalIngredientSearchRepository.cs`
- Optional private/internal static expression helper in that repository directory, for
  parameterized OR selections without Expression.Invoke/Compile/client filtering.
- `server/tests/BrewBotApp.Application.Tests/Canonical/CanonicalIngredientQueriesTests.cs`
- `server/tests/BrewBotApp.Application.Tests/Canonical/CanonicalIngredientSearchTestDoubles.cs`
- `server/tests/BrewBotApp.Infrastructure.Tests/CanonicalIngredientQueriesRegistrationTests.cs`
- `server/tests/BrewBotApp.Postgres.IntegrationTests/Repositories/CanonicalIngredientSearchDatabaseTests.cs`
- `docs/agent-tools/canonical/ingredient-search.md`
- `docs/superpowers/reports/2026-10-11-canonical-ingredient-search-antigravity.md`

Modify only:

- Accepted Inventory DTO/handler/repository/test consumers of InventoryIngredientReference
  and its static validator — type names/imports only for the promotion. Remove the old record
  and utility paths rather than keeping duplicate wrappers. Update Inventory README and current
  tool source links, preserving ingredient/rootIngredient JSON names and semantics. Enumerate
  exact affected paths below, reconciled by Codex with rg against the accepted selector commit.
- `server/src/BrewBotApp.Application/Common/Identity/ApplicationPermission.cs` — append CanonicalRead.
- `server/src/BrewBotApp.Infrastructure/DependencyInjection.cs` — two scoped registrations.
- `artifacts/reusable/verify-inventory-queries.ps1` — append the new PG class to non-Baseline filter.
- `artifacts/reusable/README.md` — mention canonical-search coverage, preserving prior commands.
- `docs/agent-tools/README.md` — add linked tool row with honest implementation/adapter status.
- `docs/agent-tools/inventory/stock-summaries.md` — link lookup for name/alias to existing ID filters.
- `docs/agent-tools/inventory/packages-reservations.md` — same link, no behavior changes.
- This plan's checkboxes and exact assigned full report.

Transport files are allowed only for coordination under the protocol. No unrelated formatting
diffs may be included. If required source lies outside this allowlist or the proposed SQL fails
translation, record the demonstrated issue and report before expanding scope or changing semantics.

### Reconciled mechanical promotion consumers

The following existing paths may change only for the identity/validator type names and imports.
Remove the old record/validator files after moving them to the new Common paths. All paths are
relative to `server/`; constructors, defaults, filtering, errors and output fields stay unchanged.

```text
src/BrewBotApp.Application/Inventory/Models/Filters/InventoryBalanceFilter.cs
src/BrewBotApp.Application/Inventory/Models/Filters/InventoryPackageFilter.cs
src/BrewBotApp.Application/Inventory/Models/Filters/InventoryReservationFilter.cs
src/BrewBotApp.Application/Inventory/Models/Ingredients/InventoryIngredientReference.cs
src/BrewBotApp.Application/Inventory/Models/Queries/InventoryDetailedQuery.cs
src/BrewBotApp.Application/Inventory/Models/Results/InventoryCommonBalance.cs
src/BrewBotApp.Application/Inventory/Models/Results/InventoryIngredientBalance.cs
src/BrewBotApp.Application/Inventory/Models/Results/InventoryPackageSummary.cs
src/BrewBotApp.Application/Inventory/Models/Results/InventoryReservationSnapshot.cs
src/BrewBotApp.Application/Inventory/Packages/InventoryPackageQueries.cs
src/BrewBotApp.Application/Inventory/Queries/InventoryQueries.cs
src/BrewBotApp.Application/Inventory/Reservations/InventoryReservationQueries.cs
src/BrewBotApp.Application/Inventory/Validation/InventoryIngredientSelectionValidation.cs
src/BrewBotApp.Infrastructure/Repositories/InventoryPredicateBuilder.cs
src/BrewBotApp.Infrastructure/Repositories/InventoryRepository.cs
tests/BrewBotApp.Application.Tests/Inventory/InventoryQueriesTests.cs
tests/BrewBotApp.Application.Tests/Inventory/Packages/InventoryPackageQueriesTests.cs
tests/BrewBotApp.Application.Tests/Inventory/Reservations/InventoryReservationQueriesTests.cs
tests/BrewBotApp.Infrastructure.Tests/InventoryPackageReservationRegistrationTests.cs
tests/BrewBotApp.Infrastructure.Tests/InventoryQueriesRegistrationTests.cs
tests/BrewBotApp.Infrastructure.Tests/Repositories/InventoryRepositoryTests.cs
tests/BrewBotApp.Postgres.IntegrationTests/Repositories/InventoryBalanceDatabaseTests.cs
tests/BrewBotApp.Postgres.IntegrationTests/Repositories/InventoryPackageReservationDatabaseTests.cs
tests/BrewBotApp.Postgres.IntegrationTests/Repositories/InventoryRepositoryDatabaseTests.cs
```

`Inventory/README.md` may update its folder tree and common-type usage guidance. Tool-card
source links and names change with the promotion; ingredient/rootIngredient wire names stay.
Add alias-to-inventory integration proof in the NEW canonical PostgreSQL test file, rather than
changing existing Inventory test behavior. Preserve the unrelated AGENTS.md working diff exactly;
never restore it from HEAD or a backup. Its preservation was recovered by Codex after C1.

## Single bounded task: search contracts, implementation and proof

- [x] **0. Codex pre-handoff reconciliation after predecessor acceptance.** Codex first
  compares the stopped accepted APP-INV-SELECT-01 contract to this design, verifies the exact
  promotion paths and records them in the assignment allowlist before publishing READY. The
  implementer, only after the claim in step 1, moves/renames the shared pair to Common/Models/Ingredients/IngredientIdentity
  and the validator to Common/Validation/IngredientSelectionValidation, adapting only type names
  and imports in Inventory consumers. Constructor fields/defaults, error paths, MaxSelections,
  filtering/paging and output field names/values stay unchanged. No Canonical-to-Inventory
  dependency, Domain/persistence-row rename or compatibility wrapper is introduced. Original
  Inventory regression cases must keep passing. This proposed next-task prerequisite becomes
  executable after predecessor acceptance and reconciliation under the user's subsequent
  authorization to proceed; do not modify the current running task.

- [ ] **1. Check baseline and create behavioral red tests.** Historical red evidence was not
  found at the report's claimed path during Codex review; do not claim that gate as verified.
  Implemented behaviors and actual final TRX were reviewed independently. Read mailbox identity/STOP, claim
  exact READY under exclusive lock. Test nullable constructors, actor auth and permission, query
  precedence/trim/bounds, call order and result interpretation before implementing behavior.
  All public signatures and candidate fields are copied exactly from the spec. A temporary
  NotImplementedException implementation may make tests compile; capture actual behavioral
  failures and commands before replacing it. A compilation failure alone is not red evidence.

  Example tests (use local fake names defined in the assigned test doubles):

  ```csharp
  [Fact]
  public async Task SearchAsync_SinglePageItemWithMultipleMatches_RemainsAmbiguous()
  {
      var actor = new CanonicalSearchActorFake(Guid.NewGuid(), canonicalRead: true);
      var candidate = new CanonicalIngredientCandidate(
          new IngredientIdentity("Malt", Guid.NewGuid()), "Pilsner", null, null, true
      );
      var repository = new CanonicalSearchRepositoryFake
      {
          TotalRows = 2,
          Items = [candidate],
      };
      var queries = new CanonicalIngredientQueries(repository, actor);
      var result = await queries.SearchAsync(new CanonicalIngredientSearchQuery(" Пилснер ", Limit: 1));
      Assert.True(result.IsSuccess);
      Assert.Equal("Пилснер", result.Value!.Query.Text);
      Assert.Equal(CanonicalIngredientMatchStatus.Ambiguous, result.Value.MatchStatus);
      Assert.Equal(2, result.Value.TotalRows);
      Assert.True(result.Value.HasMore);
      Assert.Equal(1, actor.UserIdReadCount);
      Assert.Equal(1, actor.PermissionCheckCount);
      Assert.Equal(new[] { "Count", "List" }, repository.CallOrder);
  }
  ```

  Also test NoMatch success, Unique, beyond-end Unique with no Items, normalized query echo and
  same normalized query passed to count/list. Invalid query/Text/Kind/Offset/Limit cases include
  simultaneous failures proving precedence, Guid.Empty actor, wrong permission and pre-cancelled
  token. No repository calls on those failures. Cover Ingredients null/empty, indexed validation,
  kind-only/ID-only/mixed OR/AND and 100/101 boundary; authorization must not enumerate input.
  Prove original collection mutation cannot change COUNT/LIST or echoed query selections.
  Cover typed Ingredient/ParentIngredient values and root nulls, preserving actual parent kind.
  Test exact exception identity and cancellation tokens for both repository calls; COUNT exceptions
  or cancellation prevent LIST. Do not wrap repository failure as no-match.

- [x] **2. Implement Application contracts and scoped handler.** Append CanonicalRead after
  InventoryRead. Keep trusted actor immutable from the caller's perspective. Implement access,
  validation and sequential count/list per spec; derive resolution from total rather than Items.
  Return existing QueryResult, no direct EF references in Application. Run focused behavior tests:

  ```powershell
  dotnet test server/tests/BrewBotApp.Application.Tests/BrewBotApp.Application.Tests.csproj --filter FullyQualifiedName~CanonicalIngredientQueriesTests -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0
  ```

- [x] **3. Implement projected global search repository.** Use existing scoped IUnitOfWork and
  shared predicate construction. Guard non-normalized/invalid direct repository input before SQL.
  Exact literal search implementation shape (typed query normalized first):

  ```csharp
  var pattern = query.Text.Replace("!", "!!").Replace("%", "!%").Replace("_", "!_");
  var matches = this.unitOfWork.GetTable<CanonicalIngredientRow>().Where(row =>
      (query.IncludeInactive || row.IsActive)
      && (EF.Functions.ILike(row.Name, pattern, "!")
          || row.Aliases.Any(alias => EF.Functions.ILike(alias, pattern, "!")))
  );
  // Apply the typed OR-of-AND selection expression as another Where before materialization.
  // Each entry compares optional IngredientKind to row.Kind and optional CanonicalIngredientId
  // to row.Id. Null/empty list adds no Where. Active/text restrictions always remain in force.
  ```

  If the accepted selector task has no suitable internal reusable expression helper, the
  following repository-private shape is sufficient; do not add a dependency or general query DSL:

  ```csharp
  private static Expression<Func<CanonicalIngredientRow, bool>> SelectionPredicate(
      IReadOnlyList<IngredientIdentity>? ingredients)
  {
      if (ingredients is null || ingredients.Count == 0)
      {
          return row => true;
      }

      Expression<Func<CanonicalIngredientRow, bool>> predicate = row => false;
      foreach (var ingredient in ingredients)
      {
          var kind = ingredient.IngredientKind;
          var id = ingredient.CanonicalIngredientId;
          Expression<Func<CanonicalIngredientRow, bool>> branch = row =>
              (kind == null || row.Kind == kind) && (!id.HasValue || row.Id == id.Value);
          var parameter = predicate.Parameters[0];
          var body = new ParameterRebinder(branch.Parameters[0], parameter).Visit(branch.Body)!;
          predicate = Expression.Lambda<Func<CanonicalIngredientRow, bool>>(
              Expression.OrElse(predicate.Body, body), parameter);
      }

      return predicate;
  }

  private sealed class ParameterRebinder(
      ParameterExpression source, ParameterExpression target) : ExpressionVisitor
  {
      protected override Expression VisitParameter(ParameterExpression node)
      {
          return node == source ? target : base.VisitParameter(node);
      }
  }
  ```

  Validate list entries first, then use `matches.Where(SelectionPredicate(query.Ingredients))`
  for BOTH count and list. Closure values are scalar parameters; do not replace them with
  input-specific literal Expression.Constant nodes. The outer active/text Where remains in place.

  COUNT uses matches.CountAsync(token); LIST uses Name/Id ordering, Skip/Take and candidate Select
  (including IngredientIdentity for the row and nullable parent navigation) before ToListAsync(token).
  ParentIngredient uses the parent's actual Id/Kind, not the child's kind. No whole-entity load/client-side
  filtering. Do not copy Context7's incorrect wildcard list blindly: PostgreSQL `%` and `_` are
  wildcards; the other tested punctuation is literal. Prove the final expression on pinned Npgsql.

- [x] **4. Wire and test DI.** Add scoped ICanonicalIngredientQueries/CanonicalIngredientQueries
  in AddBrewBotApplication, and repository interface/implementation in AddBrewBotPersistence.
  A no-actor scope must fail to resolve the handler; two simultaneously live scopes receive
  distinct actor/repository/handler instances and no accidental permission grant. Within a scope
  instances are reused. Do not introduce a default actor, nested provider or custom context factory.

- [x] **5. Add owned PostgreSQL acceptance fixture.** Reuse OwnedPersistenceFixture declared
  in `server/tests/BrewBotApp.Postgres.IntegrationTests/Persistence/UnitOfWorkDatabaseTests.cs`;
  use Lease.RuntimeDataSource, existing support ownership and cleanup procedures. Seed only this
  fixture's database using new canonical rows, unique CanonicalKey values, required Aliases and
  DefaultStockMode. Seed changes stop before recorder/reset and clear tracking before reads.
  Capture all sync/async reader/scalar/nonquery calls, not just async SELECTs. After every exercised
  read assert exact commands=2, SELECTs=2, writes=0 and empty ChangeTracker. Record actual worker
  processor count with DOTNET_WORKER_PROCESSOR_COUNT output.

  Required data pairs distinguish implementations: alias "Пилснер" finds Pilsner; lower/uppercase
  Latin and Cyrillic match; "Pils" does not match Pilsner unless explicitly present as alias.
  Two rows sharing an alias produce Ambiguous even with Limit=1. A direct name collision with
  another row's alias also stays Ambiguous. Duplicate name/aliases on the same row produce one
  candidate. Use an inactive match and optional wrong/correct selections to prove combined AND;
  OR alternatives must not bypass active/text matching. Prove mixed kind-only/ID-only/pair
  selections, overlaps, no match, null/empty lists and exact IDs without descendants.
  Names/aliases containing `%`, `_`, `!`, backslash and a quote must match themselves and not
  broaden results; add a SQL-looking string as a literal to prove parameterized data treatment.
  Use same-name siblings with deterministic IDs for paging; check first/last/beyond-end, total,
  HasMore and no overlaps. Verify root nulls, shared row/parent references and projected parent names.
  Add an Application-to-repository-to-stock scenario that resolves an alias, passes its returned
  IngredientIdentity as a stock selection under a trusted actor, and proves foreign stock
  is excluded. If no type restriction was requested, use a `with { IngredientKind = null }`
  ID-only copy. Prove a stored/canonical package-kind mismatch is included with that ID-only
  selection and follows existing semantics when Kind is explicitly retained. Candidate global
  identity must never provide/replace a user's actor identity.
  Test direct repository
  null/invalid/non-normalized inputs and pre-cancel before SQL. Include successful empty matches.
  Never substitute in-memory execution for these cases or skip because configuration is missing.

- [x] **6. Write the future tool card and update links.** Implement the exact card requirements
  in the spec, catalog row and links from existing stock/package cards. Document trusted actor,
  CanonicalRead, defaults, normalized literal matching, TotalRows-based resolution, live pagination,
  errors, Ingredients array/OR-of-AND semantics and shared ingredient/parentIngredient response
  fields, and no runtime adapter. Preserve common-only-all-stock routing and exact-ID list filters.
  Check every local Markdown link and heading anchor. Do not implement descendant inclusion here.

- [x] **7. Extend the maintained runner and run final gates once source is final.** Preserve
  the three existing inventory PG filter alternatives and add
  `|FullyQualifiedName~CanonicalIngredientSearchDatabaseTests` only outside Baseline mode.
  Keep one final Release build with bare -m, then independent projects concurrently with net10.0,
  --no-build --no-restore and MaxCpuCount/MaxParallelThreads=0. Preserve locks, cleanup and fail
  behavior; do not add fixed CPU caps or weaken PG proof. Run sequentially:

  ```powershell
  dotnet tool restore
  dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore
  dotnet csharpier format .
  powershell -NoProfile -ExecutionPolicy Bypass -File artifacts/reusable/verify-inventory-queries.ps1 -EnvFile D:/Projects/brewbotappfromscratch/.env
  git diff --check
  ```

  The runner executes check-code-style.ps1 itself before the final build. Restore solution first
  only if needed. Do not print credentials/env contents. Check actual TRX names/counters and
  cleanup JSON, not only exit/check boxes; prove the new PG class actually ran. Record logical
  CPUs, exact concurrency, elapsed and commands/exits; no legacy test-count target is imposed.

- [x] **8. Handoff stopped result.** Save full assigned report with task identity, changed files,
  exact evidence and results, limitations, cleanup failures/retained paths with reasons and
  confirmation all task writes/commands stopped. Clean unnecessary step-owned artifacts without
  touching retained previous-task evidence or foreign resources. No commits. Atomically publish
  RESULT for this ID with the exact report path and commands_stopped=true; then run shared Gemini
  wait with PreviousTaskId APP-CAN-01 and own RESULT sequence. TIMEOUT continues the same wait;
  inability to keep an IDE turn waiting must be disclosed, not replaced with a background watcher.

## Codex acceptance and next authorized slice

Codex reviews stopped source/tool cards, independently runs final gates, makes a focused commit
containing contract and corresponding tools together, then records hash before another handoff.
At most three correction rounds. Main merge still needs user final feature acceptance; no push.

After APP-CAN-01 acceptance, propose APP-INV-03 for explicit Exact versus SelfAndDescendants
scope per selected canonical node, reusing the list-of-pairs semantics. Default Exact preserves
current behavior; Common remains only the all-stock overview. Examples: Base Malt includes
Pilsner/Pale Ale descendants, Pilsner includes variants, Magnum stays exact by default. Define
missing nodes, cross-kind edges, cycles, overlaps, scope placement and bounded query counts in a
separate reviewed design before assignment. Search alone is not grouped stock retrieval.

## Preparation evidence and remaining handoff gate

Codex revised only these two independent next-step documents under the user's explicit parallel
documentation authorization. Baseline CanonicalIngredientRow and ApplicationPermission were read
through git show HEAD, not Gemini's partial source. Aliases is a stored text[] field; this plan
does not introduce a separate alias table or claim any search implementation already exists.

Context7 was resolved and queried again; its main-branch examples did not prove the exact pinned
array/ILIKE expression. The official primary fallback and required PostgreSQL proof are recorded
in the design. Local document links are checked before handoff. The user can review this design
while Gemini finishes; Codex must reconcile the final accepted source and concrete promotion
allowlist and record its commit before publishing APP-CAN-01 READY. The user has explicitly
authorized Common promotion and alias lookup after acceptance; do not repeat the approval
question. After APP-CAN-01 acceptance, run the two independent gpt-6.1-sol reviews requested
by the user, using [the review plan](2026-10-11-application-independent-review.md). Main integration
waits for final acceptance of the finished slice.
