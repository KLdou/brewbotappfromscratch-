# Brew measurement queries implementation plan

**Task** — `APP-MEASURE-GET-01` on `feat/application` in `D:\Projects\brewbotappfromscratch`. Antigravity implements the slice and authors the behavioral tests. Codex independently reviews the implementation, runs verification and commits accepted changes.

**Goal** — list effective observations for one owned brew session and drill into one effective observation with its revision history, saved corrections and explicit selection records.

[Requirements](../../requirements/ai_first_homebrewing_architecture_spec.md) · [Fresh start](../../decisions/2026-10-07-fresh-start.md) · [Product clarifications](../../decisions/2026-10-07-product-clarifications.md) · [Viewer read model](../../architecture/2026-10-07-ui-read-models.md) · [Viewer decision](../../decisions/2026-10-07-reuse-existing-ui.md) · [Basic read access](../../decisions/2026-10-13-basic-read-access.md) · [Schema](../../architecture/schema/modules/06-brewing.md#brew_measurement) · [Targeted GET policy](../../decisions/2026-10-11-targeted-integration-tests.md)

## Contract

Use the exact request DTOs, method signatures, response fields, validation precedence, units and nullable values in the [discovery report](../reports/2026-12-02-brew-measurement-query-discovery-antigravity.md) under headings “Interfaces & Signatures”, “Request DTOs”, “Typed Response DTOs, Field Sources, Units, and Nullability”, and “Date Bounds, Sorting, Null Ordering, and Time Field Semantics”. The following decisions resolve draft alternatives and govern the implementation.

- The trusted actor comes from `IQueryAccessService`. Apply cancellation, authentication, null query and empty session ID checks in order. Detail then validates `MeasurementId`. List validates pagination, `Kind`, `Stage`, then the date range in that order. Trim and match optional kind/stage tokens ordinally without case, canonicalize matching values and treat whitespace as absent. Reversed bounds return `InvalidRequest` on `ObservedThrough`. Use inclusive saved `ObservedOn` bounds. Sort by observation date descending, then known UTC instant descending with nulls last, then measurement ID ascending. Recording audit times remain separate. Return normalized request, exact total and `HasMore`, including empty/beyond-end pages.
- Hide archived sessions by default for both methods and allow the owner to opt in with `IncludeArchived`. Cancelled sessions remain visible. The source plan and current equipment lifecycle do not affect visibility. Foreign, missing and hidden roots or a missing/wrong-session measurement return `NotFound` without a field. A null current pointer supplies no effective reading. A void current revision removes the measurement from the list and returns `NotFound` by ID. Detail of an effective measurement includes all its saved revisions in revision-number then ID order, each with its own corrections. `CurrentRevision` resolves the exact saved pointer. An unavailable non-null pointer in its owner/session/measurement context returns `InvalidData` on `CurrentRevisionId` without partial results, before void filtering.
- Return corrections for the list row's exact current revision, and for each detail revision. Preserve all saved formulas and versions, unavailable states and exact source revision ID/Brix without recalculation. Sort corrections by `CreatedAt`, `FormulaKey`, `FormulaVersion`, then ID, ascending, using ordinal string order. Preserve explicit OG, FG and volume selections. Order roles ordinally and return empty collections for absent selections/corrections. Read calibration, notes, time and method from revision snapshots. A later or archived device has no bearing on these facts. The schema enforces correction and selection invariants. Do not add redundant joins to validate foreign keys or revalidate every database check. Use `InvalidData` on `Revisions` if the assembled detail lacks the exact current revision.

## Persistence and acceptance

- Reuse the scoped `IUnitOfWork` and the request's context, application validator and actor boundary. Register the query and repository at their usual composition roots. Reuse `PersistentGetFixture` for the real reader with a scoped repository. Check cancellation, empty owner and null query at the repository boundary before SQL. Apply owner and session predicates at each boundary, matching the current revision on owner, session, measurement and revision. Use explicit scalar projections and no tracking. The read path uses only session, measurement, revision, correction and selection tables.
- In the list gate, project scoped session visibility and whether any non-null current pointer lacks its exact revision, using a SQL existence check before count and paging. Unset headers are allowed. A visible session with a broken pointer returns `InvalidData` on `CurrentRevisionId` across filters and offsets. Count and page valid current rows only, before batching corrections/selections by page IDs. Limit a normal list to five SELECTs (one session/integrity gate, count, page and two child reads), and an empty/beyond-end page to two. Scope detail root, header and current revision together. Use one SELECT for hidden, unset, void or invalid detail roots, at most four for visible detail (root, revisions, corrections and selections). A rejected request before the repository issues zero SQL. Check the query budget and boundaries with the existing recorder. Avoid a child query per row and skip child reads when there are no IDs.
- [Fixture facts](2026-12-01-brew-measurement-fixtures.md) and [rollout proof](../reports/2026-12-01-brew-measurement-maintenance-execution-codex.md) define the persisted test data. Cover the discovery report's independent matrix for S2 order `[M3, M2, M4, M5, M1, M6]`, kind/stage normalization, date bounds and paging totals. Verify M1's historical C4 appears only with R1 in detail. Verify M2 carries C1, C2 and C3 with all saved values and FG even though M3 is newer. Verify snapshot device/calibration data and nullable fields, empty S1/S3, archived S4 opt-in, cancelled S5 on an archived plan with `0 C` and its saved step, and both M7 and M8 returning `NotFound` on detail. Cover missing, wrong-actor and wrong-session targets, field-specific input/authentication failures, cancellation, no writes/tracking, exact actor forwarding and production DI. Add disconnected coverage of invalid exact-revision pointer handling and unresolved current detail assembly. Keep the persistent database contents fixed and document any matrix case absent from the fixture.
- Write compiling tests and minimal stubs first. Record real behavioral RED from the Application, Infrastructure and targeted PostgreSQL GET tests before the implementation, then record GREEN and control outcomes. Record the actual test counts and errors observed. Register new test methods in the GET catalog. Add linked future tool cards `brew_measurement_list` and `brew_measurement_get`, including exact contract, errors, permissions, paging, ordering, units and history/void semantics.

## Verification commands

Use SDK `10.0.401` and existing pinned packages. Use Context7 first for library questions, then official primary documents if needed. Use the existing reader settings and SELECT-only preflight. Keep configuration, database, schema and fixture content fixed. Mutating and round-trip suites are outside this read task.

```powershell
dotnet tool restore
dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore
dotnet csharpier format server
powershell -NoProfile -NonInteractive -File scripts/check-code-style.ps1
dotnet build server/BrewBotApp.slnx -c Release -m

# Run these two independent pure test projects concurrently after the build.
dotnet test server/tests/BrewBotApp.Application.Tests/BrewBotApp.Application.Tests.csproj -c Release -f net10.0 --no-build --no-restore --filter 'FullyQualifiedName~BrewMeasurementQueriesTests' -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0
dotnet test server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj -c Release -f net10.0 --no-build --no-restore --filter 'FullyQualifiedName~BrewMeasurementProjectionTests|FullyQualifiedName~BrewMeasurementRegistrationTests' -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0

powershell -NoProfile -NonInteractive -File artifacts/reusable/verify-get-queries.ps1 -Scenarios 'measurements.list,measurements.detail' -ReadEnvFile .env.get-tests.local -Configuration Release -NoBuild
git diff --check
```

If the root style check finds pre-existing formatting in the independent `Calculators/` folder, record the actual output and verify `dotnet csharpier check server` and `dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --verify-no-changes --no-restore`. Fix task-owned findings and preserve unrelated files. Record exact commands, outcomes, processor count, concurrency, timings, test counts, retained evidence and cleanup.

## Write scope

Add only these declared files in the new `server/src/BrewBotApp.Application/BrewMeasurements/` module.

- `IBrewMeasurementRepository.cs`, `Queries/IBrewMeasurementQueries.cs`, `Queries/BrewMeasurementQueries.cs`.
- `Models/Queries/BrewMeasurementListQuery.cs`, `Models/Queries/BrewMeasurementDetailsQuery.cs`.
- `Models/Results/BrewMeasurementPage.cs`, `Models/Results/BrewMeasurementSummary.cs`, `Models/Results/BrewMeasurementDetails.cs`, `Models/Results/BrewMeasurementRevision.cs`, `Models/Results/BrewMeasurementCorrection.cs`, `Models/Results/BrewMeasurementSelection.cs`.

Also add or modify the following files as indicated.

- Add `server/src/BrewBotApp.Infrastructure/Repositories/BrewMeasurementRepository.cs` and `server/src/BrewBotApp.Infrastructure/Repositories/BrewMeasurementProjection.cs`. Modify `server/src/BrewBotApp.Infrastructure/DependencyInjection.cs` only for the new registrations.
- Add `server/tests/BrewBotApp.Application.Tests/BrewMeasurements/BrewMeasurementQueriesTests.cs`, `server/tests/BrewBotApp.Infrastructure.Tests/BrewMeasurementProjectionTests.cs` and `server/tests/BrewBotApp.Infrastructure.Tests/BrewMeasurementRegistrationTests.cs`.
- Add `server/tests/BrewBotApp.Get.IntegrationTests/Queries/BrewMeasurementListReadTests.cs` and `server/tests/BrewBotApp.Get.IntegrationTests/Queries/BrewMeasurementDetailReadTests.cs`. Modify `server/tests/BrewBotApp.Get.IntegrationTests/PersistentGetFixture.cs` only to register the new repository. Add the two scenarios to `artifacts/reusable/get-test-scenarios.json`.
- Add `docs/agent-tools/measurements/list.md` and `docs/agent-tools/measurements/detail.md`. Link both in `docs/agent-tools/README.md`.
- Write `docs/superpowers/reports/2026-12-02-brew-measurement-queries-antigravity.md`. Keep temporary evidence in `.artifacts/brew-measurement-queries-antigravity/`.

Preserve existing unrelated work including the agent policy edits and standalone projects. The assignment covers Application reads, repository projections, verification and tool descriptions. It excludes measurement writes, calculator changes, DB provisioning, schema/fixture changes and runtime API/AI adapters. Report scope changes to Codex. Stop task writes and commands before publishing `RESULT` and use scripted wait for the next `READY`. Codex owns staging, commit and the next authorized assignment.
