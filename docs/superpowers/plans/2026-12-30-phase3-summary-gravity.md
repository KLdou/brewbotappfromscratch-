# ER-SUMMARY-GRAVITY — S2-056.01

Review 345d91e, no patch. Authority: RecipeSummaryRequest/Data, metric
statuses and RecipePreviewQueries. Apply architecture, csharp, test-first,
verification and review-and-cleanup. Only:

- server/src/BrewBotApp.BrewingCalculations/Recipes/BrewRecipeAndBatchCalculator.cs
- server/tests/BrewBotApp.BrewingCalculations.Tests/Recipes/BrewRecipeAndBatchCalculatorTests.cs
- server/tests/BrewBotApp.Application.Tests/Recipes/RecipePreviewQueriesTests.cs
- docs/superpowers/reports/2026-12-30-phase3-summary-gravity-antigravity.md

RED public summary and preview first. A partial OG (malt with known extract
plus fermentable missing extract, known colors; provide direct boil SG for
independent hot hop) may have a numeric value but is not authoritative.
Preserve partial OG, diagnostic, independent EBC and IBU. With attenuation,
no calculated predicted FG or alcohol, calories, real extract or other
OG-derived metrics or misleading assumptions. Preserve independently measured
FG including conversions without comparing it to partial OG; test FG above
partial numeric OG. Keep independent FG and attenuation input validation.
Control with complete extract: preserve prediction, measured basis and reject
FG above complete OG. Do not change standalone behavior, contract, formulas
or loosen existing tests. Use existing validation/conversion paths.

Run scripts/run-task-gates.ps1 -Phase baseline -OutDir .artifacts/ergravity/red
-FocusedProject app -FocusedFilter 'FullyQualifiedName~RecipePreviewQueriesTests'
-SkipFull then -Phase final -OutDir .artifacts/ergravity/final without -SkipFull.
Also after each build run dotnet test server/tests/BrewBotApp.BrewingCalculations.Tests
-c Release --no-build --no-restore --logger trx --results-directory
.artifacts/ergravity/{red,final}/calc -- RunConfiguration.MaxCpuCount=0
xUnit.MaxParallelThreads=0 (one directory per phase, report exact commands).
No DB, DI, network or schema work; Codex handles affected GET after RESULT.
Retain evidence for review, tests_final incl calculations; confirm stopped.

Prior acceptance: 3bf8f78 104 focused / 1804 app / 3784 infra; corrected
earlier scenario selection: Codex ran verify-get-queries.ps1 -NoBuild for
sessions.forecast.analysis with session-analysis-v1 read-only, 2/2 passed.
Reviewed transient gate evidence removed, durable reports retained.
