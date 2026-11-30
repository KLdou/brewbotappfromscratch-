# Brew session list implementation plan

**Goal** — deliver `ListSessionsAsync`, the first slice of `APP-BREW-GET-01`, using the five existing sessions in the persistent GET fixtures.

**Architecture** — a scoped Application query checks trusted access and normalizes the request. A scoped repository uses the existing unit of work to project owned `brew_session` rows with no tracking. The list has a two-SELECT ceiling.

**Baseline** — `bdad89a68b36b38d36c2f7bec884c3a9d35c5987` on `feat/application` in the primary checkout. .NET SDK 10.0.401. Antigravity implements through the file protocol. Codex prepares tests, reviews and commits.

[Roadmap](2026-10-13-next-query-scenarios.md#4-фактические-варки) · [Product requirements](../../requirements/ai_first_homebrewing_architecture_spec.md#37-brewsession) · [Viewer contract](../../architecture/2026-10-07-ui-read-models.md) · [Schema](../../architecture/schema/modules/06-brewing.md#brew_session) · [Basic read access](../../decisions/2026-10-13-basic-read-access.md) · [GET policy](../../decisions/2026-10-11-targeted-integration-tests.md)

## Contract

- `IBrewSessionQueries.ListSessionsAsync(BrewSessionListQuery, CancellationToken)` returns `Task<QueryResult<BrewSessionPage>>`. Request fields are `Guid? BrewPlanId = null`, `IReadOnlyList<string>? Statuses = null`, `bool IncludeArchived = false`, `int Offset = 0` and `int Limit = 50`. The caller has no actor field.
- Check cancellation, trusted authentication, null `query`, explicitly empty `BrewPlanId`, pagination through `IQueryRequestValidator`, then `Statuses`. Invalid request fields are `query`, `BrewPlanId`, `Offset`, `Limit` and `Statuses`. Allow up to five raw statuses. Trim and match ordinally ignoring case to `Brewing`, `Fermenting`, `Packaging`, `Completed`, `Cancelled`. Preserve first-appearance order of unique canonical values in a detached array. Null or empty inputs normalize to null. Null, whitespace-only and unknown elements are invalid. Forward the trusted user ID and original cancellation token with the normalized query. Propagate the repository result.
- `IBrewSessionRepository.ListSessionsAsync(Guid ownerId, BrewSessionListQuery, CancellationToken)` uses the normalized request. Guard cancellation, empty owner and null request before SQL. Compose owner, optional plan ID, session archive visibility and status membership in SQL. `IncludeArchived` refers to `brew_session.archived_at`. An otherwise visible session remains visible when its source plan is archived. A nonmatching plan filter returns a successful empty page for owned plans without sessions, missing plans and foreign plans. Statuses match any selected value.
- Order by `StartedAt DESC, BrewSessionId ASC`. Count the full filtered result, then page it. `HasMore` means rows exist beyond the current page and is false at and beyond the end, including `int.MaxValue` offsets. Return the applied normalized request, `Items`, `TotalRows` and `HasMore`.
- Each item exposes `BrewSessionId`, `BrewPlanId`, `PlanRevisionId`, nullable `Name`, `Status`, `StartedAt`, nullable `CompletedAt` and `CancelledAt`, `CreatedAt`, `UpdatedAt` and nullable `ArchivedAt`. Timestamps are saved UTC instants. `PlanRevisionId` comes from the session's FK to that plan's frozen revision. Preserve the session's own name and terminal timestamps, including nulls. The viewer can later format a display name using recipe context and date as required by §64. This list needs no additional name field or plan join.
- Project the listed scalars from `brew_session` through the scoped unit of work. Use no tracking, lazy loading, per-row SQL, other tables, full rows or writes. The future tool card `brew_session_list` records the exact contract. Runtime API and tools are outside this slice.

## Codex test preparation

- [x] Freeze `BrewSessions/Models/{Queries/BrewSessionListQuery,Results/BrewSessionSummary,Results/BrewSessionPage}.cs`, `BrewSessions/IBrewSessionRepository.cs`, `BrewSessions/Queries/IBrewSessionQueries.cs` under `server/src/BrewBotApp.Application/`, plus the scoped registrations in `server/src/BrewBotApp.Infrastructure/DependencyInjection.cs` and `server/tests/BrewBotApp.Get.IntegrationTests/PersistentGetFixture.cs`. The two implementation files initially contain only compiling RED scaffolds.
- [x] Add `server/tests/BrewBotApp.Application.Tests/BrewSessions/BrewSessionQueriesTests.cs`, `server/tests/BrewBotApp.Infrastructure.Tests/BrewSessionRegistrationTests.cs` and `server/tests/BrewBotApp.Get.IntegrationTests/Queries/BrewSessionListReadTests.cs`. Use exact independent constants `S1..S5` for plan and revision IDs, timestamps, status and archive, with PostgreSQL coverage for an archived source plan (`S5`), an archived session (`S4`), the other owner, filters, stable ordering and paging. Verify invalid/auth/cancelled paths emit no SQL and successful SQL selects only the list facts without tracking. Add `sessions.list` to `artifacts/reusable/get-test-scenarios.json`.
- [x] Run Application and PostgreSQL tests against the compiling scaffolds and verify behavioral RED. The registration check and existing `plans.list` and `plans.detail` are controls. Use `.env.get-tests.local` via the existing reader preflight. The current `brew-plan-resources-v1` manifest already covers `brew_session` and contains five verified synthetic rows. No fixture or schema changes are required for these tests. See the [RED report](../reports/2026-11-30-brew-session-list-red-codex.md).

## Antigravity write scope

- `server/src/BrewBotApp.Application/BrewSessions/Queries/BrewSessionQueries.cs`
- `server/src/BrewBotApp.Infrastructure/Repositories/BrewSessionRepository.cs`
- `docs/agent-tools/README.md` and new `docs/agent-tools/sessions/list.md`
- `docs/superpowers/reports/2026-11-30-brew-session-list-antigravity.md`

After RED, Codex supplies the exact hashes in the mailbox. Report any conflict with a frozen file. Leave other contracts, fixtures, settings and unrelated workspace changes to their owners. This assignment has no DB maintenance, schema changes, runtime adapters, commits, merge or push. The detail slice and its child fixtures are subsequent work.

## Verification and acceptance

- [ ] Run `dotnet tool restore`, `dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore`, `dotnet csharpier format .`, then `powershell -File scripts/check-code-style.ps1`. Check the diff and frozen hashes.
- [ ] Build with `dotnet build server/BrewBotApp.slnx -c Release -m`. Run the two pure test classes from their corresponding projects with `-c Release --no-build --no-restore --filter FullyQualifiedName~<class> -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`. Run the persistent `sessions.list`, `plans.list` and `plans.detail` scenarios with `powershell -File artifacts/reusable/verify-get-queries.ps1 -Scenarios 'sessions.list,plans.list,plans.detail' -EnvFile .env.get-tests.local -NoBuild`. Keep logs under ignored `.artifacts/`. Record CPU count, parallel settings, counts, elapsed times, selection and cleanup. The mutating suites are deferred under the GET policy.
- [ ] Antigravity saves its report, stops all writes and commands, publishes RESULT and enters the scripted wait. Codex reviews the projections and tested behavior, independently runs the gates, cleans step-owned evidence and records the focused commit in the mailbox.
