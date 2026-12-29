# P2-FORECAST-681-MAP — Forecast Missing-Kind Analysis & Scenario Design

- **Task:** `P2-FORECAST-681-MAP` (analysis only; no product/test/doc edits, no builds, no DB)
- **Verified commit:** `2e7cc47` (`git show` / `git grep` only; packaging files untouched)

## 1. Code Trace of `#68.1` (`2e7cc47`)
- **Owner-scoped usage query:** `BrewSessionAnalysisReadRepository.cs:133-178` filters `BrewIngredientUsageRow` by `UserId == ownerId && BrewSessionId == session.Id && CurrentRevisionId != null`, joins `BrewUsageRevisionRow` on `(UserId, UsageId, CurrentRevisionId)`, excludes `IsVoid`, and projects `CurrentCanonicalIngredientId = Usage.CanonicalIngredientId`, `Revision.CanonicalAtUseId`, and `Revision.IngredientKind`.
- **Reference batching:** `BrewSessionAnalysisReadRepository.cs:231-261, 289-294, 706-708` gates both `refIdsNeeded` (line 234) and `refVals` assignment (line 291) solely on `IsReferencableFermentableKind(u.IngredientKind)`. A late-mapped usage with `u.IngredientKind == null` and `u.CurrentCanonicalIngredientId = B` skips reference loading even though `effectiveCanonicalId` (lines 233, 289) resolves to `B`.
- **Source contract:** `BrewSessionForecastSourceContext.cs:3-31` (`BrewSessionForecastUsageInput`) has `IngredientKind` and `CurrentCanonicalIngredientId = null`, with no separate current canonical kind property.
- **Calculator:** `BrewSessionActualForecastCalculator.cs:140-146` (fermentable branch) and `273-277` (`AffectedByMashEfficiency` checks `usage.IngredientKind == "Malt"` or `PlanStage == "Mash"`) rely solely on `usage.IngredientKind`. `null` falls into `else` (lines 416-419) and is omitted from `fermentables` even when own lot `ExtractPercent` exists.
- **Test mocks:** `RepositoryTestUnitOfWork.cs:52-63` returns `Enumerable.Empty<T>().AsTestAsyncQueryable()` for unregistered tables, so querying `CanonicalIngredientRow` will not break existing tests. `CountingUnitOfWork` (`BrewSessionAnalysisReadRepositoryTests.cs:4695-4736`) can add `CanonicalIngredientQueryCount` to check table access (not executed SQL count) (`<= 1`, and `0` when no usage has `IngredientKind == null && CurrentCanonicalIngredientId.HasValue`).

## 2. Exact Safe Fallback Design
- Add optional trailing `string? CurrentCanonicalIngredientKind = null` to `BrewSessionForecastUsageInput` (preserving historical `IngredientKind` and `CanonicalAtUseId` verbatim).
- In `BrewSessionAnalysisReadRepository.cs`, collect distinct `u.CurrentCanonicalIngredientId.Value` **only** for already-loaded owner/session/non-void usages where `u.IngredientKind == null && u.CurrentCanonicalIngredientId.HasValue` (never from `CanonicalAtUseId`, name, package, or prior reference).
- Run one batched `AsNoTracking()` projection on `CanonicalIngredientRow` (`Where(c => ids.Contains(c.Id)).Select(c => new CanonicalKindProjection(c.Id, c.Kind))`, matching `RecipePreviewReadRepository.cs:64-76` and `BrewSessionUsageWriteRepository.Helpers.cs:364-367`; no `IsActive` filter so already-mapped inactive canonicals retain dictionary kind).
- Effective fermentable kind rule (used in repository `refIdsNeeded`/assignment and calculator fermentable gate + `AffectedByMashEfficiency`):
  - `revision.IngredientKind != null` -> keep `revision.IngredientKind` (never override).
  - `revision.IngredientKind == null` and current canonical `Kind` is `"Malt"` or `"Adjunct"` (`Ordinal`) -> use that kind (only populate `CurrentCanonicalIngredientKind` when `IsReferencableFermentableKind` is true, and re-check in calculator).
  - Otherwise -> `null` (no `Hop` or other kind inference; missing `B` never falls back to `A`).

## 3. Interaction with `#74.1` (Unknown Usage vs Complete IBU)
- At `2e7cc47`, `BrewSessionActualForecastCalculator.cs:416-419` (`else { allUsagesAreColdSideHops = false; }`) does not set `isBitternessIncomplete = true` or suppress `PredictedIbu` when `fermentables.Count > 0 || hops.Count > 0` (`575-582, 605-628, 1264-1302`).
- Because `#68.1` recovers only `Malt`/`Adjunct` and performs **no** `Hop` inference, any usage still having `IngredientKind == null` (unmapped, missing `B`, or mapped to `Hop`/`Yeast`/`Other`) remains unclassified in `else`.
- Boundary: `#68.1` preserves `IngredientKind = null` so `#74.1` can later detect remaining unknown usages and mark bitterness incomplete / suppress complete IBU. `#68.1` negative tests containing remaining unknown usages alongside fermentables/hops must **not** assert `IsBitternessIncomplete == false` or complete `PredictedIbu` as a contract.

## 4. Independent Numerical OG Oracle & Test Matrix
- **Oracle (`GravityMath.cs:43-52, 66-120`, Lincoln Plato→SG + Terrill SG→Brix):**
  - Fixture: `4000 g`, `IngredientKind = null`, `CanonicalAtUseId = null`, `CurrentCanonicalIngredientId = B` (`Kind = "Malt"`), ref `80% AsIs`, plan `20000 ml IntoFermenter`, `EfficiencyPercent = 75%` (`IntoFermenter`).
  - Independent math: `ExtractG = 4000 * 0.80 * 0.75 = 2400 g` -> `Plato = 11.47055 °P` -> **`OgAtOriginalVolumeSg = 1.04616`**, **`OgAtOriginalVolumeBrix = 11.47`** (raw `11.47200`).
  - Mash-efficiency contrast: if `AffectedByMashEfficiency` failed (`false`, or non-Mash `Adjunct`), `ExtractG = 3200 g` -> `Plato = 15.07386 °P`, `SG = 1.06144`, `Brix = 15.08` (+0.01528 SG delta). (At `25000 ml`, `75%`: `SG = 1.03696`, `Brix = 9.26`.)
- **Positive cases:** exact numeric parity with known `Malt` control; `CanonicalReference` provenance (`Extract:<usageId>`, `CanonicalIngredientId=B`, `ReferenceId`, `ReferenceRevision`); own lot extract/zero color/zero moisture preserved with recovered kind (no fabricated reference assumption); `Adjunct` recovery (`Mash` stage vs non-`Mash`).
- **Negative controls:** unmapped (`CurrentCanonicalIngredientId == null` with non-null `CanonicalAtUseId`); non-fermentable canonical (`Hop`/`Yeast`/`Other`); missing `B` row (no fallback to `A`); recorded conflicting kind (`IngredientKind = "Hop"`/`"Other"` mapped to Malt `B`); cross-usage/foreign-owner/voided-usage isolation; single batched lookup (`CanonicalIngredientQueryCount <= 1`).

## 5. Exact Test & GET Paths
- **RED / implementation tests:**
  - `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewSessionAnalysisReadRepositoryTests.cs` (repo through real `BrewRecipeAndBatchCalculator` + `BrewSessionActualForecastCalculator.Compute` + `CountingUnitOfWork`)
  - `server/tests/BrewBotApp.Application.Tests/BrewSessions/BrewSessionActualForecastCalculatorTests.cs`
- **Targeted SELECT-only GET selection:**
  - `server/tests/BrewBotApp.Get.IntegrationTests/Queries/BrewSessionAnalysisReadTests.cs`
  - Filter: `GetScenario=sessions.forecast|GetScenario=sessions.forecast.analysis` (3 cases at lines 23, 59, 241).
  - Existing late-mapped fixture `SessionAnalysisFixtureIds.UsageNullCanonical` (`UsageRevNullCanonicalV2`, lines 66-83) has `IngredientKind == "Malt"`, so it is a regression control only; missing-kind recovery is covered by the repository/calculator tests. Note: `.env.get-tests.local` exists (unread); these scenarios target `session-analysis-v1`/`actual-results-v1` (not in `artifacts/reusable/get-test-scenarios.json`).

## 6. Verification & Cleanup
- Analysis-only task (`tests_final=false`); no builds, no DB commands, no edits outside this report. All commands stopped.
