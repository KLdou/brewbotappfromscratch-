# ER-FORECAST — independent IBU and color on incomplete inputs

Review 345d91e S2-043.01 (incl 068.02) and S2-043.02. No patch.
Authority: actual forecast query, existing volume and gravity precedence,
standalone brewing calculations. Scope: server/src/BrewBotApp.Application/
BrewSessions/BrewSessionActualForecastCalculator.cs and server/tests/
BrewBotApp.Application.Tests/BrewSessions/{BrewSessionForecastInputsTests,
BrewSessionForecastCalculatorSpy}.cs only. Report docs/superpowers/reports/
2026-12-30-phase3-forecast-antigravity.md. Apply architecture, test-first,
csharp, verification and review-and-cleanup. No public contract, brewing
library, storage or schema changes. No DB, network or runtime registration.

- RED first through public query with real calculators, spy captures volumes.
  Adapt InputsTests around 1525: 4.5 kg malt + 500 ml positive extract syrup
  lacking density + 60 min hot pellet hop. IntoFermenter 3750 ml, explicit SG
  1.050. Preserve independent IBU and EBC against standalone oracles when
  modeled partial OG fails; original error and missing-mass warning remain,
  exclude syrup, FG and ABV unknown. Test missing gravity and missing color
  independently (no fabricated IBU/color) and used reference assumptions.
- Verified 0% AsIs flavoring and valid hot hop only (no malt), 20 L target,
  12 Brix target OG, direct SG 1.050, both 1.2 g/ml and absent density.
  Verify 20000 ml actual bitterness input, 24.74 IBU complete in both;
  exclude flavoring only for missing density. Keep zero prediction distinct
  from positive fallback volume. Confirm positive predicted volume precedence.
- When summary cannot provide independent metrics, reuse standalone operations
  on eligible adapted inputs. Never derive gravity from incomplete extract,
  fabricate fermentables, erase exclusions, suppress failures, double count
  or bypass mash-loss guard. Preserve diagnostics, assumption provenance,
  only actual IDs, completeness semantics, existing derived-gravity retry,
  cold-side and no-hop behavior. Keep S2-056.01 separate.
- scripts/run-task-gates.ps1 -Phase baseline -OutDir .artifacts/erforecast/red
  -FocusedProject app -FocusedFilter 'FullyQualifiedName~Forecast' -SkipFull
  then same focus -Phase final -OutDir .artifacts/erforecast/final without
  -SkipFull. No persistent GET forecast scenario located. Preserve logs/TRX
  and report tests_final evidence, cleanup and stopped commands.

Prior acceptance: cb7da28 offline source attribution only. C1 5 behavioral
failures then 38 focused / 1801 app / 3784 infra green. Reviewed temporary
p3attr and p3attrc1 gate artifacts removed; durable reports retained.

## Correction 1

- On failed summary with malt/syrup but no hops, standalone bitterness
  with an empty list currently invents a 0 IBU forecast (calculator line
  945). Preserve prior failed-summary no-hop behavior (null, not incomplete);
  do not call bitterness with empty hops. If relevant hops all excluded,
  still flag incomplete. Preserve successful summaries and cold-side behavior.
- RED first: add real public no-hop failure scenario using 3750 ml fixture,
  preserve EBC, assert null IBU before spy checks. Existing RED log shows
  NullReferenceException at spy accesses, not forecast assertions: move
  public value checks before spy checks and assert non-null requests
  explicitly in both original regressions. Do not revert production.
- Same gates at .artifacts/erforecastc1/red and .artifacts/erforecastc1/final.
  Report docs/superpowers/reports/2026-12-30-phase3-forecast-c1-antigravity.md.
