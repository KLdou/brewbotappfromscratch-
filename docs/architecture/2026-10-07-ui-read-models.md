# Existing UI: data needed by the future viewer — 2026-10-07

Status: initial source-based architecture inventory; the first screen subset is accepted.
Detailed screen designs and API schemas follow in bounded designs. This is not a promise
of byte-compatible legacy API objects.

The first screen subset is now accepted: Recipes, Plans with actual sessions, Ingredient inventory
and Equipment, delivered as a read-only Telegram Mini App to the owner and selected testers.
Plan/session detail combines planned and actual values while preserving separate identities.
The matrix below still inventories future needs; separate Water, Reports, Trends and Store-price
screens are not commitments for the first viewer. See the
[product clarifications](../decisions/2026-10-07-product-clarifications.md).

Authority: [UI reuse decision](../decisions/2026-10-07-reuse-existing-ui.md) and
[system design](2026-10-07-system-design.md).

## Source observations

Reference root: `D:\Projects\BrewBotApp\frontend\src`.

- `components/recipe/recipe-detail-view.tsx` loads through `recipeRepo`, chooses an equipment
  profile (including a B40PRO fallback) and runs `calculateRecipe` in the browser.
- `components/inventory/inventory-view.tsx` mixes local reads, filtering, price conversion,
  editors and stock-ledger mutations in one screen.
- `components/logbook/batch-sheet-view.tsx` presents planned/actual values, volume checkpoints,
  recipe snapshots and readings, and also contains measurement/tasting input controls.
- `components/logbook/batch-cost-section.tsx` loads stock transactions and current inventory
  locally to build a cost sheet.
- `components/charts/fermentation-chart.tsx` plots gravity and temperature from legacy readings.
- `components/logbook/trends-view.tsx` derives efficiency, attenuation and accuracy series.
- `components/equipment/equipment-card.tsx`, `components/water/water-view.tsx` and
  `components/report/report-view.tsx` provide candidate reusable presentation components.

Reusing these screens requires changes to data bindings and action controls. Their current
client-side persistence/calculations are not the new domain authority.

## Screen-to-data matrix

| Candidate view | New authoritative sources | Required read semantics |
| --- | --- | --- |
| Inventory list/detail | InventoryItem, CanonicalIngredient, active reservations, InventoryTransaction | Original/commercial and canonical names, type, physical package properties, total/reserved/free amounts with units, dates/storage, known price/currency/basis, stock history |
| Recipe cards/brew sheet | Recipe, selected RecipeVersion, ingredients, RecipeStep, BeerStyle, server calculation result | Revision identity, optional targets and reference assumptions, ordered/hierarchical ingredients/workflow, source names, style ranges, explicit unknowns; separate recipe reference from adapted plan |
| BrewPlan overview | BrewPlan ingredients/steps/equipment, separate mash/sparge groups, reservations | Adapted quantities, chosen equipment/known constraints, planned water additions, availability/deficits, lifecycle and freeze state |
| Brew log/detail | BrewSession frozen context, actual usage, steps/events, measurements, result | Planned/actual side-by-side, ingredient and equipment snapshots, status/timestamps, four volume checkpoints, notes and method-labelled results |
| Fermentation curves | BrewMeasurement and device/correction provenance | Density observation date without requiring a time of day; distinct readings on the same date; audit recording timestamp separate; other readings retain their known temporal precision; raw/corrected units/method, temperature and pH, gaps for missing or incompatible values |
| Equipment/gear cards | Individual Equipment and optional performance suggestions | Device type/name, optional capacities/working bounds/wattages, descriptive metadata, known versus unknown; no fabricated old system profile |
| Water cards | WaterProfile, plan water groups and treatment snapshots | Six typed ions/ppm, optional pH, separate mash/sparge volumes and additions, explicit ratio/target calculation inputs |
| Cost/inventory reports | InventoryTransaction, purchased package valuation, usage-time valuation, session results | Original currency and price basis, known/unknown coverage, frozen historical costs, denominator/unit for cost per volume; no current-price substitution |
| Brew dashboard/trends | Session results, frozen targets and calculation provenance | Explicit date/status filters, known-value counts/denominators, comparable formula/unit series; omit unsupported subjective scoring |

This matrix identifies data requirements. It does not mandate a new database table for each row
or new physical duplication of every displayed value.

BrewPlan lifecycle statuses are Draft, Planned, Started, Cancelled and Completed. There is no
Ready status. Ingredient coverage and per-line deficits are separate Application projections of
requirements, reservations and current stock; changing coverage does not change lifecycle status.
Reading that projection neither reserves stock nor starts brewing.
Draft shows prospective requirements and availability without active reservations. The explicit
transition to Planned allocates available suitable stock through Application; shortages remain
visible and do not prevent the Planned state. Physical stock is unchanged by reservation.

## Read API and adapter rules

1. Create typed Application queries for owner-scoped list, detail, timeline, measurement-series
   and report reads. Return IDs/revision identifiers so UI links distinguish recipe, plan and session.
2. Return explicit units and nullable values. Use deterministic stable ordering, with ID as a
   tiebreaker. Page/filter/sort on the server for growing lists and time series.
3. Provide calculated targets/results with method/version and the applicable input context.
   A historical session uses its frozen context, not today's recipe or equipment values.
4. Convert g to kg, ml to L and EBC to display color units in an adapter/formatter when needed.
   Gravity conversion preserves instrument and fermentation correction semantics; it does not
   transform every raw refractometer value into an authoritative SG reading.
5. Map suitable new responses into component props. Refactor a component when its legacy shape
   would lose information, combine incompatible quantities or require invented defaults.
6. Queries do not create plans, start sessions, consume stock, log readings or auto-run parsers.
   The viewer has no offline write queue. Expose freshness/as-of information for cached results.
7. Owner-private read models and public sharing responses have separate authorization and fields.

## Concrete checks before approving the database

- Renaming an ingredient or changing current equipment does not change an old brew sheet.
- Recipe revision targets, adapted plan targets and actual values can all be retrieved separately.
- Current amount, outstanding reserved amount and free amount remain distinguishable and use
  compatible dimensions. Packages with different alpha acid/form remain distinguishable.
- A raw Brix reading, corrected SG result and device/method can coexist without overwriting raw data.
- All four volume checkpoints are representable even if an old screen currently shows fewer.
- Unknown equipment capacities and unknown prices survive as null/unavailable in screen responses.
- Historical cost uses actual consumed quantity and recorded valuation provenance; currency
  conversion rates have an explicit source/time and missing conversion remains unavailable.
- Owner/time/status indexes support selected list/history queries without global data exposure.
- Reports explain excluded/unknown observations instead of treating missing measurements as zero.

Schema review must either support each selected read requirement or explicitly exclude that part
of the viewer scope. Deferred analytics are not a reason to reproduce legacy business behavior.
