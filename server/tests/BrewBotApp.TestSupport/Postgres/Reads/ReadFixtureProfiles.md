# Persistent GET fixture profiles

`baseline-v1` is the 16-table fallback when no profile is specified. The active reader
is selected by local settings, not by the presence of a checked-in manifest.
`brew-plan-v1` is a closed candidate profile with the combined BrewPlan fixture facts and a fixed
18-table snapshot. Select it only through the trusted `BREWBOT_TEST_READ_FIXTURE_PROFILE` setting.
Unknown, blank, or case-variant values fail closed.

`BrewPlanReadFixtureProfile` verifies fixture source and table hashes with SELECT-only queries. The
five BrewPlan projections read all persisted scalar fields without tracking or navigation loading.
The original 16-table verifier runs first, then five additional queries read the combined plan,
revision, ingredient, step, and session tables: 21 data SELECTs total. Both sets run during read
database preflight, before client query budgets begin. The caller owns the open Npgsql connection.

Generate the fixed candidate asset from the accepted synthetic data with:

```powershell
dotnet server/tests/BrewBotApp.TestSupport/bin/Release/net10.0/BrewBotApp.TestSupport.dll generate-manifest --fixture-profile brew-plan-v1
```

The generated `Fixtures/Reads/brew-plan-fixtures.manifest.json` is a checked-in expected snapshot,
not a runtime-generated fallback. Candidate verification fails when it is missing or stale.
Generating the file does not load rows or change the active database.

## `actual-results-v1`

For a separate two-migration generation, its reader-only verification, activation and return
to the saved `inventory-history-v1` reader, see [maintenance](ActualResultGetMaintenance.md).
Do not refresh a baseline database or roll back migrations to switch readers.

`actual-results-v1` extends `inventory-history-v1` (30 tables) to 33 unique tables for the
two-migration `ActualResultInputs` schema (`20261007192548_InitialFullSchema` +
`20261215090725_ActualResultInputs`), adding synthetic `OwnerC` actual-result history scenarios
and three new tables (`brew_calculation`, `calculation_measurement_input`, `calculation_usage_input`)
while upgrading `app_user` row hashing to all 7 scalar columns (including `archived_at`) and
`brew_session` row hashing to the 18-column schema (`boil_step_id`).

`ActualResultReadFixtureProfile` delegates the 30 predecessor tables to
`InventoryHistoryReadFixtureProfile` (36 data SELECTs, keeping full predecessor outer-encoded
hashing for `recipe` and `recipe_version`) and runs 5 additional untracked SELECT-only projections
(`ActualResultFixtureQueries.Users`, `ActualResultSessionFixtureQueries.Sessions`,
`ActualResultFixtureQueries.Calculations`, `ActualResultFixtureQueries.MeasurementInputs`, and
`ActualResultFixtureQueries.UsageInputs`): 41 data SELECTs total during read database preflight.

Generate the fixed `actual-results-v1` snapshot (serialized with explicit OS-independent CRLF and
UTF-8 without BOM) with:

```powershell
dotnet server/tests/BrewBotApp.TestSupport/bin/Release/net10.0/BrewBotApp.TestSupport.dll generate-manifest --fixture-profile actual-results-v1
```

## `session-analysis-v1`

`session-analysis-v1` is a closed offline test-only fixture profile extending `actual-results-v1`
(33 tables) to 36 unique tables on the same two-migration `ActualResultInputs` schema
(`20261007192548_InitialFullSchema` + `20261215090725_ActualResultInputs`, schema SHA-256
`3cce0145666383339f90eefd5e4266f2b385e8a3d33473395fb3e5e1f7a07ba8`, fixture data SHA-256
`755b9574feb8e94c649e9f5e96be7d4b5546a184fca9a205e6608543fd57911c`).

It adds three tables (`ingredient_reference`, `brew_event`, `usage_ledger_allocation`) and
extends `domain_operation`, `brew_ingredient_usage`, and `brew_usage_revision` with synthetic
`OwnerA` session-analysis facts: two `PilsnerMalt` ingredient reference revisions with FK-only
`knowledge_document`/`knowledge_document_version` prerequisites, one late-mapped `Tracked` usage
(`CanonicalAtUseId = null`, `PlanIngredientId = null`, `ColorEbc = 0`, `ConcurrencyVersion = 2`)
with two revisions (initial 50 g snapshot at minute 30 and notes-only correction revision 2 at
minute 31 with unchanged amount/properties/occurredAt and no stock change), and two correction
`brew_event` rows — legacy `null` metadata on the existing `OwnerA` amount-correction operation
(`00000031-...-0002`) and v1 JSON metadata on the late-mapped usage's notes-only correction
(`before`/`after` referencing rev 1/rev 2, `planIngredientId = null`, `changes.notes.changed = true`
only, no `amount` diff and no note text). Because `InventoryHistoryFixtureData` has no outgoing
transactions for `OwnerAPilsnerPackage1` or `BrewUsage`, `usage_ledger_allocation` is intentionally
empty (0-row SHA-256 `e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855`); populated
ledger-allocation scenarios remain a documented coverage gap for a future profile.

`SessionAnalysisReadFixtureProfile` delegates the 33 predecessor tables to
`ActualResultReadFixtureProfile` (41 data SELECTs) and adds 3 untracked SELECT-only projections
(`SessionAnalysisFixtureQueries.IngredientReferences`, `BrewEvents`, `UsageLedgerAllocations`),
never querying `knowledge_*` tables: 44 data SELECTs total during read database preflight.

Generate the fixed `session-analysis-v1` snapshot (serialized with explicit OS-independent CRLF
and UTF-8 without BOM) with:

```powershell
dotnet server/tests/BrewBotApp.TestSupport/bin/Release/net10.0/BrewBotApp.TestSupport.dll generate-manifest --fixture-profile session-analysis-v1
```
