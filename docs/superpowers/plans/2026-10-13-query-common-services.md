# APP-QUERY-COMMON-01: shared query services and basic read access

> For Antigravity/Gemini: execute this one bounded task in the existing file-mode session.
> Codex owns independent review and commits. No subagent, agent CLI/API or executor change.

**Goal:** centralize authentication/pagination/ingredient snapshots across all eight reads and
remove unnecessary per-domain read capability grants, as explicitly approved by the user.

**Architecture:** two constructor-injected services in Application, with interfaces. Existing
five Query classes retain their scenario logic and validation order. All repository ownership
predicates and SQL remain unchanged. No base handlers/requests, flags or new middleware/pipeline.

**Tech stack:** existing pinned .NET10 SDK/packages; no dependency changes.

**Spec:** docs/decisions/2026-10-13-basic-read-access.md, with the baseline audit in
docs/superpowers/reports/2026-10-13-query-reuse-audit-codex.md. The decision and this plan supersede
that audit's older permission-preserving proposal. Read requirements/fresh-start/UI documents
referenced by AGENTS.md and the collaboration/file protocols.

## Session, baseline and boundaries

Primary D:\Projects\brewbotappfromscratch, feat/application, no worktrees. Baseline commit
667c3e899aacbba98837a3353cf4fe8982442cea. Same continuous session
6f0bc850-d30c-4488-947d-eec7f009758e, executor antigravity/file. Claim exact fresh READY before writes.
Initial correction_round0; at most three corrections in this task family.

Preserve AGENTS.md SHA25605BF10D1A77F0BCBA4F033681C004AA7CE655A90211F78DB678BDD861988FFEA and unrelated
untracked infrastructure review BA76E69448EFCC267A4586C22B638C2E03B09EDC65BB7B4CB84D6538CAE886A9.
Do not stage/commit/push/merge. No database connections, migrations, provisioning/refresh, DB/role
deletion, settings/registry/retirement changes or schema/model edits. Preserve current GET database
bbget_3569b40545ab702eed6149f26a7fb217. Prior previous-generation deletion is finished, not a new
cleanup authorization. Never print credentials. Context7 first for actual library documentation
questions; repository contracts govern behavior and pinned versions remain authoritative.

## Exact source allowlist

Create:
- server/src/BrewBotApp.Application/Common/Identity/IQueryAccessService.cs
- server/src/BrewBotApp.Application/Common/Identity/QueryAccessService.cs
- server/src/BrewBotApp.Application/Common/Validation/IQueryRequestValidator.cs
- server/src/BrewBotApp.Application/Common/Validation/QueryRequestValidator.cs
- server/tests/BrewBotApp.Application.Tests/Common/QueryAccessServiceTests.cs
- server/tests/BrewBotApp.Application.Tests/Common/QueryRequestValidatorTests.cs
- server/tests/BrewBotApp.Infrastructure.Tests/QueryServicesRegistrationTests.cs

Modify:
- server/src/BrewBotApp.Application/Common/Identity/IApplicationActorContext.cs
- server/src/BrewBotApp.Application/Inventory/Queries/InventoryQueries.cs
- server/src/BrewBotApp.Application/Inventory/Packages/InventoryPackageQueries.cs
- server/src/BrewBotApp.Application/Inventory/Reservations/InventoryReservationQueries.cs
- server/src/BrewBotApp.Application/Canonical/Queries/CanonicalIngredientQueries.cs
- server/src/BrewBotApp.Application/Recipes/Queries/RecipeQueries.cs
- server/src/BrewBotApp.Application/Recipes/README.md
- server/src/BrewBotApp.Infrastructure/DependencyInjection.cs
- server/tests/BrewBotApp.Application.Tests/Inventory/InventoryQueryTestDoubles.cs
- server/tests/BrewBotApp.Application.Tests/Inventory/InventoryReadTestDoubles.cs
- server/tests/BrewBotApp.Application.Tests/Inventory/InventoryQueriesTests.cs
- server/tests/BrewBotApp.Application.Tests/Inventory/Packages/InventoryPackageQueriesTests.cs
- server/tests/BrewBotApp.Application.Tests/Inventory/Reservations/InventoryReservationQueriesTests.cs
- server/tests/BrewBotApp.Application.Tests/Canonical/CanonicalIngredientSearchTestDoubles.cs
- server/tests/BrewBotApp.Application.Tests/Canonical/CanonicalIngredientQueriesTests.cs
- server/tests/BrewBotApp.Application.Tests/Recipes/RecipeQueryTestDoubles.cs
- server/tests/BrewBotApp.Application.Tests/Recipes/RecipeQueriesTests.cs
- server/tests/BrewBotApp.Application.Tests/Common/QueryResultTests.cs
- server/tests/BrewBotApp.Infrastructure.Tests/InventoryQueriesRegistrationTests.cs
- server/tests/BrewBotApp.Infrastructure.Tests/InventoryPackageReservationRegistrationTests.cs
- server/tests/BrewBotApp.Infrastructure.Tests/CanonicalIngredientQueriesRegistrationTests.cs
- server/tests/BrewBotApp.Infrastructure.Tests/RecipeQueriesRegistrationTests.cs
- server/tests/BrewBotApp.Get.IntegrationTests/TestActor.cs (actor shape only)
- server/tests/BrewBotApp.Postgres.IntegrationTests/Repositories/InventoryBalanceDatabaseTests.cs
- server/tests/BrewBotApp.Postgres.IntegrationTests/Repositories/InventoryPackageReservationDatabaseTests.cs
- server/tests/BrewBotApp.Postgres.IntegrationTests/Repositories/CanonicalIngredientSearchDatabaseTests.cs
  (these three: compile-only actor/constructor adaptation; do not change DB expectations or run them)
- docs/agent-tools/README.md
- docs/agent-tools/inventory/stock-summaries.md
- docs/agent-tools/inventory/packages-reservations.md
- docs/agent-tools/canonical/ingredient-search.md
- docs/agent-tools/recipes/list-details.md
- docs/superpowers/reports/2026-10-13-query-common-services-antigravity.md (assigned full report)
- This plan's evidence/checklist only. Do not rewrite Codex's decision or audit.

Delete server/src/BrewBotApp.Application/Common/Identity/ApplicationPermission.cs.
Do not edit QueryFailureKind: preserve existing enum values, including its currently unused
PermissionDenied member, to avoid changing unrelated numeric contracts. These reads must never
return it. SQL permission-denial tests in UnitOfWorkDatabaseTests are unrelated and must stay intact.
No repositories, public query/result DTOs, fixtures/manifests, TestSupport, runner, packages or API
edits. If an essential path is genuinely missing, report the concrete blocker before expanding scope.

## Contracts and implementation

- [x] Add meaningful RED regression tests for the newly approved authenticated-only behavior and
  shared validator boundaries; retain actual failure evidence before implementation. Existing
  permission-denied behavior tests are superseded: replace them with positive authenticated reads
  and authentication-before-validation cases, rather than merely deleting test coverage.
- [x] Implement interfaces and classes with these exact signatures:

```csharp
public interface IQueryAccessService
{
    (Guid UserId, QueryError? Error) CheckAccess(CancellationToken cancellationToken = default);
}

public interface IQueryRequestValidator
{
    QueryError? ValidatePagination(int offset, int limit);
    (IReadOnlyList<IngredientIdentity>? Snapshot, QueryError? Error) SnapshotIngredients(
        IReadOnlyList<IngredientIdentity>? ingredients);
}
```

QueryAccessService consumes IApplicationActorContext via constructor, null-checks it, uses a private
readonly actorContext field and qualifies it with this. Its entire per-call access policy is:

```csharp
cancellationToken.ThrowIfCancellationRequested();
var userId = this.actorContext.UserId;
return userId == Guid.Empty
    ? (Guid.Empty, new QueryError(QueryFailureKind.AuthenticationRequired))
    : (userId, null);
```

Read UserId once per call, never before cancellation and never cache it between calls. No UserId
input or assignment. IApplicationActorContext becomes a read-only Guid UserId property only.
Do not add permission booleans/default grants or a hidden viewer/admin bypass.

QueryRequestValidator is stateless. Pagination returns InvalidRequest/Offset before Limit for
offset<0 and limit outside1..200, otherwise null. Use exact existing capitalized field names:

```csharp
if (offset < 0)
{
    return new QueryError(QueryFailureKind.InvalidRequest, "Offset");
}
if (limit is < 1 or > 200)
{
    return new QueryError(QueryFailureKind.InvalidRequest, "Limit");
}
return null;
```

SnapshotIngredients preserves null, treats a non-null empty list as a detached empty snapshot,
checks IngredientSelectionValidation.MaxSelections BEFORE copying, copies with ToArray once,
then calls existing IngredientSelectionValidation.Validate on that copy. Return (null,error)
on failure and (snapshot,null) on success; no trimming/sorting/deduplication or semantic change.
Retain the existing static ingredient rule implementation; no new duplicated kind whitelist.

- [x] All five Query classes receive the two interfaces through constructor DI, with typed
  repository dependencies retained. Replace their private/inline access policy with the shared
  call and remove direct actorContext dependencies. For a failing access result construct the
  existing QueryResult<T>.Failure(access.Error); owned persistence still receives access.UserId.
- [x] Replace all six paging copies and four ingredient-snapshot copies with service calls.
  Make private validators instance methods where necessary. Preserve exact local ordering:

| Scenario | Checks after access |
| --- | --- |
| inventory.common | null query, paging |
| inventory.detailed | null query, ingredient snapshot, paging |
| inventory.packages list | null query, ingredient snapshot, paging |
| inventory.package detail | null query, PackageId |
| inventory.reservations | null query, optional InventoryItemId, ingredient snapshot, paging |
| canonical.search | null query, required Text, ingredient snapshot, paging |
| recipes.list | null query, paging, optional Text |
| recipes.detail | null query, RecipeId, optional VersionId |

Null query remains InvalidRequest/query. Keep all query snapshots, IDs, optional flags, textual
normalization and cancellation-token forwarding unchanged. Canonical text remains required
trimmed exact case-insensitive name/alias search with ambiguity preserved; recipe text remains
optional trimmed literal substring. Keep CountMatchesAsync and ListMatchesAsync separate.
Do not extract HasMore, sorting, hierarchy, aggregation or version selection in this task.

- [x] Register both new interfaces scoped in AddBrewBotApplication. No nested provider/context or
  IServiceProvider resolution in business code. Host still must supply actor context; use pure
  actor fakes and shared services/fakes for direct test construction. Remove obsolete permission
  booleans/counters/implementations from every actor in the allowlist, including compile-only suites.

## Required behavior and DI tests

- [x] Common access: canceled token before any actor getter read; empty actor returns
  AuthenticationRequired; nonempty actor succeeds with the same ID; one getter read per call;
  no cross-call ID cache; null constructor actor rejected. Cover no repository calls on canceled/
  unauthenticated scenarios in the five Query families.
- [x] Paging: offset-1/0/int.MaxValue, limit0/1/200/201; when both invalid return Offset.
  No new total-count/HasMore behavior. Snapshot null/empty/100/101, invalid kind/empty canonical ID/
  missing pair fields, exact indexed errors, original-list mutation after snapshot, duplicates/order
  retained and max-length rejected before copying (use a meaningful custom list to detect enumeration).
- [x] Preserve and extend scenario tests for simultaneous invalid inputs: inventory ingredient
  errors before paging; reservation InventoryItemId before Ingredients; canonical Text before
  Ingredients/paging; recipe paging before Text. Every eight read entry points succeeds for a
  valid nonempty actor with no capability API. Keep ownership/cancellation forwarding tests.
- [x] DI: both services scoped and same within scope, different scopes isolated; authenticated
  actor changes do not leak across scopes; missing actor fails resolution; stateless validator
  and query resolution use supplied services. Replace old denied-permission registration test
  with authentication/actor-isolation coverage. Never open a real DB in pure registration tests.

## Tool-card synchronization and decision links

- [x] Update all eight tools in the four listed cards: require authenticated trusted actor only,
  preserve owner isolation, remove read grants and PermissionDenied outcomes, update precedence
  to cancellation/authentication/unchanged request-validation order. Preserve every other input,
  output, error, unit, null, pagination rule and future-adapter status. Add decision reference to
  catalog and Recipes README. Do not claim a runtime tool exists.
- [x] Catalog recipe rows currently still say recipe acceptance pending despite commit667c3e8;
  correct that baseline status using the actual acceptance report, while describing this new
  basic-access change as pending independent acceptance until Codex verifies it.

## Final verification, evidence and stopped handoff

Use unique ignored evidence and actual measured wall times. Record logical processor count,
commands, exits, selected cases and cleanup; retain RED output plus exact final logs/TRX until review.

```powershell
$runEvidence = Join-Path '.artifacts/query-common-01' ([Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $runEvidence -Force
[Environment]::ProcessorCount
dotnet tool restore
dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore
dotnet csharpier format .
powershell -NoProfile -File scripts/check-code-style.ps1
dotnet build server/BrewBotApp.slnx -c Release -m
```

After final source formatting build the solution ONCE with bare -m; compile-only integration actor
adaptations must compile. Then launch these independent projects CONCURRENTLY, recording both
host command windows and exits; do not claim concurrent execution from checkboxes:

```powershell
dotnet test server/tests/BrewBotApp.Application.Tests/BrewBotApp.Application.Tests.csproj -c Release --framework net10.0 --no-build --no-restore --filter 'FullyQualifiedName~QueryAccessServiceTests|FullyQualifiedName~QueryRequestValidatorTests|FullyQualifiedName~InventoryQueriesTests|FullyQualifiedName~InventoryPackageQueriesTests|FullyQualifiedName~InventoryReservationQueriesTests|FullyQualifiedName~CanonicalIngredientQueriesTests|FullyQualifiedName~RecipeQueriesTests|FullyQualifiedName~QueryResultTests' --logger 'trx;LogFileName=application.trx' --results-directory $runEvidence -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0
dotnet test server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj -c Release --framework net10.0 --no-build --no-restore --filter 'FullyQualifiedName~QueryServicesRegistrationTests|FullyQualifiedName~InventoryQueriesRegistrationTests|FullyQualifiedName~InventoryPackageReservationRegistrationTests|FullyQualifiedName~CanonicalIngredientQueriesRegistrationTests|FullyQualifiedName~RecipeQueriesRegistrationTests' --logger 'trx;LogFileName=infrastructure.trx' --results-directory $runEvidence -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0
git diff --check
```

No GET scenarios selected: this task changes pure authentication/request validation and constructor
wiring; normalized repository arguments, ownership predicates, SQL, mappings and fixture facts are
unchanged. Existing GET actors already authenticated valid users; removing redundant grant flags
does not change their executed database path. No integration/round-trip/provisioning runner command
is authorized. If implementation exposes an actual changed DB read path, report it for targeted
selection rather than silently executing a broad suite. The SQL privilege tests are unrelated.

- [x] Source grep: no ApplicationPermission or HasPermission left in current source/tests; no
  PermissionDenied construction in the eight queries. Historical documents/general enum and
  PostgreSQL privilege-denial helpers remain as history/unrelated API contracts.
- [x] Review own exact diff/allowlist and tool-card parity. Preserve user baselines. Remove only
  own unneeded temporary artifacts, retain evidence still needed for Codex review and report paths.
- [x] Full assigned report includes assignment/session/baseline, changed paths, exact commands,
  CPU/concurrency/elapsed/results, limitations and cleanup. Stop every task command/write BEFORE
  RESULT. Put outcome and commands_stopped=true INSIDE result with message and exact report_path.
  Use incomplete/blocked if a gate failed, not completed. No commits/merge/push.
- [x] After RESULT run shared scripts/wait-agent-mailbox.ps1, Role Gemini, same session,
  PreviousTaskId APP-QUERY-COMMON-01, AfterSequence your published result, poll10, timeout3600;
  repeat on TIMEOUT. A stopped IDE needs supported resumption, not a watcher-only promise.
