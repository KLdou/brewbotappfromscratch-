# APP-REC-01-C2: finish recipe fixture and read-contract corrections

Date: 2026-10-13. Antigravity/file, same continuous working session
6f0bc850-d30c-4488-947d-eec7f009758e, primary D:\Projects\brewbotappfromscratch,
feat/application, HEAD 49a7ca7b0d1588608ed648481447395984b954ea. Round 2 of maximum 3.

Claim the exact READY before writes. Read AGENTS.md, GEMINI.md, collaboration/file protocols,
original design/plan, C1 plan and docs/superpowers/reports/2026-10-13-recipe-read-queries-review-2-codex.md.
This is a narrowly bounded correction of outstanding C1 requirements, not a new feature.

## Exact edit allowlist

- server/tests/BrewBotApp.TestSupport/Fixtures/Reads/RecipeReadFixtureData.cs
- server/tests/BrewBotApp.TestSupport/Fixtures/Reads/ReadFixtureIds.cs
- server/tests/BrewBotApp.TestSupport/Fixtures/Reads/read-fixtures.manifest.json (pure regeneration)
- server/tests/BrewBotApp.Infrastructure.Tests/Postgres/RecipeReadFixtureTests.cs
- server/tests/BrewBotApp.Get.IntegrationTests/Queries/RecipeListReadTests.cs
- server/tests/BrewBotApp.Get.IntegrationTests/Queries/RecipeDetailReadTests.cs
- artifacts/reusable/get-test-scenarios.json (only exact new/renamed recipe methods)
- docs/agent-tools/recipes/list-details.md
- docs/superpowers/reports/2026-10-12-recipe-read-queries-antigravity.md (honest history errata)
- docs/superpowers/reports/2026-10-12-recipe-read-queries-c1-antigravity.md (honest history errata)
- docs/superpowers/reports/2026-10-13-recipe-read-queries-c2-antigravity.md (assigned stopped report)
- This plan's checklist/evidence. Ignored .artifacts/recipe-read-01/c2-<unique-id>/ for logs.

Do not edit Codex review reports, production source/contracts, schema/migrations, dependencies,
runner, selector, shared database provisioning code, other fixtures, design or unrelated documents.
If an actual production defect blocks a requested check, report it rather than widening the allowlist.
No DB connections, provisioning, Refresh, migrations, DML/DDL, admin credentials, settings/registry
updates or cleanup of databases. No runtime adapters, calculators, history-list, commits/merge/push,
agent CLI/API/delegation. Preserve all Ready generations and the initial/C1 evidence. Keep user
AGENTS.md and unrelated infrastructure-review bytes/hashes from the Codex review unchanged.

## Corrections

1. Add a pure catalog-backed validation for recipe fixture enum fields (recipe state/visibility;
   version target/efficiency bases; ingredient unit/kind/stage/extract/concentration/grain state;
   step Kind/ExpectedMeasurement). Null optional values are allowed. This need not interpret
   arbitrary SQL: extract the literals from the known named CHECKs and validate actual rows.
   Run the focused guard RED with current Weight, retain output, then replace it with MassFraction
   in fixture/assertion and run GREEN. No CHECK/migration changes. Preserve contextual guards.

2. Complete discriminating fixture values without changing eight existing non-recipe hashes:
   - Set OwnerAIngredient3 Amount = 150.123456m, DensityGPerMl = 1.035789m,
     ConcentrationPercent = 12.345678m, ConcentrationBasis = MassFraction.
   - Tie its Position with OwnerAIngredient2 (2). Assert the exact ingredient IDs and Positions;
     stable GUID suffix 002 precedes 003 in PostgreSQL order.
   - Give existing OwnerAIngredient1 ColorEbc = 3.123456m and assert it plus every concrete
     populated property, Stage and Notes already present on the four current ingredients.
   - Add one separate positive-g unmapped ingredient to OwnerAUnknownTargetsVersion with null
     declared kind and canonical ID; assert both Identity fields and CanonicalName stay null.
     Do not modify canonical dictionary/stock or create users. Assert existing current canonical
     names separately from OriginalName, including inactive Cascade and canonical-kind mismatch.
   - Assert nullable target bases, metadata/source nulls and optional ingredient/step fields with
     representative exact expectations. Old-version ingredients/steps remain distinct.

3. Finish list GET tests:
   - Assert page1.RecipeId == OwnerATiedTimeRecipe1, page2 == OwnerATiedTimeRecipe2, exact counts,
     HasMore and beyond-end items; test a Limit=2 page with exact ordered IDs as well.
   - Test trimmed mixed-case substring `  hEmIaN  ` and normalized returned Query.Text.
   - Search literal `%` and `_` and require exactly OwnerAPunctuationRecipe, not just longer
     substrings that also pass wildcard behavior. Keep literal ! and backslash tests.
   - Add SQL-like `%' OR TRUE --` input with exact empty successful page. Do not interpolate SQL.
   - Use new RecipeListQuery() for the successful default OwnerB list, asserting normalized
     Query defaults, TotalRows=1, HasMore=false and isolation even from a public foreign recipe.
   - Measure recorder command delta per invocation <=2, zero mutations and tracker entries.

4. Finish detail GET cases and exact expectations:
   - Explicit current selector must equal default current, IsCurrent=true, same CurrentVersionId.
   - Missing nonempty VersionId on existing recipe -> NotFound; accepted version of another
     OwnerA recipe -> NotFound (separate from existing foreign OwnerB version case).
   - Unknown-target recipe now contains the unmapped unknown-kind ingredient; assert all targets
     and bases/style stay null and Steps empty. Archive without children proves empty collections.
   - Assert source, canonical/original names and all concrete ingredient fields noted in item 2.
     Preserve g/ml/each, inactive canonical, kind mismatch, null-stock-AA and step hierarchy/pH.
   - Enforce <=4 SELECT command delta for each invocation, including explicit old/current selectors;
     tracker remains empty and mutation recorder zero. Update exact recipe method catalog.

5. Rewrite tool-card inaccuracies against actual DTOs and catalog:
   - TotalRows is int; visibility is Private/Unlisted/Public. Identity names are IngredientKind
     and CanonicalIngredientId; DeclaredIngredientKind is nullable. Position allows zero.
   - Explicit target/property units (ml, Brix, %, IBU, EBC, g/ml, seconds, Celsius, pH), valid bases,
     null semantics, canonical identity precedence and canonical-current vs original snapshot.
   - Whitespace-only Text becomes null, trimmed length check, query normalization, page-only
     malformed pointer InvalidData, cancellation throws OperationCanceledException (not business
     error), trusted UserId and root metadata vs selected version. Add one concrete call example
     for each future tool. No runtime/verified acceptance claim. No invented DTO fields/enums.

6. Reconcile evidence honestly. Add dated errata to historical reports, retaining original attempts:
   two initial GET directories, absent baseline.diff (actual baseline-AGENTS.diff), broad initial
   tests, unavailable initial/C1 console logs, actual sequential C1 TRX windows and test-duration
   vs whole-command wall time. Correct invented RecipeMetadata summary and precision claim.
   Record unavailable historical facts as unavailable; do not manufacture evidence.

## Verification and handoff

Use unique .artifacts/recipe-read-01/c2-<id>/, preserve initial/C1 logs. Capture red guard output,
exact command lines, exits, entire-command wall seconds, processor count and test concurrency.
Run required final source formatting: dotnet tool restore; dotnet format style
server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore;
dotnet csharpier format .; powershell -NoProfile -File scripts/check-code-style.ps1.

Generate manifest purely AFTER final fixture formatting with the existing generate-manifest branch;
record exact command (do not load env/settings or connect). Build final solution once with
`dotnet build server/BrewBotApp.slnx -c Release -m`. No broad suites. Independent projects MUST
execute concurrently, Release/net10.0/--no-build/--no-restore:

```powershell
dotnet test server/tests/BrewBotApp.Application.Tests/BrewBotApp.Application.Tests.csproj -c Release --framework net10.0 --no-build --no-restore --filter 'FullyQualifiedName~Recipes.RecipeQueriesTests' --logger 'trx;LogFileName=application.trx' --results-directory '<c2>/application' -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0
dotnet test server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj -c Release --framework net10.0 --no-build --no-restore --filter 'FullyQualifiedName~RecipeQueriesRegistrationTests|FullyQualifiedName~RecipeReadFixtureTests|FullyQualifiedName~ReadDatabaseManifestTests|FullyQualifiedName~UnifiedReadFixtureTests' --logger 'trx;LogFileName=infrastructure.trx' --results-directory '<c2>/infrastructure' -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0
```

Then run selector pure check and GET discovery only, with no PostgreSQL execution:
`powershell -NoProfile -File artifacts/reusable/check-get-test-selection.ps1`;
`dotnet test server/tests/BrewBotApp.Get.IntegrationTests/BrewBotApp.Get.IntegrationTests.csproj -c Release --framework net10.0 --no-build --no-restore --list-tests`;
`git diff --check`. Verify exact catalog method parity and eight unchanged non-recipe hashes.
Do not re-run stale GET preflight. Actual PostgreSQL GET verification remains pending separate
explicitly authorized refresh after Codex source review.

Retain review evidence, delete only verified C2-owned unneeded temporary files, record cleanup
and both preserved user-file hashes. Full assigned report includes changed-file list and actual
commands/results/limitations. Stop every task command/write before RESULT outcome=incomplete,
commands_stopped=true, exact report_path. Then use shared scripted wait with this same session,
Role Gemini, your C2 published sequence and a different next task ID; TIMEOUT continues waiting.
