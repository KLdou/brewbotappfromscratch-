# Inventory package and reservation queries implementation plan — APP-INV-02

> For agentic workers: use executing-plans for this single bounded task. Repository collaboration
> policy takes precedence over skill defaults: Gemini implements, Codex independently reviews
> and commits. Do not spawn additional workers/reviewers or commit as the implementer.

**Goal:** Implement owner-scoped Application reads for package lists, package details and active
reservation lists, with exact counts and pagination.

**Acceptance:** Codex accepted APP-INV-02-R1 on 2026-10-11 after independent final style/build
and 278 passing checks. Final user acceptance and main integration remain pending. See the
Codex report for evidence and the policy-blocked raw-file cleanup limitation.

**Architecture:** Application owns typed contracts and handlers; Infrastructure adds two COUNT
operations to the existing inventory repository. Both layers enforce their respective trusted
ownership boundaries. API/AI adapters remain deferred.

**Tech stack:** SDK 10.0.401, net10.0, EF Core 10.0.12, Npgsql/EF provider 10.0.3,
xUnit 2.9.3, CSharpier 1.3.0; preserve existing package locks and versions.

**Spec:** `docs/superpowers/specs/2026-10-10-application-inventory-packages-reservations-design.md`.
Its exact signatures, field names, error/validation ordering and read semantics are authoritative.

## Assignment identity and constraints

- Task family APP-INV-02; current assignment APP-INV-02-R1, correction round 1;
  executor Antigravity/Gemini, file transport. Preserve initial implementation and evidence.
- Worktree `D:/Projects/brewbotappfromscratch/.worktrees/application-inventory`,
  branch `feat/application-inventory`. Implementation predecessor `8d41cd2`; Codex's subsequent
  design/plan commit `1957ef0c696d9344a82119f89a5d2b87923e41d9` is the handoff baseline.
  Verify the branch and preserve existing APP-INV-02 changes when resuming; do not reset them.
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
- The user activated file mode in both chats and forwarded Gemini's confirmation that all task
  commands/writes stopped before transition. Resume the same task and saved partial implementation,
  not a duplicate assignment. Read docs/agent-file-protocol.md, then atomically claim the exact
  READY task/sequence in this worktree before editing. Session ID remains
  `8de39634-c182-4c3c-9a46-e1d5dfe3d8ff`; transport files are allowed for coordination.
- Deliver the full report, stop all task commands/writes, publish RESULT with commands_stopped=true,
  then follow the shared scripted-wait contract. Do not restart already completed steps blindly;
  verify their saved evidence. User-reported 53 passing checks are not independent acceptance.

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

- [x] **2. Record red evidence.** Run new behavioral tests against minimal compileable contract
  scaffolding before completing production behavior; record command, actual failure and its cause.
  Missing symbols may be recorded during scaffolding, but do not call compilation failures alone
  proof that the behavior test detects the intended missing logic. TDD builds are separate from
  the one final post-edit solution build.

- [x] **3. Implement exact Application contracts from the spec.** Constructor order for new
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

- [x] **4. Add two repository counts and prove predicate parity.** Implement exact
  CountPackagesAsync/CountActiveReservationsAsync signatures from the spec using existing
  IRepository.CountAsync and scalar predicates. Validate ownerId/filter at persistence boundary.
  COUNT ignores Offset/Limit. Package COUNT matches stored IngredientKind, canonical filter and
  IncludeArchived; it includes empty nonarchived packages. Reservation COUNT matches Status=Active
  and optional InventoryItemId/CanonicalIngredientId via AND, preserving canonical-only rows.
  No materialization to count. Test owner isolation, archive/status, nullable mapping, each filter
  and both filters, empty sets, offset beyond end and pagination-independent counts. Preserve all
  existing List/Get results. Update old fake implementations for added interface members.

- [x] **5. Register and test scoped DI.** Register IInventoryPackageQueries and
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

- [x] **7. Extend the maintained runner filter.** Add the new class to non-Baseline PostgreSQL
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

- [x] **9. Cleanup and stopped handoff.** Remove unneeded step-owned helpers/temps. Retain final
  logs/TRX/cleanup reports for Codex review, documenting each retained path and reason. Do not
  delete reusable lock/gate files or another task's resources. Mark only actually verified items.
  Write full report to
  `docs/superpowers/reports/2026-10-11-application-inventory-packages-reservations-antigravity.md`:
  task/plan identity, changed files, exact commands/exits/results, red/green evidence, limitations,
  CPU/concurrency/time, real PostgreSQL/SQL-count evidence, ownership cleanup and stopped confirmation.
  Stop all task commands/writes before publishing RESULT and the absolute report path to Codex.
  Then run scripts/wait-agent-mailbox.ps1 as Gemini according to the file protocol; repeat TIMEOUT
  windows and report explicitly if the IDE cannot keep its waiting turn active.
  Do not commit. Codex independently reviews after stopped confirmation, verifies, commits and
  records the hash; main integration remains subject to the user's final feature acceptance.

## Correction APP-INV-02-R1 — evidence gaps from independent review

Initial implementer evidence is real: TRX contains 87 Application, 156 Infrastructure and 6
focused PostgreSQL passing tests, and cleanup reports no failures. Initial behavioral red log
contains 51 failures / 2 passes against missing implementation. These results do not prove all
approved acceptance cases. Codex has reviewed the source; no production-contract defect is
currently established. Do not change production behavior merely to increase test coverage.
Preserve the initial report/evidence and append the correction's commands and results.

The correction changes only the existing new Application test files, InventoryReadTestDoubles.cs
if necessary, InventoryPackageReservationDatabaseTests.cs, this checklist and the assigned
Antigravity report. Keep every other implementation file unchanged unless a new test establishes
an actual contract defect; report such a defect to Codex before expanding the correction scope.
Codex's parallel AGENTS.md and docs/agent-tools changes were explicitly requested by the user;
do not edit, format, stage or attribute those documents to this correction.

- [x] **R1.1 Application contract edges.** Add simultaneous-invalid-field cases proving package
  list precedence CanonicalIngredientId -> IngredientKind -> Offset -> Limit and reservation list
  precedence InventoryItemId -> CanonicalIngredientId -> Offset -> Limit, with zero repository
  calls. Assert exactly one actor UserId read on a successful package card. Prove repository-origin
  cancellation propagates unchanged with the same token: count failure prevents list for each
  list handler, list cancellation propagates for each, and card cancellation propagates. Existing
  pre-cancel tests cover a different branch and are retained. Prove returned list items preserve
  nullable properties, canonical-only reservation identity, fulfilled/reserved fields and separate
  units (g/ml/each) without transformation, using meaningful DTO assertions.
- [x] **R1.2 PostgreSQL cases that distinguish implementations.** Existing package combined
  filter uses only mutually matching Canonical/Kind data, and reservation queries never combine
  their two filters. Add positive and conflicting AND filters for both lists; conflicting filters
  must return TotalRows=0 and no Items on PostgreSQL. Prove stored package IngredientKind is used
  when it differs from the linked canonical Kind. Assert a valid random missing card is the same
  NotFound/null Field as foreign and hidden-archive cards. Add reservation first/last pagination
  and int.MaxValue beyond-end cases with exact TotalRows/HasMore and no overlap. Assert nullable
  package properties and distinct properties for two packages of the same canonical ingredient
  remain distinct. The existing graphA active reservation already has FulfilledAmount=100,
  ReservedAmount=500 and a past ExpiresAt: assert those exact unchanged values (no second
  subtraction), and retain its inclusion after reads. Use existing owned fixtures only.
- [x] **R1.3 Complete command evidence.** The new CommandRecorder only overrides asynchronous
  execution methods, and several operations omit write/tracker assertions. Capture synchronous
  and asynchronous reader/scalar/nonquery executions. For every exercised successful/empty list
  assert exactly two commands and two SELECTs; for every successful/missing/foreign/hidden card
  assert exactly one command and one SELECT. Assert zero writes and an empty tracker after each
  operation. Preserve scalar projections and the existing scoped context. Do not print secrets.
- [x] **R1.4 Final gates and stopped result.** Run the unchanged final style/runner commands
  after the final test edit; one final Release build with bare -m, then concurrent tests without
  rebuilding. Record actual counts/names, CPU/elapsed/exits and independent owned cleanup.
  Mark only verified checklist items; report initial gaps and their resolution honestly. Preserve
  needed initial evidence, clean unnecessary correction-owned temporary files, stop all task
  commands/writes and publish RESULT for APP-INV-02-R1 with the same assigned full report path.

Codex review evidence and scope are recorded in
`docs/superpowers/reports/2026-10-11-application-inventory-packages-reservations-codex.md`.
