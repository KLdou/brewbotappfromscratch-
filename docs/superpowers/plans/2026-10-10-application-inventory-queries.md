# Application inventory queries implementation plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use subagent-driven-development or executing-plans to implement this plan task-by-task. Steps use checkbox syntax for tracking. Repository collaboration policy overrides skill defaults: Luna implements, Codex independently reviews and commits; no extra reviewer agents, implementer commits or automatic merge.

**Goal:** Provide reusable, authorized common/detailed inventory reads without HTTP, AI or brewing calculators.

**Architecture:** Application owns validation, trusted actor use, hierarchy traversal and read representation. Infrastructure projects owner-filtered scalar stock aggregates and relevant canonical nodes through the existing scoped UoW. Organize Application by business scenario from this first slice.

**Tech Stack:** SDK 10.0.401; net10.0; EF Core 10.0.12; Npgsql/Npgsql EF provider 10.0.3; xUnit 2.9.3; runner 4.0.0; Test SDK 18.10.1; existing PostgreSQL owned-database harness.

**Spec:** `docs/superpowers/specs/2026-10-10-application-inventory-queries-design.md` (user approved 2026-10-10).

## Global constraints

- Worktree: `D:/Projects/brewbotappfromscratch/.worktrees/application-inventory`, branch `feat/application-inventory`.
- One bounded assignment APP-INV-01; executor Luna `gpt-6-luna`, medium, isolated context. Follow-up corrections use the same executor, at most three rounds.
- Read root AGENTS.md, requirements, fresh-start and UI decisions; user-supplied current AGENTS.md overrides the historical worktree version. Do not restore removed performance rules from older copies.
- Context7 MCP first for documentation questions: resolve then query and check pinned versions; explicitly state missing coverage/unavailability before official primary fallback.
- No schema/migrations, legacy imports, canonical seeds, endpoints, AI tools, actual auth adapters, calculators, reservations/stock mutations, generic repository expansion, new packages or framework abstractions.
- Application remains BCL-only. Behavioral dependencies have interfaces and constructor DI; EF rows stay in Infrastructure. One main responsibility per file; file-scoped namespaces, four spaces, nullable enabled.
- Only trusted host code supplies immutable scoped UserId and permissions. No UserId/permission fields in query DTOs, writable actor properties, static mutable actor, permissive default, repository ownership bypass or identity reassignment.
- Keep existing package/reservation repository methods and DTO namespaces/semantics unchanged.
- Final revision: one solution build Release with bare `-m`, then independent test projects concurrently with `--no-build --no-restore --framework net10.0 -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`. Retain collection locks.
- PostgreSQL gates require real Npgsql, mandatory valid configuration, exact owned resources and runner cleanup after success/failure/interruption. Never clear global pools or touch application/old data.
- Implementer does not commit. Codex reviews stopped implementation, verifies, cleans task-owned evidence, makes focused Conventional Commit; merge to main waits for user's final feature acceptance.

## File map and allowlist

Paths relative to worktree. Namespaces match directories. Do not reorganize existing contracts.

| Files | Responsibility |
| --- | --- |
| `server/src/BrewBotApp.Application/Common/Identity/IApplicationActorContext.cs`, `ApplicationPermission.cs` | trusted readonly actor boundary and InventoryRead permission |
| `server/src/BrewBotApp.Application/Common/Queries/QueryResult.cs`, `QueryError.cs`, `QueryFailureKind.cs` | exclusive success/error representation |
| `server/src/BrewBotApp.Application/Inventory/Queries/IInventoryQueries.cs`, `InventoryQueries.cs`, `InventorySummaryQuery.cs`, `InventorySummaryPage.cs`, `InventoryCommonBalance.cs` | inventory scenario queries, orchestration and representation |
| `server/src/BrewBotApp.Application/Inventory/InventoryIngredientBalance.cs`, `InventoryBalanceFilter.cs`, existing `IInventoryRepository.cs` | compact aggregate persistence boundary shared with future scenarios |
| `server/src/BrewBotApp.Application/Canonical/ICanonicalHierarchyRepository.cs`, `CanonicalHierarchyNode.cs` | four-field global hierarchy projection |
| existing `server/src/BrewBotApp.Infrastructure/Repositories/InventoryRepository.cs`, new `CanonicalHierarchyRepository.cs` | scalar SQL projections through existing scoped UoW |
| existing `server/src/BrewBotApp.Infrastructure/DependencyInjection.cs` | scoped Application query and hierarchy registration |
| new `server/tests/BrewBotApp.Application.Tests/BrewBotApp.Application.Tests.csproj`, `packages.lock.json`, `Usings.cs`, `Inventory/InventoryQueriesTests.cs`, `Inventory/InventoryQueryTestDoubles.cs`, `Common/QueryResultTests.cs` | BCL-only behavioral tests, handwritten fakes |
| existing `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/InventoryRepositoryTests.cs`, new `CanonicalHierarchyRepositoryTests.cs`, `InventoryQueriesRegistrationTests.cs` | UoW projection/filter and scoped DI tests |
| new `server/tests/BrewBotApp.Postgres.IntegrationTests/Repositories/InventoryBalanceDatabaseTests.cs` | real SQL translation, isolation, aggregation and Application integration |
| existing `server/BrewBotApp.slnx` | new test project entry |
| new `artifacts/reusable/verify-inventory-queries.ps1`, `artifacts/reusable/README.md` | scoped repeatable verification, interruption cleanup and usage |
| this plan, approved spec, `docs/superpowers/reports/2026-10-10-application-inventory-queries-luna.md` | checklist, implementation status, full report |
| ignored `.artifacts/application-inventory/`, `.artifacts/owned-test-databases/`, `.superpowers/` | task evidence/ledger only, no credentials |

If a test needs a focused helper, keep it private in the listed test file; request a ruling before expanding production paths. Do not edit unrelated source or root workspace changes.

## Task APP-INV-01: Authorized inventory read slice

**Consumes:** existing `IUnitOfWork.GetTable<T>()`, `IInventoryRepository`, `InventoryItemRow`, `CanonicalIngredientRow`, `OwnedPersistenceFixture` in `Persistence/UnitOfWorkDatabaseTests.cs`, existing async-query test doubles and owned-database cleanup.

**Produces:** exact signatures below (one file per public main type).

```csharp
// Common.Identity
public interface IApplicationActorContext
{
    Guid UserId { get; }
    bool HasPermission(ApplicationPermission permission);
}
public enum ApplicationPermission { InventoryRead }
// Common.Queries
public enum QueryFailureKind
{
    AuthenticationRequired, PermissionDenied, InvalidRequest, InvalidData
}
public sealed record QueryError(QueryFailureKind Kind, string? Field = null);
public sealed class QueryResult<T> where T : class
{
    public T? Value { get; }
    public QueryError? Error { get; }
    public bool IsSuccess => Error is null;
    // Private constructors; factories throw for null and cannot create contradictory state.
    public static QueryResult<T> Success(T value);
    public static QueryResult<T> Failure(QueryError error);
}
// Inventory
public sealed record InventoryBalanceFilter(string? IngredientKind = null,
    Guid? CanonicalIngredientId = null, bool IncludeArchived = false, bool IncludeEmpty = false);
public sealed record InventoryIngredientBalance(Guid? CanonicalIngredientId,
    Guid? InventoryItemId, string Name, string? IngredientKind,
    string Unit, decimal Amount, long PackageCount);
// Add to IInventoryRepository, preserve existing members:
Task<IReadOnlyList<InventoryIngredientBalance>> ListIngredientBalancesAsync(
    Guid ownerId, InventoryBalanceFilter filter, CancellationToken cancellationToken = default);
// Canonical
public sealed record CanonicalHierarchyNode(Guid Id, Guid? ParentId, string Kind, string Name);
public interface ICanonicalHierarchyRepository
{
    Task<IReadOnlyList<CanonicalHierarchyNode>> ListNodesAsync(
        IReadOnlyCollection<string> ingredientKinds, CancellationToken cancellationToken = default);
}
// Inventory.Queries
public sealed record InventorySummaryQuery(string? IngredientKind = null,
    Guid? CanonicalIngredientId = null, bool IncludeArchived = false,
    bool IncludeEmpty = false, int Offset = 0, int Limit = 50);
public sealed record InventorySummaryPage<T>(IReadOnlyList<T> Items,
    InventorySummaryQuery Query, int TotalRows, bool HasMore);
public sealed record InventoryCommonBalance(string? IngredientKind,
    Guid? RootIngredientId, string? RootName, string Unit,
    decimal Amount, long PackageCount, bool IsUnmapped);
public interface IInventoryQueries
{
    Task<QueryResult<InventorySummaryPage<InventoryCommonBalance>>> GetCommonAsync(
        InventorySummaryQuery query, CancellationToken cancellationToken = default);
    Task<QueryResult<InventorySummaryPage<InventoryIngredientBalance>>> GetDetailedAsync(
        InventorySummaryQuery query, CancellationToken cancellationToken = default);
}
// Infrastructure.DependencyInjection extension methods
public static IServiceCollection AddBrewBotApplication(this IServiceCollection services);
// AddBrewBotPersistence retains signature; additionally registers hierarchy repository scoped.
```

- [x] **1. Establish behavioral test project and first failing examples.** Mirror pinned xUnit project configuration, with production reference ONLY Application. Add slnx entry and create lockfile using `dotnet restore server/tests/BrewBotApp.Application.Tests/BrewBotApp.Application.Tests.csproj --force-evaluate -p:RestoreLockedMode=false`. No dependency/version edits. Use immutable actor and repository fakes recording owner/filter/token/call counts, optional exceptions, supplied compact balances/nodes. Implement existing repository members in fake with explicit unsupported-operation failure, not unintended defaults.

Representative test (fake constructors should accept the shown input and capture calls):

```csharp
[Fact]
public async Task Common_uses_top_root_and_aggregates_before_paging()
{
    var owner = Guid.NewGuid();
    var root = Guid.NewGuid();
    var middle = Guid.NewGuid();
    var leaf = Guid.NewGuid();
    var pale = Guid.NewGuid();
    var stock = new InventoryRepositoryFake([
        new(leaf, null, "Pilsner variety", "Malt", "g", 1500m, 2),
        new(pale, null, "Pale Ale", "Malt", "g", 200m, 1)]);
    var hierarchy = new CanonicalHierarchyRepositoryFake([
        new(root, null, "Malt", "Base Malt"),
        new(middle, root, "Malt", "Pilsner"),
        new(leaf, middle, "Malt", "Pilsner variety"),
        new(pale, root, "Malt", "Pale Ale")]);
    var sut = new InventoryQueries(stock, hierarchy, new ActorFake(owner, true));
    var result = await sut.GetCommonAsync(new(Limit: 1));
    Assert.True(result.IsSuccess);
    var balance = Assert.Single(result.Value!.Items);
    Assert.Equal(root, balance.RootIngredientId);
    Assert.Equal(1700m, balance.Amount);
    Assert.Equal(3L, balance.PackageCount);
    Assert.Equal(1, result.Value.TotalRows);
    Assert.False(result.Value.HasMore);
    Assert.Equal(owner, Assert.Single(stock.Calls).OwnerId);
}
```

- [x] **2. Capture a genuine RED run before implementing behavior.** `dotnet test server/tests/BrewBotApp.Application.Tests/BrewBotApp.Application.Tests.csproj -c Release --no-restore --filter FullyQualifiedName~Common_uses_top_root_and_aggregates_before_paging -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`. Record expected missing-contract/compiler or behavioral failure. Add contracts and implementation incrementally, repeat focused tests for meaningful new behavior.
- [x] **3. Implement Application contracts and queries.** Constructor receives stock repository, hierarchy repository and trusted actor. Check cancellation first, read UserId once, reject Empty, permission, null query, Kind, Canonical ID, Offset, Limit in that order before data calls. Allowed exact kinds: Malt, Hop, Yeast, WaterAddition, Adjunct, FiningOrProcessingAid, Other. Reject blank/unknown strings; detailed filters AND; common forbids either subject filter. Errors use exact property names, null query Field `query`; damaged used hierarchy Field `CanonicalHierarchy`. Propagate repository faults/cancellation. No name/alias lookup.

Application algorithm: query all compact stock aggregates once with trusted owner and explicit flags. Detailed sorts/paginates without hierarchy. Common requests distinct mapped kinds once; no mapped rows skips hierarchy. Resolve each used leaf to top node using node dictionary and per-operation root memoization; visited-set detects cycles, missing leaf/ancestor or kind mismatch fails whole response. Do not traverse unrelated corrupt branches. Combine mapped by Kind/root/unit, unmapped by nullable Kind/unit with null root, `IsUnmapped=true`. Keep decimal sum and long package counts. Sort ordinal/null-first: common Kind, RootName, RootId, Unit; detailed Kind, Name, CanonicalId, InventoryItemId, Unit. Materialize final grouping before paging. `HasMore = (long)Offset + Items.Count < TotalRows`; no overflow. Return Query echo and TotalRows before pagination, including offset beyond end.
- [x] **4. Extend meaningful Application coverage.** Test detailed single-kind/canonical/all requests; mapped/unmapped identity and all g/ml/each; root-without-parent, deep chain, multiple root groups, unknown unmapped type, empty/all-unmapped skip hierarchy; used cycle/missing ancestor/cross-kind produces no partial value, unused cycle ignored. Test complete totals before Limit1, TotalRows, successive pages stable ordering/ties and int.MaxValue offset. Test common rejects Kind and canonical filters without calls, error precedence, permission denial/Empty user, pre-cancelled operation, repository fault propagation and token forwarding. Repeated filters preserve captured owner. Verify no writable identity or UserId/permissions in query DTO; result factories reject null. Handwritten fakes do not pretend to prove SQL aggregation.
- [x] **5. Implement Infrastructure aggregate and hierarchy projections with focused RED/GREEN tests.** Add scalar stock method through same UoW; `Where(UserId == ownerId)`, archive/empty flags, derived kind (canonical kind for mapped, raw nullable kind for unmapped), optional Kind and Canonical AND. Project grouping key to canonical ID/null package ID, name, kind, initial canonical unit; GroupBy then Sum(CurrentAmount), LongCount and DTO Select before ToListAsync. Mapped group never includes physical package ID; unmapped never merges same-name packages. No Include/entity materialization. Hierarchy selects only Id,ParentId,Kind,Name for requested kinds, including inactive; no per-node reads. Prove filters and units with existing `RepositoryTestUnitOfWork` and async test query provider. Keep all existing repository behavior.
- [x] **6. Register scoped dependencies and verify host responsibility.** AddBrewBotApplication registers IInventoryQueries; AddBrewBotPersistence registers ICanonicalHierarchyRepository. No actor implementation/default registered. Infrastructure DI tests resolve through constructor injection, reject missing actor, and create two independent scopes with different immutable actors/stock results. Both repeated calls and changed filters retain respective owner; no nested providers/contexts for runtime operations.
- [x] **7. Add real PostgreSQL behavioral tests.** Reuse `OwnedPersistenceFixture` and existing inventory graph/seed helpers where appropriate. New class InventoryBalanceDatabaseTests owns its fixture. Seed >50 packages (e.g. 61 x 10g =>610g/count61) plus another user's stock; mapped raw kind differs from canonical to prove derived filter; same-name unmapped packages; yeast g/ml/each; archive and zero rows. Assert repository aggregate values and filter combinations. Create root→middle→leaf plus sibling and inactive ancestor, run both Application modes against real repositories and trusted actor; verify common totals/deep root and detailed remain consistent. An EF command interceptor cleared after seeding proves one SELECT detailed, two mapped common, one empty/unmapped common; no writes and no tracked entries in fresh runtime context. Assert SQL evidence of GROUP BY/SUM/COUNT for aggregation; do not snapshot exact SQL formatting. Keep collection locks and isolation; no skipped/fallback proof if configuration absent.
- [x] **8. Add reproducible scoped verification runner and README.** Base on existing `scripts/verify-persistence.ps1` semantics without changing/moving it. `artifacts/reusable/verify-inventory-queries.ps1` resolves repo root from its location, accepts `-EnvFile`/`-Configuration Release`/optional `-Baseline`. Generates unique run id and output directory `.artifacts/application-inventory/<run>`, sets BREWBOT_TEST_RUN_ID, OWNERSHIP_DIR, RUNNER_PID/START_UTC_TICKS, records actual logical processors/worker count. Build solution once bare -m. Runs Application (unless baseline), Infrastructure and PostgreSQL projects concurrently; PostgreSQL filter `FullyQualifiedName~InventoryBalanceDatabaseTests|FullyQualifiedName~InventoryRepositoryDatabaseTests`, baseline only existing InventoryRepositoryDatabaseTests. Always --no-build/--no-restore/net10.0 and required xUnit/VSTest args, logs/TRX, inspect every exit and fail if missing/zero tests. finally independently stops owned worker jobs and invokes built TestSupport `cleanup --report <path>` for interruption remnants; preserve cleanup failures. Never expose connection strings. README documents invocation and valid env prerequisites. `.env` exists at root; pass its PATH as EnvFile without printing contents or copying secrets into worktree.
- [x] **9. Final self-review and gates.** Confirm exact allowed diff, namespaces/scenario organization, source no writes/tracking/new packages, all spec invariants and no partial success. After last source edit run `pwsh -File artifacts/reusable/verify-inventory-queries.ps1 -EnvFile D:/Projects/brewbotappfromscratch/.env` (or Windows PowerShell equivalent available locally); one final build then concurrent tests. Record exact process exits, test counts, elapsed, CPU/concurrency, owned cleanup and real SQL evidence. Fix diagnosed failures without weakening gates; changed source restarts final build gate.
- [x] **10. Report and stop.** Update only actually verified checklist items. Write `docs/superpowers/reports/2026-10-10-application-inventory-queries-luna.md` with task ID, design, all changed files, RED/GREEN/final commands/results, limitations, retained logs/TRX needed by Codex and cleanup results. Remove unneeded step-owned temps only after checking resolved paths under workspace; keep evidence for acceptance. Confirm all commands/writes stopped, return report path and wait. No commit.

## Codex acceptance checklist

- [x] Preflight: approved spec, exact task paths/contracts, immutable owner, exclusions and independent gates matched; STOP absent; baseline build/tests checked.
- [x] Read stopped implementer report and full diff; review spec compliance then code quality personally (no reviewer agent).
- [x] Independently run reusable runner once on final revision; diagnose any failure, at most three correction rounds via same Luna.
- [x] Preserve durable summary evidence, remove verified step-owned temporary artifacts and record cleanup; retain unresolved evidence explicitly.
- [x] Stage only reviewed feature files, commit `feat: add authorized inventory summary queries`, record hash before next handoff. Commit: `591a180103b42dbf51d44e27010b7a7252f07e43`. Do not merge/push before required user authorization.

Self-review: contract signatures/paths agree with approved design; every spec behavior is mapped to steps 3–7, real PostgreSQL/query count to 7, verification/cleanup to 8–10. Organization amendment approved by user is captured in scenario folder map. No schema changes require database-map edits. Future API auth/tools and calculators remain separate tasks.
