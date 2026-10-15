# APP-PLAN-GET-01 — owner BrewPlan list and revision detail

This is the next authorized bounded client read slice after accepted equipment and separately
approved in-place fixture maintenance (`868b6b4`). It finalizes the October13 proposal and the
user's answers: current or explicitly selected older revision; detail-only session link;
equipment and water remain separate APP-PLAN-GET-02. Automatic continuation was explicitly
requested and documented in `d11f92f`; it does not authorize unrelated roadmap implementation.

**Authority:** AGENTS.md, collaboration policy, original requirements35–39, fresh-start and
reuse-UI decisions, UI read models, basic read access decision, accepted BrewPlan/revision/child
models and configurations, original October13 next-step plan, accepted fixture/profile/batch
plans. The UI/model correction supersedes the original suggested Ready status. Five closed
statuses: Draft, Planned, Started, Cancelled, Completed. No schema or dependency changes.

## Final contracts

The exact one-record-per-file contracts are in Application/BrewPlans/Models/Queries and Results.
Treat these Codex-authored contracts as frozen at handoff. `BrewPlanPage` has Query first, then
Items, TotalRows, HasMore, following existing conventions. All other exact fields are named
in these records rather than abbreviated here. Metadata includes nullable CurrentCalculationId
as a stored reference only, without calculation results. Ingredient/step SourceRecipeVersionId
is included explicitly to preserve their saved provenance. No UserId input on client queries.

`IBrewPlanQueries.ListPlansAsync(BrewPlanListQuery,ct)` and `GetPlanAsync(BrewPlanDetailsQuery,ct)`
return QueryResult of Page/Details. Repository methods add explicit trusted ownerId as their
first parameter. Service composes existing IQueryAccessService/IQueryRequestValidator.
Register scoped services/repository in the existing Infrastructure composition root and use
one injected IUnitOfWork. No nested providers, base queries/handlers, read grants or feature flags.

- Cancellation then authentication precede validation. Missing/empty trusted actor returns
  AuthenticationRequired; null query returns InvalidRequest("query"). List validates Offset,
  Limit, Text, Statuses in that order. Detail validates BrewPlanId then optional RevisionId.
- Offset>=0; Limit1..200, default50. Text trim, blank=>null, max200 after trim. Literal
  case-insensitive substring of root Name only; `%`, `_`, `!`, `\` are ordinary characters.
- Statuses null/empty means no filter. At most5 input elements before deduplication; every
  entry nonnull/nonblank and in the closed set, trimmed and canonicalized ordinal-ignore-case.
  Detached snapshot, dedup preserving first occurrence. OR within statuses, AND across filters.
- List root owner/archive predicates before count/page; UpdatedAt DESC then PlanId ASC;
  TotalRows before page, HasMore uses long arithmetic; empty and beyond-end succeed.
  List always includes exact current revision summary; it has no session link, Notes or
  ConcurrencyVersion. No revision-number maximum fallback.
- Detail includes root metadata, current or explicitly selected same-owner/same-plan revision,
  ID-based IsCurrent/IsFrozen, saved targets/style identity, selected ingredients and flat steps
  sorted Position then ID, and optional root-related SessionReference. Archived session link
  remains present even when IncludeArchived=false and when viewing another older revision.
  Link carries exact session PlanRevisionId and status; do not infer existence from plan status.
- IncludeArchived controls root visibility only. Source recipe/package archives do not hide
  snapshots. Name/NameSnapshot/SourceRecipeName and root/revision source IDs remain distinct.
  Never impose root.SourceRecipeVersionId==selectedRevision.SourceRecipeVersionId; no such
  historical invariant is specified. Child source ID agrees with its selected revision FK.
- Preserve DateOnly, instant, precision and saved timezone separately; no conversion to midnight,
  scheduling/status recomputation or defaults for unknown targets/properties. Effective canonical
  ingredient kind comes from canonical identity when mapped; DeclaredIngredientKind preserves
  the saved line value even when different. Unmapped kind stays nullable as saved.
- Missing/foreign/hidden-archive root and missing/foreign/wrong-plan explicit revision all return
  exactly NotFound with no field. Cancellation propagates. No PermissionDenied for basic reads.

## Corrupt-context guard and SQL shape

Pure `Infrastructure/Repositories/BrewPlanReadGuard.ValidateRoot(ownerId,planId,currentRevisionId,
frozenRevisionId,frozenAt,actualRevisionId,actualRevisionOwnerId,actualRevisionPlanId,
actualRevisionNumber)` returns InvalidData("CurrentRevisionId") for absent, mismatched or invalid
current revision; then InvalidData("FrozenRevisionId") for incoherent freeze pair or a frozen
pointer unequal to current. Returns null for valid context. Invoke for list rows and detail root,
including explicit-old requests. Frozen root/current agree by schema; selected old can differ.

Selected revision corruption => InvalidData("RevisionId"); inconsistent selected ingredient
or step context/source/links => InvalidData("Ingredients") or ("Steps"); inconsistent related
session owner/plan/frozen anchor => InvalidData("SessionReference"). Foreign rows must never be
fetched to diagnose them: apply owner/plan/revision predicates in SQL; distinguish absence from
internal projected inconsistencies without leaking other-user IDs. Do not corrupt live fixtures.

List <=2 SELECT, detail <=4 SELECT including session link. Use explicit scalar/DTO projections
before materialization and no tracking, no lazy loading or N+1, no full entity materialization
inside anonymous wrappers. Root/current/session can share a projection. Validate child link
membership within the selected projected result; do not perform per-row queries. Do not load
equipment, water, reservations, calculations or actual session contents.

## Ownership, allowlist and implementation handoff

Codex owns DTOs/interfaces, meaningful RED tests, DI scaffold, this plan and exchange. Scaffolds
return explicit InvalidData("NotImplemented") rather than implement behavior. They remain
uncommitted until the real behavior and acceptance pass. Minimal DI/fixture plumbing only makes
tests execute actual services/repositories; missing registration is not counted as RED.

Luna High may implement ONLY:

- `server/src/BrewBotApp.Application/BrewPlans/Queries/BrewPlanQueries.cs`.
- `server/src/BrewBotApp.Infrastructure/Repositories/BrewPlanRepository.cs` and `BrewPlanReadGuard.cs`.
- Existing `server/src/BrewBotApp.Infrastructure/DependencyInjection.cs` for this slice only.
- New additional tests `server/tests/BrewBotApp.Application.Tests/BrewPlans/BrewPlanAdditionalTests.cs`
  and `server/tests/BrewBotApp.Infrastructure.Tests/BrewPlanAdditionalTests.cs` if useful.
- New `docs/agent-tools/plans/list.md` and `detail.md`, plus links in docs/agent-tools/README.md.
  Each future card names exact inputs/outputs/errors/permissions/units/nulls/paging/read behavior;
  no runtime adapter claim. Preserve source provenance and session link semantics in both cards.
- Its stopped report `docs/superpowers/reports/2026-10-15-brew-plan-queries-luna.md`.

All other contract/test files are frozen after Codex RED. No edits to user AGENTS.md,
infrastructure-review or external knowledge; fixture source/manifests, settings/DB/maintenance,
schema/migrations/dependencies, existing tests and other query behavior. Implementer neither
commits nor spawns reviewers. One task at a time, max3 correction rounds per AGENTS.md.

## Tests and gates

Codex service tests derive validation/normalization/auth/cancellation/propagation behavior from
the contracts. Pure root-guard tests protect invalid current/frozen context without SQL.
Real GET tests use fixed accepted candidate IDs and independent constant expectations:
ownerA default7 IDs P6,P5,P4,P3,P1,P2,baselineA; archive8 withP7 first; ownerB2 P8,baselineB.
P1/P2 tie at09:20 UTC; paging offset4limit1=>P1, offset5limit2=>P2+baselineA.
P2 currentR3 ingredientsI3/I4 steps3/4; explicitoldR2 I1/I2 steps1/2. P3 currentR5 frozen;
oldR4 changes snapshot but same session anchoredR5. Cover exact targets/properties, kind mismatch,
unknown and zero values, schedule types, source names, flat hierarchy, archive and foreign selectors,
literal search/status combinations, overflow offset, no SQL invalid/auth and owner guard.
Test helpers use scoped interfaces from existing DI and inspect SELECT budget/zero mutations/
empty change tracker; query SQL must exclude out-of-scope tables and large entity columns.
DI tests protect scoped host-actor composition without connecting to a database.

Record actual executable RED before assignment; compile/setup failures and zero discovery do
not count. Minimal scaffolds may cause some guard/control tests to pass; record real counts.

Required final sequence: dotnet tool restore; dotnet format style server/BrewBotApp.slnx
--diagnostics IDE0011 IDE0009 IDE1006 --no-restore; dotnet csharpier format .;
scripts/check-code-style.ps1; dotnet build server/BrewBotApp.slnx -c Release --no-restore -m.
Then independent projects concurrently with --no-build --no-restore --framework net10.0,
`-- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`: full Application tests,
Infrastructure filter FullyQualifiedName~BrewPlanReadGuardTests|FullyQualifiedName~BrewPlanQueriesRegistrationTests,
GET only GetScenario=plans.list|GetScenario=plans.detail. Explicit published ignored settings;
persistent reader only, SELECT preflight, no admin/seed/migration/fallback. Update scenario catalog
through Codex before handoff so selected tests are registered. No mutating/round-trip suites.

After stopped RESULT, Codex independently reviews original requirements/diff and tests, performs
gates and requested scoped code review, cleans only owned resources (record denied cleanup rather
than bypassing it), commits exact reviewed files and records hash before auto-starting the next
authorized step. Main merge still requires user's final feature acceptance; no push.

Context7: resolved EF Core then queried `/dotnet/entityframework.docs`; EF10 LeftJoin and scalar
projection/no-tracking guidance confirmed. Corpus main is not patch-specific; compile and actual
Npgsql GET execution must check repository-pinned EF10.0.12 / Npgsql10.0.3 behavior. No Cosmos
CoalesceUndefined example applies to this PostgreSQL query.
