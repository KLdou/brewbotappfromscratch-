# Repository<T> and Inventory Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.
> **Project routing overrides the generic skill:** Gemini is the selected external
> implementer in file mode. Do not spawn agents, self-select tasks, or commit.

**Goal:** Add the shared `Repository<T>` and owner-scoped inventory reads, all using the existing scoped Unit of Work.

**Architecture:** Application owns inventory interfaces/DTOs. Infrastructure composes a shared generic repository over IUnitOfWork; only Unit of Work saves/commits. Add change registration and a same-scope GetRepository<T>() factory without changing existing transaction semantics.

**Tech Stack:** .NET SDK 10.0.401 / net10.0, EF Core 10.0.12, Npgsql/provider 10.0.3, xUnit 2.9.3; existing dependencies only.

**Spec:** [2026-10-10-repository-design.md](../specs/2026-10-10-repository-design.md).

## Global constraints

- Worktree `D:/Projects/brewbotappfromscratch/.worktrees/repositories`; branch `feat/repositories`.
- Base `209f3359c9188895be0414c025303c0cfdeff093`. User approved implementation and Gemini; final acceptance/merge is separate.
- Name the reusable class `Repository<T>`, not RepositoryBase, BaseRepository or a Specification wrapper.
- Behavioral dependencies use interfaces. Repository<T> implements Application.Persistence IRepository<T> after REP-04; InventoryRepository receives injected IUnitOfWork and implements Application IInventoryRepository. Historical REP-02/03 instructions describe their accepted intermediate state; REP-04 supersedes construction only. DTOs/EF rows need no interfaces.
- Read AGENTS.md, GEMINI.md, docs/agent-collaboration.md, docs/agent-file-protocol.md, the spec and referenced decisions before implementation.
- Only the exact task in the fresh READY mailbox is authorized. One task at a time. No edits to main/old worktree, dependencies, models, mapping configurations, migrations, API/agent/UI or accepted UoW cleanup/commit behavior.
- No repository save/commit, raw SQL CRUD tools, lazy loading, separate contexts, global pool clearing or fallback database.
- Use Select for known fields; preserve nulls, canonical units and explicit owner predicates. EF row types never enter Application contracts.
- Full reports go to the exact per-task paths below. Ignored task evidence: `.artifacts/repositories/<task-id>/<new-run-guid>/`.
- Clean unneeded task-owned artifacts; retain evidence required for Codex acceptance and unresolved failures. Record cleanup failures honestly. Never remove shared evidence, foreign resources or active transport.
- Final build: `dotnet build server/BrewBotApp.slnx -c Release -m` once after the final source edit. Tests: Release/net10.0, `--no-build --no-restore`, max CPU settings zero; preserve collection locks.
- Logical CPU baseline: 16; measure again per run. No fixed test-count target; discover exact selected names and compare TRX multisets including theory cases.
- Private test settings: `BREWBOT_TEST_ENV_FILE=D:/Projects/brewbotappfromscratch/.env`. Never print its contents or connection strings.
- Reuse `OwnedPersistenceFixture`, defined in `server/tests/BrewBotApp.Postgres.IntegrationTests/Persistence/UnitOfWorkDatabaseTests.cs`, without moving/refactoring it.
- Code examples below show the contract/test shape. The spec defines all result fields and failure semantics; do not add placeholder production methods.

## Verification procedure used by each task

Set exact per-run ownership before discovery/test child processes:

```powershell
$runId = [guid]::NewGuid().ToString('N')
$env:BREWBOT_TEST_RUN_ID = $runId
$env:BREWBOT_TEST_RUNNER_PID = [string]$PID
$env:BREWBOT_TEST_RUNNER_START_UTC_TICKS = [string][Diagnostics.Process]::GetCurrentProcess().StartTime.ToUniversalTime().Ticks
$env:BREWBOT_TEST_ENV_FILE = 'D:/Projects/brewbotappfromscratch/.env'
$runRoot = Join-Path (Get-Location) ".artifacts/repositories/$taskId/$runId"
$env:BREWBOT_TEST_OWNERSHIP_DIR = Join-Path $runRoot 'ownership'
```

`$taskId` is the exact fresh mailbox task ID; create runRoot and ownership before use.
The final gate runs the complete Infrastructure.Tests project and the task's
focused PostgreSQL filter listed below, concurrently. Record discovery first:

```powershell
dotnet test server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj -c Release --no-build --no-restore --framework net10.0 --list-tests
dotnet test server/tests/BrewBotApp.Postgres.IntegrationTests/BrewBotApp.Postgres.IntegrationTests.csproj -c Release --no-build --no-restore --framework net10.0 --list-tests --filter $postgresFilter
```

For execution, use the same commands without --list-tests, add a separate TRX
logger/output directory per project and:

```text
-- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0
```

Launch both through owned Start-Process handles using hidden windows, record each
PID/start time, retain handles before exit, wait/join all children and require
known integer exit codes zero. The ignored runner must capture valid ownership
JSON into its own captured-leases directory before disposal deletes records.
Use a file watcher plus polling as in the previously reviewed runner; new raw
logs/scripts remain ignored. The historical runner can be read as a reference at
`D:/Projects/brewbotappfromscratch/.worktrees/full-persistence/.artifacts/infrastructure-hardening/infra-05/run-gate-u.ps1`.
Do not execute its hard-coded old-worktree/three-project invocation. Its relevant
process-join/TRX/capture logic may be adapted for these two affected projects;
record adaptations. Do not broaden filters to the killed-worker harness or
RoundTrip suite. No third project runs for these tasks.

On success or failure, join/stop only verified owned process trees before cleanup;
attempt all owned resources independently. Preserve evidence and fail the gate if
children cannot be joined, configuration is absent, discovery empty, test exits
unknown/nonzero, TRX incomplete/mismatched, or cleanup has failures. Respect STOP.

```powershell
dotnet server/tests/BrewBotApp.TestSupport/bin/Release/net10.0/BrewBotApp.TestSupport.dll cleanup --report "$runRoot/cleanup-report.json"
dotnet D:/Projects/brewbotappfromscratch/.worktrees/full-persistence/.artifacts/infrastructure-hardening/infra-04-c1/catalog-verifier/bin/Release/net10.0/CatalogVerifier.dll "$runRoot/captured-leases" "$runRoot/catalog-verification.json"
```

The read-only verifier is an existing review tool, not an application dependency.
It must report the captured exact names absent from pg_database/pg_roles on the
matching server `7679853752789913772`, names <=63 bytes, no findings and exit zero.
Validate every capture's run ID and runner PID/start ticks; these focused tests
do not intentionally create delegated killed-worker runner identities.
If either historical helper is unavailable, report the blocker; do not substitute
SQLite/in-memory, remove catalog proof, or implement unrelated maintained tooling.
Validate TRX XML namespace, Completed, positive exact discovery/result multiset
equality, passed=executed=total, zero other counters and no RunInfo errors.

## Task REP-01: Unit of Work change registration

**Files allowed:**
- Modify `server/src/BrewBotApp.Application/Persistence/IUnitOfWork.cs`.
- Modify `server/src/BrewBotApp.Infrastructure/Persistence/IUnitOfWorkSession.cs`.
- Modify `server/src/BrewBotApp.Infrastructure/Persistence/EfUnitOfWorkSession.cs`.
- Modify `server/src/BrewBotApp.Infrastructure/Persistence/EfUnitOfWork.cs`.
- Create `server/tests/BrewBotApp.Infrastructure.Tests/Persistence/UnitOfWorkRegistrationTests.cs`.
- Create `server/tests/BrewBotApp.Postgres.IntegrationTests/Persistence/UnitOfWorkRegistrationDatabaseTests.cs`.
- Mechanical interface-member updates only in the existing test session implementations:
  `server/tests/BrewBotApp.Infrastructure.Tests/Persistence/UnitOfWorkQueryTests.cs`,
  `server/tests/BrewBotApp.Infrastructure.Tests/Persistence/QueryFaultObservationTests.cs`,
  `server/tests/BrewBotApp.Infrastructure.Tests/Persistence/UnitOfWorkPhaseTests.cs`,
  `server/tests/BrewBotApp.Postgres.IntegrationTests/Persistence/UnitOfWorkDatabaseTests.cs`.
- Report `docs/superpowers/reports/2026-10-10-rep-01-antigravity.md`.

**Consumes:** existing IUnitOfWork/GetTable/SaveChanges/BeginTransaction and internal session lifecycle; shared owned fixture.

**Produces:** `void Add<T>(T)`, `void AddRange<T>(IEnumerable<T>)`, `void Remove<T>(T)`, `void RemoveRange<T>(IEnumerable<T>)`, all `where T : class`. Internal session ranges use IReadOnlyCollection<T>.

- [ ] **1. Add lifecycle/registration tests, then run the isolated tests red.**
  Use a recording IUnitOfWorkSession test double. Required meaningful cases:
  staged adds/removes cause no Flush/Commit calls; disposed/poisoned/busy/callback
  lifecycle rejection; a range enumerates once; a null element or throwing
  enumerable registers zero items and leaves the UoW usable; an empty range is allowed.
  Hold and finally release/join a controlled in-progress Flush task for the busy
  case. Do not leave background tasks after assertion failures.

```csharp
// In a test method using a recording session implemented in the new test file:
await using var uow = new EfUnitOfWork(session, TimeProvider.System);
uow.Add(first);
uow.AddRange(new[] { second, third });
Assert.Equal(3, session.Added.Count);
Assert.Equal(0, session.FlushCount);
await uow.SaveChangesAsync();
Assert.Equal(1, session.FlushCount);
```

- [ ] **2. Add the four interfaces and minimal session/UoW implementations.**
  Reuse EnterOperation/ExitOperation with finally. Materialize/validate ranges
  before forwarding. Update all listed fake/decorator session implementers to
  compile; decorators forward to inner, unrelated fakes explicitly reject unused
  operations. Do not weaken/rewrite any existing behavioral assertion.

```csharp
// EF session registration body shape; no SaveChanges here:
public void Add<T>(T entity) where T : class => context.Set<T>().Add(entity);
// UoW entry shape:
EnterOperation();
try { ArgumentNullException.ThrowIfNull(entity); _session.Add(entity); }
finally { ExitOperation(); }
```

- [ ] **3. Add two focused real PostgreSQL proofs.**
  First, two independent collaborator methods register one plus two
  CanonicalIngredientRow objects through one UoW. A fresh context sees zero rows
  before SaveChanges and three afterwards. Remove/RemoveRange remain pending
  until the next save, after which a fresh context sees zero. Filter by unique IDs.
  Second, inside an explicit transaction stage remove+add and flush, dispose
  without commit, and verify originals survive/new rows are absent; use a fresh
  UoW/context for the committed case and verify the inverse. No cleanup redesign.
  Use valid dictionary rows with unique CanonicalKey, Kind="Malt", Name set,
  Aliases=[], DefaultStockMode="Tracked", UTC CreatedAt/UpdatedAt. Owned fixture
  initializes the real schema; create no new fixture infrastructure.

```csharp
await using var context = fixture.CreateRuntimeContext();
await using var uow = new EfUnitOfWork(context, TimeProvider.System);
uow.Add(row);
await using var before = fixture.CreateRuntimeContext();
Assert.False(await before.CanonicalIngredients.AnyAsync(x => x.Id == row.Id));
await uow.SaveChangesAsync();
await using var after = fixture.CreateRuntimeContext();
Assert.True(await after.CanonicalIngredients.AnyAsync(x => x.Id == row.Id));
```

- [ ] **4. Final build and affected concurrent gate.**
  `$postgresFilter = 'FullyQualifiedName~UnitOfWorkRegistrationDatabaseTests|FullyQualifiedName~UnitOfWorkDatabaseTests'`.
  Run the verification procedure above. Existing rollback/query-fault/unknown
  commit behavior must remain green; RoundTrip/harness are reused historical proof.
- [ ] **5. Review handoff.** Stop writes/commands, clean unused task-owned temps,
  write the full report with exact evidence and retained paths, publish matching
  RESULT commands_stopped=true. Codex reviews and commits; Gemini waits. No REP-02 yet.

## Task REP-02: Repository<T>

**Files allowed:**
- Create `server/src/BrewBotApp.Infrastructure/Persistence/Repository.cs`.
- Create `server/src/BrewBotApp.Infrastructure/Persistence/IRepository.cs`.
- Modify `server/src/BrewBotApp.Infrastructure/DependencyInjection.cs` (scoped open-generic registration only).
- Create `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/RepositoryTests.cs`.
- Create `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/RepositoryTestUnitOfWork.cs`.
- Create `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/TestAsyncQuery.cs`.
- Create `server/tests/BrewBotApp.Postgres.IntegrationTests/Repositories/RepositoryDatabaseTests.cs`.
- Report `docs/superpowers/reports/2026-10-10-rep-02-antigravity.md`.

**Consumes:** accepted REP-01 IUnitOfWork registrations plus GetTable<T>.
**Produces:** the exact Repository<T> contract in spec section 3, registered scoped.

- [ ] **1. Write isolated query/behavior tests red.** Handwritten mock
  IUnitOfWork plus async query stub; no database settings or provider. Cover
  filter/projection/order/page together; no-match null; invalid arguments;
  exact cancellation/failure propagation; no SaveChanges/Begin/Commit/Dispose
  by repository. Query stub implements IAsyncQueryProvider/IAsyncEnumerable<T>
  over an in-memory collection strictly as a unit-test boundary, not SQL proof.

```csharp
// RepositoryTestUnitOfWork supplies rows through GetTable<T>().
var repository = new Repository<InventoryItemRow>(unitOfWork);
var actual = await repository.ListAsync(
    x => x.CurrentAmount > 0,
    x => new { x.Id, x.OriginalName },
    q => q.OrderBy(x => x.OriginalName).ThenBy(x => x.Id),
    offset: 1, limit: 2);
Assert.Equal(expectedIds, actual.Select(x => x.Id));
```

- [ ] **2. Implement the spec's small methods and scoped DI registration.**
  Queries start from IUnitOfWork, project before materialization, use EF async
  methods. Mutators simply delegate. No extra public CRUD interface in Application.

```csharp
services.AddScoped(typeof(IRepository<>), typeof(Repository<>));
// List body after argument validation:
return await orderBy(unitOfWork.GetTable<T>().AsNoTracking().Where(predicate))
    .Skip(offset).Take(limit).Select(selector).ToListAsync(cancellationToken);
```

- [ ] **3. Add focused SQL/DI proof.** Use owned fixture and known dictionary rows
  to verify ordered projected pagination and empty results translate in Npgsql;
  read projections leave no entities tracked, GetForUpdate tracks a row and its
  property edit persists only through the shared UoW. Resolve two generic
  repositories and IUnitOfWork in one DI scope, register objects through both,
  and verify one UoW save sees both. Reuse REP-01 registration/rollback tests;
  do not duplicate integration tests for every forwarding method/entity.
  Resolve IRepository<T>, use only the fixture's owned runtime role, and verify
  repeat resolution within the scope returns the same interface instance.
- [ ] **4. Final build and affected gate.** Complete Infrastructure.Tests and
  `$postgresFilter = 'FullyQualifiedName~RepositoryDatabaseTests'` concurrently.
- [ ] **5. Full report and stopped RESULT.** Codex accepts/commits before REP-03.

## Task REP-03: Inventory contracts and projected queries

**Files allowed:**
- Create six files under `server/src/BrewBotApp.Application/Inventory/`:
  `IInventoryRepository.cs`, `InventoryPackageFilter.cs`, `InventoryReservationFilter.cs`,
  `InventoryPackageSummary.cs`, `InventoryPackageDetails.cs`, `InventoryReservationSnapshot.cs`.
- Create `server/src/BrewBotApp.Infrastructure/Repositories/InventoryRepository.cs`.
- Modify `server/src/BrewBotApp.Infrastructure/DependencyInjection.cs` (inventory scoped registration only).
- Create `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/InventoryRepositoryTests.cs`.
- Modify the REP-02 mock/query test helpers only as needed for multiple row types.
- Create `server/tests/BrewBotApp.Postgres.IntegrationTests/Repositories/InventoryRepositoryDatabaseTests.cs`.
- Report `docs/superpowers/reports/2026-10-10-rep-03-antigravity.md`.

**Consumes:** accepted Repository<T>, mapped InventoryItemRow/InventoryReservationRow, existing owned fixture.
**Produces:** exact Application inventory contracts in spec section 4 plus scoped implementation.

- [ ] **1. Add the records/interface and isolated tests red.** Use two owners,
  archived/unmapped/open/sealed packages, equal timestamps and deterministic IDs,
  bound/canonical-only reservations, Active/Fulfilled/Released/Cancelled statuses.
  Test owner isolation on every method, AND combination of optional filters,
  stable pages, nullable canonical name/properties, invalid IDs/filter/page bounds,
  cancellation/error propagation and absence of writes/saves.

```csharp
var result = await repository.GetPackageAsync(ownerB, ownerAPackageId);
Assert.Null(result);
var reservations = await repository.ListActiveReservationsAsync(
    ownerA, new InventoryReservationFilter(CanonicalIngredientId: canonicalId));
Assert.Contains(reservations, x => x.InventoryItemId is null);
Assert.All(reservations, x => Assert.Equal(canonicalId, x.CanonicalIngredientId));
```

- [ ] **2. Implement projections using composed, injected IRepository<T> instances.**
  Use expression selectors, nullable left-navigation CanonicalName and explicit
  owner/archive/status/filter conditions. Map all exact fields from the spec;
  do not load EF rows then map in memory. Details projects a nested Summary and
  its extra scalar fields in SQL. No package-selection algorithm, free-stock
  shortcut, receipt/consumption/reservation command or generic delete endpoint.
- [ ] **3. Add real PostgreSQL translation/read-only proof.** Reuse
  `UnitOfWorkDatabaseTests.CreateInventoryGraph()` and
  `SeedInventoryGraphAsync(fixture, graph)` (both internal in the same test assembly)
  for valid FK graphs. Add a second independently seeded owner and explicit
  null-canonical/archived/package-property variants, keeping invariants valid.
  Query with a test-local DbCommandInterceptor counter, reset after seeding;
  each repository method executes one SELECT, no writes, and leaves no tracked
  entities. Assert owner isolation, paging ties, null left join, status filters,
  preserved RequiredUnit/ReservedAmount/FulfilledAmount and canonical-only rows.
  For canonical-only reservation set InventoryItemId/navigation to null but keep
  canonical identity; do not violate the owner/plan/revision FKs.
- [ ] **4. Final build and affected gate.** Complete Infrastructure.Tests and
  `$postgresFilter = 'FullyQualifiedName~InventoryRepositoryDatabaseTests'` concurrently.
  Check Application project/contract source references: no EF or Infrastructure.
- [ ] **5. Final review handoff.** Report all evidence, cleanup and limitations;
  publish stopped RESULT. Codex independently reviews and commits, then presents
  the completed feature to the user. User final acceptance precedes any main merge.

## Task REP-04: Scoped UoW repository access and constructor DI

**Authorization:** User requested GetRepository<T>(), explicitly selected model T ->
IRepository<T>, and requested constructor DI wherever practical. Gemini stays selected.
REP-01/02/03 are accepted commits; do not reimplement their behavior.

**Files allowed:**
- Move `server/src/BrewBotApp.Infrastructure/Persistence/IRepository.cs` to
  `server/src/BrewBotApp.Application/Persistence/IRepository.cs`; change namespace only.
- Modify `server/src/BrewBotApp.Application/Persistence/IUnitOfWork.cs`.
- Modify `server/src/BrewBotApp.Infrastructure/Persistence/EfUnitOfWork.cs`
  (constructors, provider field and GetRepository only), `Persistence/Repository.cs`
  (contract namespace only), `DependencyInjection.cs` (automatic scoped wiring),
  `Repositories/InventoryRepository.cs` (constructor/using only).
- Modify `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/RepositoryTestUnitOfWork.cs`,
  `RepositoryTests.cs`, `InventoryRepositoryTests.cs` and existing Persistence UoW test files
  only as required by interface/constructor changes or focused GetRepository lifecycle tests.
- Create `server/tests/BrewBotApp.Infrastructure.Tests/Persistence/GetRepositoryTests.cs`
  if separate tests improve clarity; reuse existing session fakes without refactoring them.
- Modify `server/tests/BrewBotApp.Postgres.IntegrationTests/Repositories/RepositoryDatabaseTests.cs`,
  `InventoryRepositoryDatabaseTests.cs` for new DI factory/namespace/constructor usage.
  Existing UoW tests may receive mechanical compilation fixes only; no fixture redesign.
- Report `docs/superpowers/reports/2026-10-10-rep-04-antigravity.md`.
- Ignored task-specific runners/logs under `.artifacts/repositories/<task-id>/`.
  Do not edit tracked plan/spec/AGENTS; Codex already records the design/rule.

**Consumes:** accepted IUnitOfWork, Repository<T>, IInventoryRepository and owned PostgreSQL
fixture. **Produces:** `IRepository<T> IUnitOfWork.GetRepository<T>() where T : class`,
resolved from current DI scope. No new repository operations, package fields or schema.

- [ ] **1. Add focused tests first.** Prove GetRepository returns the same instance as
  registered scoped IRepository<T>; repeated calls agree and different scopes differ.
  Query and register via two model repositories; one UoW SaveChanges persists both.
  An explicit UoW transaction rolls both back when not committed and commits both
  when CommitAsync is called. Reuse/extend the existing real-Postgres repository DI test
  and accepted registration tests rather than duplicating a large fixture.
  Prove disposed/poisoned/query-faulted/busy/callback-active resolution rejects before
  provider access, using existing fakes where practical. Missing repository registration
  throws the standard DI error; no fallback construction. Keep null validation sensible.
- [ ] **2. Move the BCL contract and implement the small factory.** Follow spec section 7.
  Keep IRepository methods unchanged. Public production constructor accepts context,
  TimeProvider, IServiceProvider; old two-argument test seams become internal. GetRepository
  has the GetTable lifecycle guard, then GetRequiredService<IRepository<T>> on the injected
  current-scope provider. Legacy internal test constructors without a provider must throw
  a clear InvalidOperationException if GetRepository is called. No nested service provider,
  scopes, context, manual repository new, own cache, new dependency or resolver framework.
- [ ] **3. Wire constructors automatically.** Register IUnitOfWork -> EfUnitOfWork via
  AddScoped<TService,TImplementation>(); keep IRepository<> -> Repository<> and inventory
  scoped. Remove unused session DI registration. InventoryRepository accepts IUnitOfWork,
  validates it and obtains both generic dependencies via GetRepository<T>(); retain all
  accepted projections and read contracts. Adapt test mocks to the new generic member.
  Test-only construction/fakes may use new; production services resolve through DI.
- [ ] **4. Verify public DI and SQL behavior.** Use the proven public RuntimeDataSource
  DbContext-options override in PostgreSQL DI tests; do not reflect Npgsql.Settings or
  extract passwords. Prefer ValidateScopes/ValidateOnBuild in test providers. Keep SQL
  one-SELECT/no-write/no-tracking, owner isolation and tied-page assertions from REP-03.
- [ ] **5. Final affected gate.** Build the solution once after the final source edit with
  Release bare -m. Run complete Infrastructure.Tests concurrently with PostgreSQL filter:
  `FullyQualifiedName~UnitOfWorkDatabaseTests|FullyQualifiedName~UnitOfWorkRegistrationDatabaseTests|FullyQualifiedName~RepositoryDatabaseTests|FullyQualifiedName~InventoryRepositoryDatabaseTests`.
  Discover exact names first; real PostgreSQL only, max CPU settings zero, retain locks.
  Use the common ownership, joined-child, exact-TRX, cleanup and catalog-verification
  procedure above. Do not run RoundTrip or killed-worker harness: unchanged here.
  Reuse/adapt the REP-03 runner and validate with `.artifacts/repositories/validate_gate.py`.
- [ ] **6. Handoff after stopped commands/writes.** Report exact changes, commands/results,
  elapsed time/concurrency, limitations and cleanup truthfully. Do not retry deletion of
  older artifacts that automatic approval review already rejected; keep those ignored
  and record retention. RESULT fields: outcome, message, exact report_path,
  commands_stopped=true. No commit/merge. Wait for the next task per file protocol.

### REP-04-C1 acceptance corrections

Initial REP-04 source/evidence review found no factory/transaction defect, but uncovered
public legacy constructor, test provider/scope ownership leaks, duplicate null test and
missing busy-only coverage. See `../reports/2026-10-10-rep-04-review-codex.md`.
One bounded correction follows: keep production behavior fixed, internalize the legacy
constructor and remove its now-unnecessary constructor-selection attribute; dispose test
owners, remove the duplicate, add a finally-joined busy-only test, correct original fact
count. Fresh full affected REP-04 gate is required. No new feature or schema work.

## Gemini startup message

```text
Продолжаем файловый режим для слоя репозиториев.
Открой D:\Projects\brewbotappfromscratch\.worktrees\repositories, ветка feat/repositories.
Старую задачу UoW и worktree full-persistence не возобновляй.
Прочитай AGENTS.md, GEMINI.md, docs/agent-collaboration.md и docs/agent-file-protocol.md.
План: docs/superpowers/plans/2026-10-10-repository-layer.md.
Дизайн: docs/superpowers/specs/2026-10-10-repository-design.md.
Используй только .agent-exchange/session.json и mailbox.json нового worktree.
Возьми ровно свежий READY для REP-01; остальные шаги выполняй только по отдельному READY от Codex.
Не коммить и не мержи. После отчёта и остановки всех команд опубликуй RESULT.
Затем запускай scripts/wait-agent-mailbox.ps1: TimeoutSeconds=3600, PollIntervalSeconds=10, Role=Gemini, SessionId из session.json, PreviousTaskId завершённой задачи и AfterSequence опубликованного RESULT. TaskId для ожидания Gemini не задавай.
При TIMEOUT продолжай ожидание. Соблюдай STOP; не выбирай следующую задачу самостоятельно.
```
