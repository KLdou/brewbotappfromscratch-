# Repository<T> and the first inventory repository

Date: 2026-10-10. Status: implementation direction approved by the user in chat;
the following signatures and task boundaries make that direction concrete.
Executor: Gemini/Antigravity, existing IDE session, file mode. Codex owns review
and commits. Implementation approval is not final feature acceptance or merge approval.

## Authority and starting point

- [Repository-layer decision](../../decisions/2026-10-09-repository-layer.md).
- [Fresh start](../../decisions/2026-10-07-fresh-start.md) and the
  [requirements](../../requirements/ai_first_homebrewing_architecture_spec.md).
- [Viewer data](../../architecture/2026-10-07-ui-read-models.md) and
  [UI reuse](../../decisions/2026-10-07-reuse-existing-ui.md).
- Accepted persistence at `209f3359c9188895be0414c025303c0cfdeff093` on `main`:
  150 tests passed, including real PostgreSQL. A fresh worktree baseline build
  and all 66 Infrastructure.Tests passed before handoff, on 16 logical processors.
- User chose a shared generic implementation plus inventory, and explicitly named
  the shared class **Repository<T>**, without a Base suffix.

Worktree: `D:/Projects/brewbotappfromscratch/.worktrees/repositories`.
Branch: `feat/repositories`, forked from the accepted `main` commit above.
The old `full-persistence` worktree is historical evidence, not an implementation target.

## 1. Boundaries

`Repository<T>` implements the mockable `IRepository<T>` contract in
Application.Persistence (moved there in REP-04 to allow IUnitOfWork.GetRepository<T>).
Its `T` can be a mapped EF row, for example `InventoryItemRow`. Application does
not reference Infrastructure, EF or concrete EF row types. Its generic contract
uses only BCL types. Application business consumers use `IInventoryRepository`
and the inventory input/result records.

`InventoryRepository` receives `IUnitOfWork` through its constructor and obtains
its two generic repositories via GetRepository<InventoryItemRow>() and
GetRepository<InventoryReservationRow>(); inheritance is unnecessary. All instances
receive the same scoped `IUnitOfWork`. Repositories do not construct/dispose a
DbContext, start/commit transactions, flush, or save. They do not own the UoW lifetime.

The first inventory slice provides package and reservation reads. Generic change
registration provides the shared write foundation. Stock consumption, receipts,
corrections, archival decisions, reservation allocation and audit workflows are
Application commands in their own later feature tasks. This slice does not add
arbitrary table tools, API/Telegram endpoints, authentication or UI behavior.

No new NuGet dependency, Specification framework, cache, bulk SQL, retry policy,
schema/migration or ownership redesign is part of this work.

## 2. Minimal Unit of Work addition

Keep all existing UoW methods and transaction behavior. Add only synchronous,
in-memory change-registration members to `IUnitOfWork`:

```csharp
void Add<T>(T entity) where T : class;
void AddRange<T>(IEnumerable<T> entities) where T : class;
void Remove<T>(T entity) where T : class;
void RemoveRange<T>(IEnumerable<T> entities) where T : class;
```

The internal session exposes corresponding methods; range inputs are
`IReadOnlyCollection<T>` there. The EF session calls `context.Set<T>().Add`,
`AddRange`, `Remove`, `RemoveRange`. No save or database I/O is introduced.

`EfUnitOfWork` reuses its existing `EnterOperation`/`ExitOperation` lifecycle guard
with `try/finally`. Disposed, poisoned, query-faulted, busy or callback-used UoWs
reject registrations by the same existing policy. Null arguments throw
`ArgumentNullException`. Range inputs are enumerated once and checked for null
elements before forwarding any objects, so an invalid/failing enumeration does
not partially register a range. Empty ranges are allowed. Do not change timeout,
rollback, callback or query-fault semantics to add these four methods.

Already tracked entity changes require no blanket Update/UpdateRange operation.
The existing `SaveChangesAsync()` and transaction `CommitAsync()` remain the only
normal persistence boundaries.

## 3. Generic Repository<T> contract

Namespace: `BrewBotApp.Application.Persistence` for IRepository<T>; the sealed
implementation remains `BrewBotApp.Infrastructure.Persistence`. A public interface implemented
by sealed `Repository<T>` with a constructor accepting `IUnitOfWork`. Register
`services.AddScoped(typeof(IRepository<>), typeof(Repository<>))` in the existing
persistence DI extension; consumers resolve the interface. No second UoW or
session abstraction is added. The user requested mockable behavioral interfaces
while REP-02 was running; this requirement applies before its acceptance.

```csharp
public interface IRepository<T> where T : class
{
    public Task<TResult?> FindAsync<TResult>(
        Expression<Func<T, bool>> predicate,
        Expression<Func<T, TResult>> selector,
        CancellationToken cancellationToken = default) where TResult : class;
    public Task<IReadOnlyList<TResult>> ListAsync<TResult>(
        Expression<Func<T, bool>> predicate,
        Expression<Func<T, TResult>> selector,
        Func<IQueryable<T>, IOrderedQueryable<T>> orderBy,
        int offset, int limit, CancellationToken cancellationToken = default);
    public Task<bool> AnyAsync(Expression<Func<T, bool>> predicate,
        CancellationToken cancellationToken = default);
    public Task<int> CountAsync(Expression<Func<T, bool>> predicate,
        CancellationToken cancellationToken = default);
    public Task<T?> GetForUpdateAsync(Expression<Func<T, bool>> predicate,
        CancellationToken cancellationToken = default);
    public void Add(T entity);
    public void AddRange(IEnumerable<T> entities);
    public void Remove(T entity);
    public void RemoveRange(IEnumerable<T> entities);
}
```

The interface above defines the public operations implemented by `Repository<T>`.
Find returns the first projected match or null. List orders the filtered query,
applies Skip/Take and projects before materialization. The caller supplies a
stable total ordering; inventory adds Id as its tie-breaker. Null predicates,
selectors/order delegates are rejected before query execution. Offset must be
nonnegative; limit must be 1..200, enforced with `ArgumentOutOfRangeException`.
Read methods use `GetTable<T>().AsNoTracking()` and EF async execution; they do
not return IQueryable to Application. GetForUpdate returns an existing tracked
row with `SingleOrDefaultAsync`, rejecting multiple matches, and does not acquire
a database row lock. Its name means change tracking, not SELECT FOR UPDATE.
All supplied cancellation tokens reach EF execution. Exceptions propagate intact.
There is no implicit Include, lazy loading, load-all method, or detached graph Update.

Add/remove methods delegate to the four UoW registration methods. Physical Remove
is an internal persistence primitive, not the user-facing deletion policy.

## 4. Inventory contracts and query semantics

Namespace: `BrewBotApp.Application.Inventory`. Contracts are plain immutable
records with typed scalar values and no dependency on EF/Infrastructure.

```csharp
public interface IInventoryRepository
{
    Task<IReadOnlyList<InventoryPackageSummary>> ListPackagesAsync(
        Guid ownerId, InventoryPackageFilter filter,
        CancellationToken cancellationToken = default);
    Task<InventoryPackageDetails?> GetPackageAsync(
        Guid ownerId, Guid packageId, bool includeArchived = false,
        CancellationToken cancellationToken = default);
    Task<IReadOnlyList<InventoryReservationSnapshot>> ListActiveReservationsAsync(
        Guid ownerId, InventoryReservationFilter filter,
        CancellationToken cancellationToken = default);
}
public sealed record InventoryPackageFilter(
    Guid? CanonicalIngredientId = null, string? IngredientKind = null,
    bool IncludeArchived = false, int Offset = 0, int Limit = 50);
public sealed record InventoryReservationFilter(
    Guid? InventoryItemId = null, Guid? CanonicalIngredientId = null,
    int Offset = 0, int Limit = 50);
```

Result record fields (exact names/types; all scalar source fields map directly):

- `InventoryPackageSummary`: `Guid Id`, `Guid? CanonicalIngredientId`,
  `string? CanonicalName`, `string OriginalName`, `string? IngredientKind`,
  `decimal CurrentAmount`, `string Unit`, `string PackageState`,
  `decimal? AlphaAcidPercent`, `DateOnly? OpenedOn`, `DateOnly? BestBefore`,
  `DateTimeOffset CreatedAt`, `DateTimeOffset? ArchivedAt`, `long ConcurrencyVersion`.
  Unit maps from `InventoryItemRow.InitialUnit`.
- `InventoryPackageDetails`: `InventoryPackageSummary Package`,
  `decimal InitialAmount`, `string? ManufacturerName`, `string? CountryOfOrigin`,
  `string? Form`, `int? CropYear`, `decimal? ColorEbc`, `decimal? ExtractPercent`,
  `string? ExtractBasis`, `decimal? MoisturePercent`, `decimal? ConcentrationPercent`,
  `string? ConcentrationBasis`, `decimal? DensityGPerMl`, `string? GrainState`,
  `DateOnly? PurchasedOn`, `DateOnly? MilledOn`, `string? StorageLocation`,
  `string? Notes`, `DateTimeOffset UpdatedAt`.
- `InventoryReservationSnapshot`: `Guid Id`, `Guid BrewPlanId`,
  `Guid PlanIngredientId`, `Guid? CanonicalIngredientId`, `Guid? InventoryItemId`,
  `decimal RequiredAmount`, `string RequiredUnit`, `decimal FulfilledAmount`,
  `decimal ReservedAmount`, `DateTimeOffset? ExpiresAt`,
  `DateTimeOffset CreatedAt`, `long ConcurrencyVersion`.

OwnerId is an internal trusted-caller argument, supplied by Application from
verified transport/session identity in the later adapter layer, never from model
tool arguments. This task does not claim authentication is implemented.
Reject `Guid.Empty` owner/package IDs and null filters. Every query has an explicit
owner predicate; a missing/foreign package returns null without exposing existence.
Package reads exclude archived rows unless requested. CanonicalName is a nullable
left-navigation projection; unmapped ingredients remain visible with null identity.
IngredientKind filters the stored package field, not an inferred canonical kind.
Order packages and reservations by CreatedAt descending, then Id ascending.

Reservation reads select `Status == "Active"`, preserve ReservedAmount as the
already-outstanding reservation amount, and support both package-bound and
canonical-only reservations. If both optional filters are provided they combine
with AND. Do not subtract FulfilledAmount again, drop unbound rows, or expire a
reservation during a read. The physical catalog documents v1 ExpiresAt as null,
with release through an explicit operation. Do not silently compare/sum g/ml/each.
These records preserve the data needed for later availability calculations; this
slice does not add a misleading per-package free balance ignoring canonical-only
reservations. Current stock and raw reservation facts remain distinct.

Each method is one projected SQL query, including the optional canonical name.
No per-package reservation queries, tracking entities for read DTOs, or lookup
loops. No automatic freshness/package recommendation or domain mutation occurs.

## 5. Tests and acceptance

Repository unit tests use an explicit handwritten mock/stub of `IUnitOfWork` and
an async LINQ query test double. No new mocking package or EF in-memory provider.
These tests exercise shaping, ownership predicates, pagination, cancellation,
failure propagation and no-save behavior; they do not claim SQL translation proof.
Application remains independent of EF/Infrastructure, verified by project and
contract dependencies.

Focused existing-provider PostgreSQL tests prove only new database-dependent
behavior: UoW registration persistence/rollback, repository pagination/projection/
tracking, and inventory owner predicates/nullable joins/reservation queries.
Use the existing owned-database fixture and exact ownership cleanup protocol.
Reuse existing UoW commit/rollback/concurrency evidence for unchanged delegation;
do not repeat 74-table round trips or the killed-worker harness suite per task.

One final bare `-m` solution build per source revision; independent affected test
projects concurrently with `--no-build --no-restore --framework net10.0` and
`RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`. Record actual CPU,
commands, exits, counts and elapsed time. Missing PostgreSQL configuration fails.

Each task is reviewed and committed by Codex before the next READY. Up to three
correction rounds per family. User final feature acceptance is required before
merging this branch. No push. The previously recorded cancellation-ignoring UoW
cleanup limitation remains unresolved and is not expanded or claimed fixed here.

## Research references

- [Ardalis RepositoryBase](https://github.com/ardalis/Specification/blob/main/src/Ardalis.Specification.EntityFrameworkCore/RepositoryBaseOfT.cs):
  useful operation/projection inventory; automatic per-operation saves are adapted away.
- [eShop OrderRepository](https://github.com/dotnet/eShop/blob/main/src/Ordering.Infrastructure/Repositories/OrderRepository.cs):
  shared UoW coordinates persistence; no per-operation repository save.
- [eShopOnWeb BasketQueryService](https://github.com/dotnet-architecture/eShopOnWeb/blob/main/src/Infrastructure/Data/Queries/BasketQueryService.cs):
  query aggregation executes in the database.
- [EF testing strategy](https://learn.microsoft.com/en-us/ef/core/testing/choosing-a-testing-strategy):
  mocks do not establish provider query semantics.


## 7. User-directed GetRepository<T> and constructor DI (REP-04)

The user explicitly chose entity type T: `unitOfWork.GetRepository<InventoryItemRow>()`
returns `IRepository<InventoryItemRow>`. Add this synchronous method to Application's
IUnitOfWork and move the existing BCL-only IRepository<T> there without changing its
operations. Do not leak EF rows or IServiceProvider into Application contracts.

EfUnitOfWork resolves `IRepository<T>` from the current scope's injected IServiceProvider.
Scoped open-generic registration supplies identity/caching: repeated GetRepository and
normal DI resolution give the same instance within one scope; different scopes differ.
Do not manually construct repositories, create providers/scopes or own a repository cache.
The provider is not owned/disposed by UoW. Repository<T>'s constructor still receives the
same scoped IUnitOfWork; deferred resolution avoids a constructor dependency cycle.

Guard GetRepository under the existing gate exactly like GetTable: reject disposed,
poisoned/query-faulted, busy or callback-active UoW before resolving a service. Allow it
inside an idle explicit transaction. Preserve all save/transaction/callback behavior.

Use one public production constructor `(BrewBotDbContext, TimeProvider, IServiceProvider)`
and automatic `AddScoped<IUnitOfWork, EfUnitOfWork>()` registration. Keep the existing
context/time and session/time construction seams internal for existing persistence tests;
these legacy seams do not supply DI and GetRepository must fail clearly if used on them.
An internal provider-aware test overload may reuse initialization for lifecycle tests.
Wrapping the supplied context in the existing private session adapter is allowed;
remove unused session registrations rather than introducing another factory framework.
No public production constructor may silently create a second provider/context.

InventoryRepository receives IUnitOfWork in its constructor and uses its generic access
method. Other business classes receive typed interfaces in constructors. Register
behavioral dependencies in composition roots; keep service location contained to this
Infrastructure factory boundary. DTOs/EF rows and private helpers need no DI ceremony.
