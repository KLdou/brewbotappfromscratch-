# Inventory package and reservation queries implementation plan — APP-INV-02

> For agentic workers: use executing-plans for this single bounded task. Repository collaboration
> policy takes precedence over skill defaults: Gemini implements, Codex independently reviews
> and commits. Do not spawn additional workers/reviewers or commit as the implementer.

**Goal:** Implement owner-scoped Application reads for package lists, package details and active
reservation lists, with exact counts and pagination.

**Architecture:** Application owns typed contracts and handlers; Infrastructure adds two COUNT
operations to the existing inventory repository. Both layers enforce their respective trusted
ownership boundaries. API/AI adapters remain deferred.

**Tech stack:** SDK 10.0.401, net10.0, EF Core 10.0.12, Npgsql/EF provider 10.0.3,
xUnit 2.9.3, CSharpier 1.3.0; preserve existing package locks and versions.

**Spec:** `docs/superpowers/specs/2026-10-10-application-inventory-packages-reservations-design.md`.
Its exact signatures, field names, error/validation ordering and read semantics are authoritative.

## Assignment identity and constraints

- Task APP-INV-02, initial round 0; executor Antigravity/Gemini, manual transport.
- Worktree `D:/Projects/brewbotappfromscratch/.worktrees/application-inventory`,
  branch `feat/application-inventory`. Implementation predecessor `8d41cd2`; Codex's subsequent
  design/plan commit is the handoff baseline. Verify branch and clean task files before editing.
- User approved proceeding with packages/reservations and explicitly selected Gemini on 2026-10-11.
  Previous Luna tasks stopped and were reconciled; native live-agent inspection showed only Codex.
- Read worktree AGENTS.md, GEMINI.md, docs/agent-collaboration.md, source requirements,
  fresh-start decision, UI reuse decision/read-models and the exact spec above.
- Context7 first for tool/library/framework/SDK documentation: resolve ID, query docs, compare
  pinned versions. If unavailable or insufficient, state this and use official primary docs.
- No changes to root main workspace, other worktrees, old application, domain/schema/migrations,
  dependencies/SDK, generic repository/UoW, existing summary query behavior, auth endpoints,
  calculators, universal read tool or transport scripts. Never read/print credentials.
- Only the implementer edits task source while running. No commit, merge, push or publication.
  Root and worktree STOP markers must be checked before editing, after resumption and at handoff.
- No file-mode activation: do not create/claim mailbox or run a mailbox monitor. Return the report
  path and stopped confirmation in the existing Gemini chat; the user forwards completion to Codex.

## Exact file allowlist

Create in `server/src/BrewBotApp.Application/Inventory/Packages/`:
`IInventoryPackageQueries.cs`, `InventoryPackageQueries.cs`, `InventoryPackageQuery.cs`,
`InventoryPackagePage.cs`.

Create in `server/src/BrewBotApp.Application/Inventory/Reservations/`:
`IInventoryReservationQueries.cs`, `InventoryReservationQueries.cs`, `InventoryReservationPage.cs`.

Modify:

- `server/src/BrewBotApp.Application/Inventory/IInventoryRepository.cs` — two count signatures only.
- `server/src/BrewBotApp.Application/Common/Queries/QueryFailureKind.cs` — append NotFound.
- `server/src/BrewBotApp.Infrastructure/Repositories/InventoryRepository.cs` — COUNT implementations;
  private shared predicates are allowed if existing List/Get behavior is preserved exactly.
- `server/src/BrewBotApp.Infrastructure/DependencyInjection.cs` — register both new interfaces scoped.
- `server/tests/BrewBotApp.Application.Tests/Inventory/InventoryQueryTestDoubles.cs` — implement new
  interface members in the existing aggregate-only fake without weakening its existing assertions.
- `server/tests/BrewBotApp.Infrastructure.Tests/InventoryQueriesRegistrationTests.cs` — implement
  added fake members as necessary, retaining existing scope isolation tests.
- `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/InventoryRepositoryTests.cs` — count tests.
- `artifacts/reusable/verify-inventory-queries.ps1` — include the new PostgreSQL test class in the
  non-Baseline filter; preserve existing runner ownership/cleanup/concurrency/error semantics.
- This plan's evidence-backed checklist and the assigned implementer report below.

Create tests:

- `server/tests/BrewBotApp.Application.Tests/Inventory/InventoryReadTestDoubles.cs`.
- `server/tests/BrewBotApp.Application.Tests/Inventory/Packages/InventoryPackageQueriesTests.cs`.
- `server/tests/BrewBotApp.Application.Tests/Inventory/Reservations/InventoryReservationQueriesTests.cs`.
- `server/tests/BrewBotApp.Infrastructure.Tests/InventoryPackageReservationRegistrationTests.cs`.
- `server/tests/BrewBotApp.Postgres.IntegrationTests/Repositories/InventoryPackageReservationDatabaseTests.cs`.

Temporary evidence is allowed only under ignored `.artifacts/application-inventory-packages/`
or the existing runner's uniquely owned `.artifacts/application-inventory/<run-id>/`.
If essential changes exceed this allowlist, stop and report the exact blocker; do not expand scope.

## Single bounded task: contracts, handlers, counts and acceptance tests

- [ ] **1. Establish behavioral tests before implementation.** Use existing ActorFake and add
  InventoryReadRepositoryFake implementing IInventoryRepository. Capture owner/filter/token and
  call order for all new operations. Give it PackageCount (int), Packages (IReadOnlyList of
  InventoryPackageSummary), PackageDetails (nullable InventoryPackageDetails), ReservationCount
  (int), Reservations (IReadOnlyList of InventoryReservationSnapshot), plus configurable failures.
  Other aggregate members may reject unsupported calls. Keep these fakes handwritten, no packages.

  Meaningful tests include an offset beyond the last row and a missing card:

  ```csharp
  var actor = new ActorFake(Guid.NewGuid(), inventoryRead: true);
  var repository = new InventoryReadRepositoryFake { PackageCount = 3, Packages = [] };
  var queries = new InventoryPackageQueries(repository, actor);
  var query = new InventoryPackageFilter(Offset: int.MaxValue, Limit: 200);
  var result = await queries.ListPackagesAsync(query);
  Assert.True(result.IsSuccess);
  Assert.Empty(result.Value!.Items);
  Assert.Equal(3, result.Value.TotalRows);
  Assert.False(result.Value.HasMore);
  Assert.Equal(query, result.Value.Query);

  var missing = await queries.GetPackageAsync(new InventoryPackageQuery(Guid.NewGuid()));
  Assert.Equal(QueryFailureKind.NotFound, missing.Error!.Kind);
  Assert.Null(missing.Value);
  ```

  Cover all auth/validation branches for each operation, including pre-cancellation before actor
  reads, UserId read exactly once, permission denial before input validation, null input, empty
  IDs, invalid kinds and case, offset/limit bounds. Assert zero repository calls on rejection.
  Cover first/middle/last/empty/beyond-end pages, query echo, count-before-list on the same owner,
  cancellation propagation and repository exceptions from either count or list; count failure
  prevents list execution. Preserve nullable values, canonical-only reserves and separate units.

- [ ] **2. Record red evidence.** Run new behavioral tests against minimal compileable contract
  scaffolding before completing production behavior; record command, actual failure and its cause.
  Missing symbols may be recorded during scaffolding, but do not call compilation failures alone
  proof that the behavior test detects the intended missing logic. TDD builds are separate from
  the one final post-edit solution build.

- [ ] **3. Implement exact Application contracts from the spec.** Constructor order for new
  handlers is `(IInventoryRepository inventoryRepository, IApplicationActorContext actorContext)`;
  reject null dependencies. Inputs reuse existing InventoryPackageFilter/InventoryReservationFilter.
  Add InventoryPackageQuery/Page and InventoryReservationPage exactly as specified.
  Append NotFound after InvalidData; keep existing enum numeric values. Validate in spec order.

  Every operation checks cancellation, reads trusted UserId once, authorizes InventoryRead, then
  validates input. Lists sequentially count then fetch a page, passing the same owner/filter/token.
  Do not run parallel EF operations in one scope. Page metadata is:

  ```csharp
  var hasMore = (long)query.Offset + items.Count < totalRows;
  return QueryResult<InventoryPackagePage>.Success(
      new InventoryPackagePage(items, query, totalRows, hasMore));
  ```

  Card null maps to NotFound with null Field. Do not reinterpret foreign/hidden archived objects,
  infer missing values, subtract fulfilled reserves again, expire reserves during reads or calculate
  free amounts. Do not change existing common/detailed behavior. Keep new helpers private unless
  explicitly part of the spec; no service location or new general framework.

- [ ] **4. Add two repository counts and prove predicate parity.** Implement exact
  CountPackagesAsync/CountActiveReservationsAsync signatures from the spec using existing
  IRepository.CountAsync and scalar predicates. Validate ownerId/filter at persistence boundary.
  COUNT ignores Offset/Limit. Package COUNT matches stored IngredientKind, canonical filter and
  IncludeArchived; it includes empty nonarchived packages. Reservation COUNT matches Status=Active
  and optional InventoryItemId/CanonicalIngredientId via AND, preserving canonical-only rows.
  No materialization to count. Test owner isolation, archive/status, nullable mapping, each filter
  and both filters, empty sets, offset beyond end and pagination-independent counts. Preserve all
  existing List/Get results. Update old fake implementations for added interface members.

- [ ] **5. Register and test scoped DI.** Register IInventoryPackageQueries and
  IInventoryReservationQueries in AddBrewBotApplication. No default actor implementation.
  Test missing trusted actor rejection, same handler within a scope, different handlers across
  two coexisting scopes from one host/provider, same scoped repository/context and different
  immutable actor identities. Confirm owner-bound results for both new interfaces.

- [ ] **6. Prove PostgreSQL behavior with the owned fixture.** New
  InventoryPackageReservationDatabaseTests uses the existing OwnedPersistenceFixture and real
  Npgsql. Seed owner A/B, mapped/unmapped packages, empty/archive packages, multiple identical
  ingredient packages with different properties, active/nonactive and bound/canonical-only reserves.
  Verify counts/paging/filter AND, beyond-end pages, package details and foreign/hidden NotFound.
  Record commands after setup; count all database executions (reader/scalar/nonquery), assert two
  SELECTs per list and one per card, zero writes and empty change tracker. Count parity and no
  accidental entity materialization must be proved on PostgreSQL, not just an async LINQ fake.
  SQL/exception evidence must not contain credentials.

- [ ] **7. Extend the maintained runner filter.** Add the new class to non-Baseline PostgreSQL
  filtering, preserving the existing inventory regression classes:

  ```powershell
  if (-not $Baseline) {
      $postgresFilter += '|FullyQualifiedName~InventoryPackageReservationDatabaseTests'
  }
  ```

  The runner already builds once and executes Application, Infrastructure and focused PostgreSQL
  projects concurrently with independent finally cleanup. Do not replace it with serial runs or
  introduce a persistent second runner. Environment file is the root project's existing
  `D:/Projects/brewbotappfromscratch/.env`; pass only its path, never copy or print its contents.

- [ ] **8. Final style and verification after the last source edit.** From the exact worktree:

  ```powershell
  dotnet tool restore
  dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore
  dotnet csharpier format .
  powershell -NoProfile -ExecutionPolicy Bypass -File artifacts/reusable/verify-inventory-queries.ps1 -EnvFile D:/Projects/brewbotappfromscratch/.env
  git diff --check
  ```

  If solution restore is required before --no-restore formatting, run
  `dotnet restore server/BrewBotApp.slnx` first. Rename any noncompliant private fields
  semantically; IDE1006 lacks solution-wide Fix All. The maintained runner invokes the nonmutating
  style script, then exactly one final `dotnet build server/BrewBotApp.slnx -c Release -m`.
  Tests use Release/net10.0, --no-build --no-restore, RunConfiguration.MaxCpuCount=0,
  xUnit.MaxParallelThreads=0. Record actual logical processors, test counts/flags/elapsed and exits.
  Prove new tests ran by TRX names, not only project exit codes. No full round-trip rerun is needed.
  Missing/malformed PostgreSQL configuration is a failed gate; never use an in-memory fallback.
  Preserve owned database identity/name <=63 bytes, exact cleanup and interruption recovery.
  Do not weaken maintenance-gate timeouts or concurrency to hide failures.

- [ ] **9. Cleanup and stopped handoff.** Remove unneeded step-owned helpers/temps. Retain final
  logs/TRX/cleanup reports for Codex review, documenting each retained path and reason. Do not
  delete reusable lock/gate files or another task's resources. Mark only actually verified items.
  Write full report to
  `docs/superpowers/reports/2026-10-11-application-inventory-packages-reservations-antigravity.md`:
  task/plan identity, changed files, exact commands/exits/results, red/green evidence, limitations,
  CPU/concurrency/time, real PostgreSQL/SQL-count evidence, ownership cleanup and stopped confirmation.
  Stop all commands/writes before returning status and absolute report path to the user.
  Do not commit. Codex independently reviews after stopped confirmation, verifies, commits and
  records the hash; main integration remains subject to the user's final feature acceptance.
