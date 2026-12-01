# Brew session detail implementation plan

**Task** — `APP-BREW-GET-01-DETAIL`, the detail slice of `APP-BREW-GET-01`.

**Goal** — read an owned actual brew session, its frozen plan reference, effective ingredient usage and actual steps for the viewer.

**Architecture** — extend the scoped Application query and Infrastructure repository used by the session list. Project the saved facts through the existing unit of work. Use up to three SELECTs per visible session, with a bounded query count independent of child count.

**Baseline** — `adce11bd3293f15b03228415e30969d1a969461f` on `feat/application` in `D:\Projects\brewbotappfromscratch`. .NET SDK 10.0.401. Antigravity uses manual handoff and owns the tests and RED–GREEN cycle. Codex owns review, acceptance and commit.

[Query roadmap](2026-10-13-next-query-scenarios.md#4-фактические-варки) · [Requirements](../../requirements/ai_first_homebrewing_architecture_spec.md#37-brewsession) · [Usage decision](../../decisions/2026-10-07-product-clarifications.md) · [Viewer contract](../../architecture/2026-10-07-ui-read-models.md) · [Brewing schema](../../architecture/schema/modules/06-brewing.md) · [Access](../../decisions/2026-10-13-basic-read-access.md) · [GET policy](../../decisions/2026-10-11-targeted-integration-tests.md)

## Application contract

- `BrewSessionDetailsQuery(Guid BrewSessionId, bool IncludeArchived = false)`. `IBrewSessionQueries.GetSessionAsync(BrewSessionDetailsQuery query, CancellationToken cancellationToken = default)` returns `Task<QueryResult<BrewSessionDetails>>`. `IBrewSessionRepository.GetSessionAsync(Guid ownerId, BrewSessionDetailsQuery query, CancellationToken cancellationToken = default)` returns the same type.
- Check cancellation, authenticate with the trusted `IQueryAccessService`, then validate null `query` and empty `BrewSessionId` in that order. Invalid requests have kind `InvalidRequest` and field `query` or `BrewSessionId`. Forward the trusted owner, request and token and propagate the repository result. The request has no actor field, pagination or additional grants.
- At the repository boundary check cancellation, reject an empty owner with `ArgumentException` and a null request with `ArgumentNullException`, before SQL. Filter the root by owner, session ID and the session's own archive flag. Missing, other-owner and hidden archived sessions return `NotFound` with no field, even when the archived session's ID is known. `IncludeArchived` never broadens ownership. An archived source plan does not hide an otherwise visible session.
- `BrewSessionDetails` contains `BrewSessionSummary Metadata`, `BrewSessionFrozenPlanReference FrozenPlanReference`, `IReadOnlyList<BrewSessionActualIngredient> ActualIngredients`, `IReadOnlyList<BrewSessionActualStep> ActualSteps`, `bool RemindersEnabled`, `string? InternalNotes` and `string? PublicNotes`. Reuse the summary unchanged. Keep its nullable session name and UTC timestamps. Notes and reminder state are saved facts in this owner-private response.
- `BrewSessionFrozenPlanReference` contains `Guid BrewPlanId`, `Guid PlanRevisionId`, `int RevisionNumber` and `string NameSnapshot`. Project the revision selected by the session's `PlanRevisionId` with the same owner and plan ID. The schema connects it to the plan's frozen revision. If the exact selected revision is unavailable, return `InvalidData` on `PlanRevisionId`. The label comes from the saved revision even when the plan label differs or the session name is null.
- `BrewSessionActualIngredient` contains `Guid UsageId`, `Guid RevisionId`, `int RevisionNumber`, `Guid? PlanIngredientId`, `Guid? InventoryItemId`, `string StockMode`, `string OriginalName`, `Guid? CanonicalAtUseId`, `decimal Amount`, `string Unit`, `string? IngredientKind`, `string? ManufacturerName`, `string? CountryOfOrigin`, `string? Form`, `int? CropYear`, `decimal? AlphaAcidPercent`, `decimal? ColorEbc`, `decimal? ExtractPercent`, `string? ExtractBasis`, `decimal? MoisturePercent`, `decimal? ConcentrationPercent`, `string? ConcentrationBasis`, `decimal? DensityGPerMl`, `string? GrainState`, `DateTimeOffset? OccurredAt`, `DateTimeOffset RevisionCreatedAt` and `string? Notes`. Read the links and stock mode from the usage header and historical values from its exact current revision. Keep saved decimal values, units, bases and nulls, including known zero. `RevisionCreatedAt` is record creation and `OccurredAt` is physical use when known.
- A null `CurrentRevisionId` means that the header supplies no effective actual usage. Omit that header from `ActualIngredients`. A non-null pointer must resolve by revision, owner, usage and session. Retain the header in the SQL projection when the join finds no matching revision so the query returns `InvalidData` on `CurrentRevisionId` without partial results. Resolve the pointer before checking `IsVoid`. An exact void revision excludes that entire usage from the card. Superseded rows stay in history. Cancellation of the session keeps effective usage visible. Order included lines by `OccurredAt ASC` with nulls last, then `UsageId ASC`.
- `BrewSessionActualStep` contains `Guid StepId`, `Guid? PlanStepId`, `Guid? ParentStepId`, `string Kind`, `string NameSnapshot`, `int Position`, `string Status`, `DateTimeOffset? EstimatedStartAt`, `DateTimeOffset? EstimatedEndAt`, `DateTimeOffset? ActualStartAt`, `DateTimeOffset? ActualEndAt`, `DateTimeOffset? ConfirmedAt` and `string? Notes`. Return a flat list in `Position ASC, StepId ASC` order. Parent IDs supply hierarchy. Preserve null links and independent estimate, actual and confirmation instants. Both child lists are empty arrays when there are no visible rows.

## Projection

- Scope the root SELECT by owner and session. Left-project the exact scoped frozen revision in that SELECT so an invalid reference is distinguishable from an unavailable session. An unavailable root requires only one SELECT, with no child reads.
- Filter each child source by owner, session, plan ID and frozen revision ID in SQL. For usage, exclude unset pointers in SQL and use a left join or equivalent nullable projection of the exact matching revision. Keep unmatched non-null pointers distinguishable from void matches. Order in SQL or in the bounded in-memory assembly of the one selected session's rows.
- Use explicit scalar projections and no tracking. Only `brew_session`, `brew_plan_revision`, `brew_ingredient_usage`, `brew_usage_revision` and `brew_session_step` are required. Use the existing repository and scoped unit of work. Preserve list behavior, its projections and its budget. Do not load the stock, dictionary, current plan or recipe data for this read.
- Keep measurements, calculations, events, device data, valuation and cost, history queries, write operations, UI and runtime API/AI adapters outside the assignment.

## Behavioral tests and verification

1. [ ] Add compiling contract scaffolds and tests. Run Application tests and the persistent `sessions.detail` checks against the scaffolds. Record actual behavioral failures of the new tests. A compilation or setup failure, an exception from an unimplemented stub, or a filter that discovers zero cases does not count as RED. Use a deliberately incomplete result so normal assertions reach the missing behavior.
2. [ ] Cover Application authorization/error precedence, empty and null inputs, cancellation, zero persistence calls for rejected requests, and exact owner/request/token forwarding and result propagation. Extend the existing list test double only as needed to satisfy the repository interface. Use a pure Infrastructure check for missing, foreign, other-usage and other-session matches behind a non-null pointer. Use the production decision on projected data and in-memory inputs for these inconsistent states. Keep invalid states out of the persistent database. Cover the usage ordering with independent inputs if the fixtures do not discriminate all tie-breakers.
3. [ ] Register all new GET methods under `sessions.detail` in `artifacts/reusable/get-test-scenarios.json`. Derive expected values from the documented [fixture rows](2026-11-30-brew-session-detail-fixtures.md) and [session fixture list](2026-11-30-brew-session-list.md), using independent expected literals. At minimum verify:
   - Session 1 points to plan 3 and revision 5 with snapshot name `Saved Revision 5` and a null session name. It returns usage 1 revision 2 with `96.25 g`, its tracked package and plan link, saved snapshot, true zero color and recorded time. Usage 2 is `2.125 ml` with null occurrence time and links and populated concentration provenance. Usage 3 is absent, including its previous positive revision. The two steps keep the tied position, ID order, parent and plan links, separate estimate, actual and confirmation times, and nullable fields.
   - Session 2 contains an unset usage header and returns empty collections. Session 3 has no child rows and returns empty collections. Session 4 is `NotFound` by default and returns the saved completed/archived instants with the archive option. Session 5 is cancelled and its source plan is archived. It remains visible by default, with the saved cancellation timestamp, disabled reminders, usage `2 each` and the cancelled step with unknown times.
   - An unknown session and a known session requested by the other owner both return `NotFound` with no field in one SELECT, including with `IncludeArchived=true`. Exercise invalid input, anonymous actor, direct owner guard and cancellation with zero query SQL. Check successful reads using the existing recorder for SELECT count, intended table/projection boundaries, zero mutations and an empty change tracker.
4. [ ] Implement the real projections and validation, then add `brew_session_get` and link it in the tool catalog. Document inputs, trusted access, errors, all response fields with units and nullability, sorting and examples. The card describes the Application method and future tool. Existing list documentation remains intact.
5. [ ] Run the following final commands from the primary checkout. Use the confirmed `brew-session-detail-v1` reader settings in `.env.get-tests.local` with SELECT-only preflight. The GET selection covers the new detail path and the existing list path sharing the modified query/repository. Mutating/round-trip checks are deferred under the targeted policy. Record exact commands, logical CPU count, effective concurrency, counts and elapsed times.

```powershell
dotnet tool restore
dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore
dotnet csharpier format .
powershell -File scripts/check-code-style.ps1
dotnet build server/BrewBotApp.slnx -c Release -m

# Run these independent pure test projects concurrently after the build.
dotnet test server/tests/BrewBotApp.Application.Tests/BrewBotApp.Application.Tests.csproj -c Release -f net10.0 --no-build --no-restore --filter 'FullyQualifiedName~BrewSessionQueriesTests|FullyQualifiedName~BrewSessionDetailQueriesTests' -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0
dotnet test server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj -c Release -f net10.0 --no-build --no-restore --filter 'FullyQualifiedName~BrewSessionRegistrationTests|FullyQualifiedName~BrewSessionDetailProjectionTests' -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0

powershell -File artifacts/reusable/verify-get-queries.ps1 -Scenarios 'sessions.detail,sessions.list' -EnvFile .env.get-tests.local -NoBuild
git diff --check
```

6. [ ] Antigravity records RED and GREEN evidence, cleans its temporary files, stops all task writes and commands, and returns the task ID and report path to the user. Codex then reviews the actual code and independent expectations, verifies the affected gates, removes only task-owned temporary evidence and records a focused Conventional Commit. The preceding [fixture rollout](../reports/2026-12-01-brew-session-detail-maintenance-execution-codex.md) is evidence of fixture readiness, separate from this task's GET result.

## Exact Antigravity write scope

- `server/src/BrewBotApp.Application/BrewSessions/IBrewSessionRepository.cs`
- `server/src/BrewBotApp.Application/BrewSessions/Queries/IBrewSessionQueries.cs`
- `server/src/BrewBotApp.Application/BrewSessions/Queries/BrewSessionQueries.cs`
- `server/src/BrewBotApp.Application/BrewSessions/Models/Queries/BrewSessionDetailsQuery.cs`
- `server/src/BrewBotApp.Application/BrewSessions/Models/Results/BrewSessionDetails.cs`
- `server/src/BrewBotApp.Application/BrewSessions/Models/Results/BrewSessionFrozenPlanReference.cs`
- `server/src/BrewBotApp.Application/BrewSessions/Models/Results/BrewSessionActualIngredient.cs`
- `server/src/BrewBotApp.Application/BrewSessions/Models/Results/BrewSessionActualStep.cs`
- `server/src/BrewBotApp.Infrastructure/Repositories/BrewSessionRepository.cs`
- `server/src/BrewBotApp.Infrastructure/Repositories/BrewSessionDetailProjection.cs` if needed for projection and in-memory assembly that the repository actually invokes.
- `server/tests/BrewBotApp.Application.Tests/BrewSessions/BrewSessionQueriesTests.cs`
- `server/tests/BrewBotApp.Application.Tests/BrewSessions/BrewSessionDetailQueriesTests.cs`
- `server/tests/BrewBotApp.Infrastructure.Tests/BrewSessionDetailProjectionTests.cs`
- `server/tests/BrewBotApp.Get.IntegrationTests/Queries/BrewSessionDetailReadTests.cs`
- `artifacts/reusable/get-test-scenarios.json`
- `docs/agent-tools/README.md`
- `docs/agent-tools/sessions/detail.md`
- `docs/superpowers/reports/2026-12-01-brew-session-detail-antigravity.md`

The plan is Codex-owned. Preserve existing local edits and untracked files. The assignment excludes DI changes, fixture data and profile changes, database settings and maintenance, schema, mappings, migrations, mutation suites, commits, merge, push and publication. Keep raw evidence in ignored `.artifacts/` and redact credentials. Use Context7 first for library/tool documentation questions and verify examples against pinned versions. If a required change falls outside the listed paths, report it to Codex for review.
