# Recipe list and detailed page implementation plan

> **For agentic workers:** execute inline as the selected Antigravity implementer, following
> the repository's single-writer file protocol. Do not delegate, launch agent CLI/API, commit,
> push or publish. Repository/user routing overrides skill defaults about subagents/worktrees.

**Goal:** Deliver both owner recipe GET scenarios, synthetic fixture source, future tool cards
and reviewable test evidence without modifying any database or local GET settings in this task.

**Architecture:** Application owns IRecipeQueries/IRecipeRepository and DTOs. Infrastructure
projects existing recipe storage through actor-scoped SELECTs and scoped constructor DI.
Candidate versions, plans, sessions and calculators remain outside the read model.

**Tech Stack:** SDK 10.0.401, net10.0, EF Core 10.0.12, Npgsql/provider 10.0.3, xUnit 2.9.3.

**Spec:** docs/superpowers/specs/2026-10-12-recipe-read-queries-design.md (read in full).

## Assignment identity and constraints

- Task ID APP-REC-01; correction round 0 of maximum 3.
- Root D:\Projects\brewbotappfromscratch; exact branch feat/application; no linked worktree.
- Expected baseline 49a7ca7b0d1588608ed648481447395984b954ea.
- Working-session ID 6f0bc850-d30c-4488-947d-eec7f009758e, executor antigravity/file.
- Check AGENTS.md, GEMINI.md, docs/agent-collaboration.md and docs/agent-file-protocol.md.
  Claim exact READY under writer.lock before any source edits. Honor STOP before writes/gates.
- Preserve the pre-existing dirty AGENTS.md and untracked infrastructure review. Never checkout,
  restore, reset, clean or stage them. Record their baseline hash/diff privately under this task's
  ignored evidence before formatters; verify they are unchanged before handoff.
- No production EF models/configurations/migrations, dependency pins, legacy data, old project,
  canonical search behavior, auth/API, runtime tools, stock logic or calculation changes.
- NO database provisioning/refresh/write/cleanup; NO admin connection or credentials. Preserve
  .env.get-tests.local and every existing database/role/registry entry. This task prepares fixture
  SOURCE only. Pending PostgreSQL verification is an expected boundary, never a passing gate.
- Codex alone reviews source after commands/writes stop and owns acceptance/commits. No source
  inspection by Codex while RUNNING. Full report path is fixed below.

## File allowlist and responsibilities

Create these files under server/src/BrewBotApp.Application/Recipes/:

- Queries/IRecipeQueries.cs, Queries/RecipeQueries.cs: public read methods and access/validation.
- IRecipeRepository.cs: typed owner-scoped persistence interface defined by the spec.
- Models/Queries/RecipeListQuery.cs, Models/Queries/RecipeVersionQuery.cs: inputs.
- Models/Results/RecipePage.cs, RecipeSummary.cs, RecipeMetadata.cs, RecipeDetails.cs,
  RecipeVersionSummary.cs, RecipeTargets.cs, RecipeBeerStyle.cs, RecipeSource.cs,
  RecipeIngredient.cs, RecipeStep.cs (all in Models/Results): one DTO per file.
- README.md: behavior, pointers to spec and tools; explicitly no history-list method.

Create server/src/BrewBotApp.Infrastructure/Repositories/RecipeRepository.cs.
Modify server/src/BrewBotApp.Application/Common/Identity/ApplicationPermission.cs (RecipesRead)
and server/src/BrewBotApp.Infrastructure/DependencyInjection.cs (scoped registrations).

Create server/tests/BrewBotApp.Application.Tests/Recipes/RecipeQueriesTests.cs and
Recipes/RecipeQueryTestDoubles.cs. Create
server/tests/BrewBotApp.Infrastructure.Tests/RecipeQueriesRegistrationTests.cs and
Postgres/RecipeReadFixtureTests.cs. Existing pure manifest/Unified tests may be adjusted only for
legitimate new fixture counts/content; preserve their exact dictionary/provenance assertions.

Create server/tests/BrewBotApp.Get.IntegrationTests/Queries/RecipeListReadTests.cs and
Queries/RecipeDetailReadTests.cs. Modify PersistentGetFixture.cs and TestActor.cs only to support
RecipesRead and scoped recipe repository/query resolution, following existing QuerySession.

Fixture source scope in server/tests/BrewBotApp.TestSupport/:
- Create Fixtures/Reads/RecipeReadFixtureData.cs for synthetic recipe graphs and deterministic
  source/live encoding of recipe, recipe_version, recipe_ingredient, recipe_step and beer_style.
- Modify Fixtures/Reads/ReadFixtureData.cs: delegate recipe graph construction/encoding/live
  reads to that class, seed children/styles explicitly, preserve old non-recipe fixtures.
- Modify Fixtures/Reads/ReadFixtureIds.cs with deterministic, noncolliding synthetic UUIDs.
- Modify Fixtures/Reads/read-fixtures.manifest.json after final fixture-source formatting.
- Modify Postgres/Reads/ReadDatabaseManifest.cs only to include RecipeReadFixtureData.cs in source
  hashing; keep fail-closed validation and schema/migration checks.
- If needed, Program.cs may gain a PURE write-get-manifest command: read catalog.json, call
  ReadFixtureData.BuildExpectedManifest, write only the designated manifest, open zero DB/network
  connections and never load environment credentials. Report exact invocation. No new dependency.
  This is allowed only if existing pure generation cannot already be invoked without provisioning.

Modify artifacts/reusable/get-test-scenarios.json (two new traits, exact actual method names) and
artifacts/reusable/README.md (new scenarios, fixture table set, explicit pending refresh).
Create docs/agent-tools/recipes/list-details.md; modify docs/agent-tools/README.md.
Update this plan's checkboxes/evidence and the assigned report only. Transport bookkeeping is
additionally allowed. Unneeded task-owned evidence belongs only in .artifacts/recipe-read-01/.

No other path is allowed. If an essential change needs another path, report the blocker rather
than expanding scope or weakening checks.

## Task 1: Establish Application behavior with pure tests

Interfaces produced are the exact public spec signatures. IRecipeRepository has the same method
names and QueryResult return types, adding Guid ownerId before the normalized query.

- [ ] Add meaningful failing tests for both methods: empty actor, denied RecipesRead, null query,
  list offset/limit/text constraints, empty recipe/version IDs, cancellation, trimmed/blank text,
  unchanged detail selector, trusted owner forwarded, and repository success/failure forwarding.
  The fake captures call count/owner/query/cancellation token and returns configured results.
  Example assertion shape (adapt only variable setup):

  ```csharp
  var result = await queries.ListRecipesAsync(new RecipeListQuery("  pils  "));
  Assert.True(result.IsSuccess);
  Assert.Equal(actor.UserId, repository.OwnerId);
  Assert.Equal("pils", repository.ListQuery!.Text);
  Assert.Equal(1, repository.CallCount);
  ```

- [ ] Run the targeted new Application tests to establish an actual red compile/behavior result.
  Do not perform integration execution during this red stage.
- [ ] Implement DTOs, typed interfaces, RecipeQueries and RecipesRead. Preserve permissions enum
  values already present. Reuse QueryResult and IngredientIdentity; no owner ID in public inputs.
  Every private dependency field follows repository style and receives constructor injection.
- [ ] Run the targeted pure tests and record actual results.

## Task 2: Implement bounded owner-scoped projections and DI

- [ ] Implement list eligibility/search and separate count + bounded page projection. Escape !,
  %, _ (in this order) for an explicit ! SQL escape:

  ```csharp
  var pattern = "%" + text.Replace("!", "!!").Replace("%", "!%").Replace("_", "!_") + "%";
  // Within an EF-translated predicate, with a bound pattern:
  // EF.Functions.ILike(row.Name, pattern, "!")
  ```

  Backslash is literal under the explicit ! escape. Do not concatenate SQL. Validate current
  owner/recipe/AcceptedAt in a private projected row before constructing nonnull successful DTOs.
  Null/invalid current version in a selected page returns InvalidData, not silent exclusion.
- [ ] Implement detail with the spec's owner/archive/saved/current checks and accepted explicit
  selector. Prefer four bounded projections (root/current, selected version/style/source,
  ingredients, steps). Guard every query by owner/context. Child rows are immutable and use the
  resolved version ID even if the root's current pointer changes during the read.
- [ ] Project only named properties, retain canonical identity vs DeclaredIngredientKind and
  original ingredient snapshots, and preserve nulls/decimal precision/hierarchy. No entity graph
  materialization, raw JSON, lazy loading or per-ingredient calls.
- [ ] Register both scoped interfaces. Add a pure registration test using existing project
  patterns; resolution must share the scoped DbContext/UoW and trusted actor, no nested provider.

## Task 3: Prepare deterministic fixture source without DB changes

- [ ] Add fixed IDs/times and source rows covering the spec's scenarios. Preserve OwnerA/OwnerB
  recipe/version IDs already referenced by plans. Set their AcceptedAt, add an older accepted
  version and newer unaccepted candidate. Make CurrentVersionId demonstrably different from the
  maximum revision. Add archived/proposed/valid tied-time recipes, full/unknown targets,
  literal punctuation names, notes/source data, mapped/unmapped/mismatched-kind ingredients,
  inactive canonical reference and nested steps with tied sibling positions.
- [ ] Add a separate Saved root with an unaccepted current version, distinguishable by search
  text; GET tests must prove InvalidData without corrupting ordinary success-list expectations.
- [ ] Keep full-target and unknown-target accepted versions independent from current inventory
  amounts/properties. Null alpha acid remains null even if stock has it. At least one source
  volume basis is Packaged, so no default IntoFermenter can pass incorrectly.
- [ ] Seed recipe/style/children only in the explicit provisioning path, respecting FK insert
  order and immutable guards. Generalize current-version linking for all saved fixture roots;
  keep proposed roots proposed. Do not execute this seeding path in this task.
- [ ] Implement pure expected and SELECT-only live encoders with the same exact column ordering
  and null/value treatment for EVERY exposed field in the five recipe-related tables. Include
  accepted/source/notes/archive/targets/property/hierarchy fields formerly absent from hashing.
  Existing non-recipe table hashes must remain identical. Unified rows/aliases/provenance stay
  exact; dictionary table gains no fabricated hierarchy or substitutions.
- [ ] Add pure tests for deterministic expected manifests, preservation of existing non-recipe
  hashes, fixture cross-references, accepted-vs-candidate/current semantics and required nulls.
  Extend source hashing with the new source file. The manifest's migration/schema stay unchanged.
- [ ] Regenerate the expected manifest AFTER source formatting using a pure command. Do not use
  -Refresh or a provisioning command as a manifest generator. Record exact invocation.

## Task 4: Add real GET checks and future tool descriptions

- [ ] Add recipes.list trait tests: owner isolation (including foreign Public root), Saved/proposed
  and archive filters, literal substring/case/wildcard/escape/SQL-like text, stable ties, page
  beyond-end and totals, selected-current invariants, invalid-current data. Reset the command
  recorder after setup; assert count+page SQL bound independent of rows, empty tracking, no writes.
- [ ] Add recipes.detail trait tests: current vs older explicit accepted selection; latest candidate
  never selected; foreign/wrong-recipe/unaccepted/missing IDs all NotFound; archive/proposed
  behavior; invalid current; complete ingredient properties/identity/source/notes/targets/nulls;
  hierarchy, relative timing and ordering; canonical labels distinct from original snapshots;
  recipe targets unaffected by the different existing BrewPlan/stock facts. Assert <=4 SELECTs,
  no tracked rows and zero writes. Each test must assert exact expected IDs/values, not merely
  nonempty results. Tests never seed, migrate, write or use the old disposable fixtures.
- [ ] Register exact method FQNs in the scenario catalog and run the pure selection guard.
- [ ] Document recipe_list and recipe_get_version with all spec defaults, error semantics,
  permission, pagination, selected/current behavior, fields/units/nulls and examples. Link actual
  source interfaces/DTOs. Mark both tools as documented future adapters, not runtime implemented.

## Task 5: Final source gates and stopped handoff

- [ ] Snapshot actual available Environment.ProcessorCount and elapsed stage times; unique logs
  and TRX under .artifacts/recipe-read-01/<run-id>/. Preserve evidence until Codex review.
- [ ] Run formatting in the required order:

  ```powershell
  dotnet tool restore
  dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore
  dotnet csharpier format .
  powershell -NoProfile -File scripts/check-code-style.ps1
  ```

  Verify unrelated dirty documents stayed byte-identical to the pre-task baseline. If a formatter
  changes them, restore only its demonstrated task-introduced changes using the preserved baseline;
  never use git checkout/restore against the user's original changes. Report exact handling.
- [ ] After fixture-source formatting, regenerate its manifest purely, then make the final source
  build ONCE: `dotnet build server/BrewBotApp.slnx -c Release -m`. Record warnings/errors/time.
  If a new source defect requires edits, explain why another final build is necessary.
- [ ] Run these independent projects concurrently with the same Release/net10.0 binaries:

  ```powershell
  dotnet test server/tests/BrewBotApp.Application.Tests/BrewBotApp.Application.Tests.csproj -c Release --framework net10.0 --no-build --no-restore --filter 'FullyQualifiedName~Recipes.RecipeQueriesTests' --logger 'trx;LogFileName=recipes-application.trx' --results-directory '<task-evidence>/application' -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0
  dotnet test server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj -c Release --framework net10.0 --no-build --no-restore --filter 'FullyQualifiedName~RecipeQueriesRegistrationTests|FullyQualifiedName~RecipeReadFixtureTests|FullyQualifiedName~ReadDatabaseManifestTests|FullyQualifiedName~UnifiedReadFixtureTests' --logger 'trx;LogFileName=recipes-infrastructure.trx' --results-directory '<task-evidence>/infrastructure' -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0
  ```

- [ ] Run `powershell -NoProfile -File artifacts/reusable/check-get-test-selection.ps1` and
  `git diff --check`. Inspect actual TRX; no checkboxes substitute for results.
- [ ] Attempt ONLY new GET scenarios once (read-only), after final build:

  ```powershell
  powershell -NoProfile -File artifacts/reusable/verify-get-queries.ps1 -Scenarios 'recipes.list,recipes.detail' -ReadEnvFile .env.get-tests.local -Configuration Release -NoBuild
  ```

  Expected pending: existing generation's fixture/ACL preflight is stale for new source. Record
  failure truthfully and stop repeated attempts; do not weaken preflight or refresh. No automatic
  mutating/round-trip suites. Full acceptance is intentionally pending separate explicit refresh.
- [ ] Remove only unneeded verified task-owned temp artifacts. Preserve logs/TRX needed for
  acceptance, previous task artifacts, all Ready stores/roles/settings, exact source and reports.
  Record retained paths/reasons and failures; do not retry policy-rejected cleanup another way.
- [ ] Write docs/superpowers/reports/2026-10-12-recipe-read-queries-antigravity.md: assignment ID,
  exact changed files, commands/exit codes/results/CPU/concurrency/timings, DTO decisions, Context7
  lookup or coverage limitations, pending GET refresh, cleanup and stopped commands/writes.
- [ ] Stop all task commands and writes. Publish RESULT with outcome=incomplete while real GET
  acceptance is pending, commands_stopped=true and exact report path. Follow scripted wait using
  this working-session ID and the exact published RESULT sequence; repeat after TIMEOUT.

## Codex acceptance and later refresh boundary

Codex claims RESULT under the protocol, then independently reviews the diff, contract/tool parity,
fixture manifest completeness, command evidence and pure gates. No commit until actual PostgreSQL
gates pass. If implementation source needs correction, assign one bounded correction to the same
executor (max three). Only after a concrete reviewed fixture result, obtain explicit user approval
for the separate new-generation operation, preserving every existing Ready database.

After that separate refresh, select recipes.list, recipes.detail and the five existing GET traits
because expanded source/live preflight affects all readers. No schema change means mutating suites
remain excluded. Record actual server/database/reader identity (redacted), tests and cleanup. Codex
then makes a focused Conventional Commit of only reviewed files and records its hash before DONE
or another handoff. Do not merge main until user's final feature acceptance; never push here.
