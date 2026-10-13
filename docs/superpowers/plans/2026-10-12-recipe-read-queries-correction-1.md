# APP-REC-01-C1: recipe read source correction

Date: 2026-10-12. Executor Antigravity/file, same working session
6f0bc850-d30c-4488-947d-eec7f009758e. Root D:\Projects\brewbotappfromscratch, feat/application,
unchanged baseline 49a7ca7b0d1588608ed648481447395984b954ea. Correction round 1 of maximum 3.

Read AGENTS.md, GEMINI.md, collaboration/file protocols, the full recipe-read design, original
plan and docs/superpowers/reports/2026-10-12-recipe-read-queries-review-1-codex.md. Claim the exact
fresh READY for APP-REC-01-C1 before edits. This plan supersedes the original final-check selection
where explicitly stated. It does not authorize any database operation, version-history listing,
schema/dependency changes, API/runtime adapter, calculator, new executor, commit/push/merge.

## Allowlist

All source/test/fixture/tool/documentation paths explicitly allowed by the original APP-REC-01
plan remain allowed for the findings below. Additionally permit:
- artifacts/reusable/verify-get-queries.ps1: only the demonstrated missing redacted-log helper and
  its failure-path behavior; no changes to scenario selection, DB boundary or privilege checks.
- artifacts/reusable/check-get-test-selection.ps1: a pure synthetic-log/error-path check if needed
  to verify that helper; zero DB connections and no real credentials.
- docs/superpowers/reports/2026-10-12-recipe-read-queries-antigravity.md: reconcile initial evidence
  and correct premature completion statements without erasing historical failed attempts.
- docs/superpowers/reports/2026-10-12-recipe-read-queries-c1-antigravity.md: full stopped C1 report.
- This correction plan's checklist/evidence. Do not edit Codex's independent review report or
  recipe design. Record implementation decisions in the allowed Recipes README/tool cards.

Keep AGENTS.md and unrelated infrastructure-review file byte-identical to recorded baselines.
Preserve previous task artifacts, initial APP-REC-01 evidence, settings/registry and all Ready DBs.
No admin credentials, provisioning, Refresh, migration, seeding, cleanup or DML/DDL on any database.
Use Context7 first for library docs; report unavailable coverage honestly and verify pinned versions.

## Required corrections

- [ ] Fix all six existing recipe step Kind values to the existing schema vocabulary; phases
  stay names/descriptions. Add pure validation against the checked-in schema catalog's actual
  Kind allowed set, plus owner+recipe-version compatibility of current pointers, parent versions,
  ingredient references and parent steps. This must detect the current invalid fixture before
  the correction; do not change CHECKs or migrations to accept invented values.
- [ ] Correct the list tests so successful queries do not select the deliberate malformed root.
  Preserve that fixture and add an explicit list InvalidData assertion. Successful cards can
  select Bohemian; paging can select Tied Time, and archive checks can select Archived. Assert
  default-owner-B list success and isolation from OwnerA, including the public foreign recipe.
  For tied paging, assert exact RecipeIds, TotalRows, HasMore on each page and beyond-end empty
  success (not merely non-overlap). Add empty no-match coverage.
- [ ] Correct current detail SourceName to Traditional Czech Recipe and old explicit detail to
  Old Notes; verify VersionId/RevisionNumber/IsCurrent/CurrentVersionId and original ingredient
  IDs/amounts differ. Assert exact step ID order under ParentStepId-null-first/parent/Position/Id
  sorting and sibling hierarchy; remove the incorrect global nondecreasing Position assertion.
- [ ] Expand recipes.list GET behavior to real case-insensitive substring and literal %, _, !,
  backslash and SQL-like input; distinguish these from wildcard behavior with specific expected
  IDs or an exact empty page. Assert archived inclusion/exclusion and proposed exclusion. Count
  + page commands remain <=2 independent of page size, no tracked entities/writes.
- [ ] Expand recipes.detail behavior for explicit accepted old/current IDs, newer unaccepted
  candidate, wrong-recipe/foreign/missing IDs, archive false/true, proposed recipe and malformed
  current even with an explicit accepted selector. Candidate/foreign/missing inputs must return
  the documented uniform NotFound. Full collection reads remain <=4 SELECTs and zero writes.
- [ ] Populate and assert distinguishing fixture values for nullable unknown targets/style/kind,
  stored volume+efficiency bases, six-place decimals, source metadata, every exposed concrete
  ingredient property, g/ml/each quantities, tied ingredient positions, mapped/unmapped and
  canonical-kind mismatch/inactive labels. Existing OwnerB Magnum can prove null recipe AA is
  not filled from current stock AA. Add relative offsets, pH/ExpectedMeasurement and valid step
  kinds to distinguish these fields. Never invent new Unified facts; use synthetic ingredient
  rows, preserve all eight existing non-recipe manifest hashes.
- [ ] Remove full CurrentVersion from RecipeMetadata: it is root metadata only. Keep the separate
  RecipeDetails.CurrentVersionId/IsCurrent/Version. Read only root/current validity first, then
  selected version/style/source and collections, avoiding current-version targets/style/source
  when an older explicit version was selected. Add explicit AsNoTracking on each EF query root.
  Keep known required projections, no entity/raw-source loads and owner predicates on all rows.
- [ ] Rewrite both tool cards from actual corrected DTOs and query types; fix all 12 links. Name
  fields exactly (TotalRows/Query/RecipeId, nested Version.Targets/BeerStyle, source-prefixed
  names, correct metadata). Document text normalization/max length, versionId/includeArchived,
  all visibility values, InvalidData/NotFound boundaries, cancellation, sort order/tiebreakers,
  units/nulls, permissions and examples. Status must say implemented source with GET/Codex
  acceptance pending; no verified/runtime-adapter claim. Update catalog and reusable README
  from ten to thirteen fixture tables and explain explicit separate refresh/Ready preservation.
- [ ] Review the minimal runner missing-function fix and verify its synthetic failure-path
  output without real secrets/DB access. Report its original out-of-allowlist addition and the
  necessity of the newly authorized focused fix. Do not introduce unrelated runner refactoring.
- [ ] Regenerate manifest purely after final fixture-source formatting. Record exact source
  generation command, real schema/migration hashes unchanged, deterministic expected manifest
  parity and eight unchanged non-recipe hashes. If Program gains a pure manifest command, it
  must never load settings/credentials or open connections. No provisioning substitute.

## Verification and evidence

Record actual Environment.ProcessorCount, settings and measured wall times. Use a unique ignored
.artifacts/recipe-read-01/c1-<run-id>/ for THIS correction; do not overwrite initial TRX/logs.
Retain meaningful red regression evidence for the schema-kind guard and fixture/contract defects.

After final source edits run dotnet tool restore; dotnet format style
server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore;
dotnet csharpier format .; powershell -NoProfile -File scripts/check-code-style.ps1.
Regenerate the fixture manifest purely after formatting. Final solution build once:
`dotnet build server/BrewBotApp.slnx -c Release -m`.

Then run independent pure projects concurrently (Release/net10.0/--no-build/--no-restore):

```powershell
dotnet test server/tests/BrewBotApp.Application.Tests/BrewBotApp.Application.Tests.csproj -c Release --framework net10.0 --no-build --no-restore --filter 'FullyQualifiedName~Recipes.RecipeQueriesTests' --logger 'trx;LogFileName=recipes-application-c1.trx' --results-directory '<c1-evidence>/application' -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0
dotnet test server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj -c Release --framework net10.0 --no-build --no-restore --filter 'FullyQualifiedName~RecipeQueriesRegistrationTests|FullyQualifiedName~RecipeReadFixtureTests|FullyQualifiedName~ReadDatabaseManifestTests|FullyQualifiedName~UnifiedReadFixtureTests' --logger 'trx;LogFileName=recipes-infrastructure-c1.trx' --results-directory '<c1-evidence>/infrastructure' -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0
powershell -NoProfile -File artifacts/reusable/check-get-test-selection.ps1
git diff --check
```

- [ ] Update scenario catalog with the exact final GET test methods and prove discovery/selection
  without executing PostgreSQL tests (dotnet test Get.IntegrationTests.csproj --list-tests with
  matching Release/net10.0/--no-build/--no-restore; retain discovery evidence).
- [ ] Do NOT repeat the already failed stale GET execution in C1. The initial TRX proves eight
  preflight failures on missing beer_style SELECT; new fixtures need separately authorized refresh.
  Do not run mutating/round-trip suites. Record GET verification explicitly pending.
- [ ] Reconcile report history: initial full pure suites vs requested targeted suites, exact
  manifest generation, two GET run directories/any extra builds, absent logs/timing fields. Do
  not manufacture historical outputs. Capture actual C1 logs/exit codes/timings and exact paths.
- [ ] Clean only unneeded verified C1-owned temporary evidence, preserve review-required logs/TRX
  and initial evidence. Record retained paths/reasons, all cleanup failures and baseline hashes.
- [ ] Write full assigned C1 report, STOP ALL task commands/writes, publish RESULT with
  outcome=incomplete (real GET still pending), commands_stopped=true and exact report path.
  Follow scripted wait for a different task ID using this same working-session selection and
  your own published sequence; repeat after TIMEOUT. Do not commit/push/merge.

Codex reviews corrected stopped source and evidence before requesting the separate DB refresh.
No full acceptance or commit occurs before successful real PostgreSQL verification.
