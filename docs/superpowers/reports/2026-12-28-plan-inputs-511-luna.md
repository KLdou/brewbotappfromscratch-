# Luna audit: plan inputs 5.11

Date: 2026-12-28
Base: `7659fe0e6468d6b33ff4d0bf46e8329d09614736`
Scope: ExternalReview MAJOR-11, MAJOR-14, MAJOR-15 only. No source or test files changed.

## Findings and verdicts

| Finding | Verdict | Evidence |
|---|---|---|
| MAJOR-11 — fermenter limits leaking into kettle/mash water calculations | **Fixed; no current gap found.** | `WaterCalculationQueries.cs:178-180` independently selects kettle, mash, and fermenter snapshots. `:243-249` excludes an explicit Fermenter’s boiloff from the kettle fallback; `:1346-1374` excludes explicit fermenter working limits from kettle/mash fields and assigns fermenter capacity separately. `WaterCalculationQueriesTests.cs:696` is a named regression test; its fermenter-only plan checks no kettle/mash capacity warnings and no inferred boiloff, while the fermenter-plus-kettle case asserts kettle boiloff `2800m` despite the explicit fermenter’s `4500m` (`:835-900`). The fix lineage is present at base: kind-specific snapshot selection originates in `f841bdd`; explicit-fermenter separation is in `1b01f23` (see blame). This distinguishes the former fallback/field leakage, not merely a happy-path success. |
| MAJOR-14 — Whirlpool hops treated as Boil for adaptation IBU/scaling | **Fixed; no current gap found.** | Both `BuildScalableInputs` and `ComputeSummaryTargets` have separate Whirlpool branches (`BrewPlanAdaptationQueries.cs:1491-1510`, `:1723-1755`): they resolve linked timing/temperature and construct `HopAdditionInput` with zero `BoilTime` and explicit `WhirlpoolTime`/`WhirlpoolTemperatureC`. The existing test `PreviewAdaptationAsync_uses_whirlpool_utilization_with_temperature_and_reports_missing_whirlpool_time` (`BrewPlanAdaptationQueriesTests.cs:963`) compares otherwise equivalent Boil and Whirlpool targets, asserts Whirlpool IBU is positive and lower than Boil, checks the scaled Whirlpool result remains within 0.5 IBU of its summary, and verifies missing timing produces `MissingHopWhirlpoolTime` (`:1094-1125`). Both code paths and their behavior are in fix commit `1b01f23`; the test is from that commit. |
| MAJOR-15 — replacement availability ignores canonical reservations / INV-13 | **Fixed under the current unified canonical-pool contract; no gap found.** | `BrewPlanAdaptationReadRepository.cs` loads canonical packages/reservations for a mapped package and aggregates package-pinned plus canonical-unpinned reservations by unit and pool (`:542-605`). Other-plan pinned amounts remain package-specific; the pool’s total remaining amount is computed once (`otherPoolFree`) and only the deficit beyond that shared free amount is applied (`:600-601`). Candidate free amount is the minimum of package-pinned free and shared-pool free (`:604-605`), so the whole shared reservation is not independently deducted from every package. The parallel INV-13 behavior is in `BrewPlanReservationReadRepository.cs:178` and `:452-473`. Regression test `GetReplacementPackageAsync_accounts_for_unit_and_canonical_pool_reservations_under_unified_pool_rule` (`BrewPlanAdaptationReadRepositoryTests.cs:785`) covers package-only, unbound canonical, and sibling-pinned reservations across units; the discriminating sibling case asserts 100g pinned against a 150g pool yields 50g reserved impact on the other package (`:899-953`). The unified-pool policy and test are in `bc7ae0a`; canonical adaptation accounting is in `1b01f23`. |

History cross-check: the current unified-pool regression test name first appears in `bc7ae0a`. The water equipment-selection baseline is `f841bdd`; the unified reservation rule is `bc7ae0a`. Current base includes these fixes and their tests. No speculative changes were warranted.

## Verification

Report-only focused gate (no full suites or database):

`./scripts/run-task-gates.ps1 -OutDir .artifacts/inputs511/final -Phase final -SkipFull -FocusedProject both -FocusedFilter 'FullyQualifiedName~WaterCalculation|FullyQualifiedName~BrewPlanAdaptation'`

Result: `ALL_PASSED=True`; build had 0 warnings/0 errors. Application focused tests: 27/27 passed. Infrastructure focused tests: 15/15 passed. Summary: `.artifacts/inputs511/final/summary.json`; TRX files are under `.artifacts/inputs511/final/trx-focused-app/` and `trx-focused-infra/`.

No database used. No source/tests/config were edited, no staging or commit occurred, and all commands have stopped. Pre-existing unrelated untracked files were left untouched.
