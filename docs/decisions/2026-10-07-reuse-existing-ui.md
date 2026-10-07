# Reuse the existing UI for viewing — 2026-10-07

Status: user-approved first Web scope; detailed implementation design remains open.

The user wants to reuse the current BrewBotApp UI for viewing. Database design must account
for that client now. Subsequent [product clarifications](2026-10-07-product-clarifications.md)
record the accepted screen subset, Telegram-only access and brewing behavior.

## Decision

Keep the new domain model and use the old UI as a source of reusable visual components,
screen organization, tables, charts, formatting and translations. The first Web delivery
provides authenticated viewing. Telegram and typed Application commands perform operational work.

The selected sections are Recipes, Brew plans (including actual sessions), Ingredient inventory
and Equipment. A common plan/session page displays planned and actual values without merging
their domain records. Actual values remain absent until recorded. Separate Water, Reports and
Store prices screens are outside this first subset. Stores remain part of the database design.

The first client opens as a Telegram Mini App and authenticates through Telegram only.
Access is limited to the project owner and selected testers; each user's data is isolated.
Server-side Telegram validation, session and allowlist contracts need a detailed Identity/API design.

The source UI is in `D:\Projects\BrewBotApp\frontend`. It is a reference, not a new data-migration
source. The decision to transfer only Unified/Canonical dictionary data remains unchanged.
No UI source has been copied or modified as part of this decision.

## Implications for the database

- Keep typed domain data needed by lists, details, workflow history, measurements and reports.
- Preserve historical ingredient descriptions/properties, equipment choices, targets and
  calculation provenance so old sessions remain meaningful when current records change.
- Keep recipe revisions, adapted plans and actual sessions distinct. Screen projections can
  present them together while preserving their meaning and identity.
- Keep stock balances, remaining reservations and free availability distinct. Retain transaction
  links and actual usage relationships for stock history and consumption drill-down.
- Preserve raw/corrected measurement semantics and ordered timestamps for curves and comparisons.
- Historical valuation needs original amount/currency/basis and usage-time cost provenance.
  Unknown costs remain unknown; a changed current package price must not rewrite a past brew cost.
- Support owner-scoped filtering, stable ordering and pagination through suitable indexes.
- Store canonical units once. Convert for display rather than adding columns named after every
  legacy UI unit or field.

The database does not need to reproduce Dexie schemas, legacy equipment bundles, an old Batch
object or the previous frontend's nested snapshots. Application query projections and a thin
UI adapter provide the connection. Read projections initially query the same PostgreSQL database.

## Viewer boundary

Retain suitable browsing screens and remove or replace operational controls in the viewer.
This includes recipe/inventory/equipment editing, stock adjustment, starting/stopping brewing,
logging measurements and importing data. Hide controls and enforce domain-read permissions
server-side; a viewer token must not be able to call business-write endpoints directly.
Authentication/session operations are infrastructure and need not be GET-only.

Browser display settings, filters and selected tabs may stay local. Disposable owner-scoped
read caching is possible. Legacy offline mutation queues, local business records and automatic
replay are outside the first viewer scope.

Existing screens are candidates, not a commitment to reproduce all old features. Sensor automation,
yeast banking, legacy imports and other deferred features stay deferred. A view may omit an
unsupported statistic or show that data is unavailable; it must not invent a default value.

## Verification

Before accepting the schema, review the [screen-to-data matrix](../architecture/2026-10-07-ui-read-models.md).
Before accepting each read contract, test owner isolation, ordering, unknown values and historical
stability. Before accepting the viewer, test that navigating/filtering/refreshing does not mutate
domain records and direct business-write requests with viewer credentials are rejected.

Later public pages use separate allowed-field projections. An authenticated owner's private
brew sheet, costs or inventory model must never be reused wholesale for a public share response.
