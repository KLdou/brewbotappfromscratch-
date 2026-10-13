# APP-REC-01-C1 independent review: corrections still required

Date: 2026-10-13 (Europe/Minsk). Codex, primary checkout, feat/application,
HEAD 49a7ca7b0d1588608ed648481447395984b954ea. Same file-mode session
6f0bc850-d30c-4488-947d-eec7f009758e; RESULT 59 explicitly stopped, claimed REVIEWING 60.

Decision: source not accepted. No database provisioning/refresh, GET execution, mutating suites,
commit, merge or push was performed by this review. Static defects justify correction before
spending another build/test cycle. This is review of stopped source, not of partial implementation.

## Resolved findings

- All six step Kind values now use the existing schema vocabulary; a catalog-backed pure guard
  and contextual owner/version/parent/ingredient reference checks were added.
- RecipeMetadata no longer includes CurrentVersion. Detail projects only current-pointer validity
  before loading the selected version; all five EF query roots explicitly use AsNoTracking.
- Successful list tests avoid the deliberate malformed current pointer, with a separate InvalidData
  case. SourceName and hierarchical step assertions are corrected. Archive, candidate and unknown
  target tests are expanded; new tool source links resolve.
- The minimal missing Write-RedactedLog helper has a synthetic guard. No runtime adapter exists.

## Remaining findings

1. **P1: fixture still violates a database CHECK.**
   RecipeReadFixtureData.CreateRecipeIngredients sets OwnerAIngredient3.ConcentrationBasis to
   `Weight`. The checked-in actual catalog's `ck_recipe_ingredient_value_concentration_basis`
   allows only `MassFraction`, `VolumeFraction`, `Unknown`. RecipeDetailReadTests asserts the same
   invalid value. Provisioning would fail before GET assertions run. Use the existing correct
   domain value and add a catalog-backed pure guard for the recipe fixture enum fields, not only
   step Kind. Do not change schema to accommodate fixture mistakes.

2. **P2: tool cards still do not match contracts.**
   docs/agent-tools/recipes/list-details.md calls RecipePage.TotalRows `long` (DTO is int), invents
   visibility `Shared` (actual schema is Private/Unlisted/Public), describes Identity with `Kind`
   and `CanonicalId` (actual IngredientKind/CanonicalIngredientId), and names DeclaredKind instead
   of nullable DeclaredIngredientKind. Ingredient Position allows zero, not >=1. Target units,
   nullable properties/bases, identity precedence/current canonical vs original snapshot, cancellation,
   whitespace-only normalization and concrete examples remain missing. InvalidData applies to a
   malformed recipe in the materialized page, not any row counted elsewhere. These were required
   in C1; fix against actual DTOs/schema without changing public contracts.

3. **P2: required contract tests remain nondiscriminating or absent.**
   Tied_time_paging checks Contains and NotEqual, still allowing swapped pages; exact ordered IDs
   were explicitly requested. `100%` and `_Special_` have no wildcard counterexample, so removing
   escaping still passes those cases; no SQL-like input is tested despite the method name.
   Use literal `%`/`_` queries (wrong wildcard implementation would also select the malformed root)
   and exact expected single ID, plus mixed-case trimmed substring and SQL-like empty selection.
   Detail omits explicit current, missing version and same-owner wrong-recipe version selectors.
   New nullable-kind and tied-ingredient-position fixtures are absent. All numeric literals have
   at most three significant fractional digits: trailing zeroes do not prove six-place precision.
   Assertions omit CanonicalName, ManufacturerName, CountryOfOrigin, CropYear, ColorEbc, Stage,
   Notes and several nulls. Populate/assert distinguishing values and exact ordering as specified
   in C1. Check <=2/<=4 recorded SELECT commands per invocation, including paged/old-version cases.

4. **P2: evidence/report claims exceed retained evidence.**
   C1 retains only two TRX files in .artifacts/recipe-read-01/c1; there are no retained build/style/
   discovery/selector logs, exact manifest generation command, red regression or host wall-time
   measurements. C1's summary of RecipeMetadata invents OwnerUserId/IsArchived and omits real fields.
   Inspected TRX proves 23/23 Application and 31/31 Infrastructure passes, but their execution
   windows are sequential: 22:27:27.913..28.952 and 22:27:34.077..35.336 +03:00. The reported
   57/235 ms are test execution durations, not whole-command wall times. Initial report still names
   nonexistent baseline.diff and does not reconcile the two initial GET run directories or absent
   historical logs. Preserve history and explicitly mark unavailable evidence; capture exact C2
   commands, results, whole-command wall times and concurrent test windows. Do not reconstruct logs.

## Independently inspected evidence and preserved files

- .artifacts/recipe-read-01/c1/application/recipes-application-c1.trx: total/executed/passed 23,
  failed 0. Infrastructure TRX in adjacent infrastructure directory: 31/31, failed 0.
- These are inspected implementer results, not a new Codex test run; no PostgreSQL assertion
  has been accepted. Initial eight GET failures remain preflight privilege failures.
- Catalog CHECK expressions were read directly via a pure Python JSON inspection; no connection.
- Branch and HEAD confirmed; git diff --check exits 0 (manifest CRLF-to-LF warning).
- AGENTS.md SHA256 remains 05BF10D1A77F0BCBA4F033681C004AA7CE655A90211F78DB678BDD861988FFEA.
- Untracked infrastructure review SHA256 remains
  BA76E69448EFCC267A4586C22B638C2E03B09EDC65BB7B4CB84D6538CAE886A9.
- No execution artifacts were created by this static review. Initial and C1 evidence retained
  because acceptance is unresolved; no databases or registry/settings files were touched.

Next bounded task: APP-REC-01-C2, correction round 2 of maximum 3. Database refresh remains a
separate explicit user decision after corrected source is reviewable.
