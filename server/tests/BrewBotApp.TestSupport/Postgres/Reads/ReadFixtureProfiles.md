# Persistent GET fixture profiles

`baseline-v1` remains the default and describes the existing read-only16-table database.
`brew-plan-v1` is a closed candidate profile with the combined BrewPlan fixture facts and a fixed
18-table snapshot. Select it only through the trusted `BREWBOT_TEST_READ_FIXTURE_PROFILE` setting.
Unknown, blank, or case-variant values fail closed.

`BrewPlanReadFixtureProfile` verifies fixture source and table hashes with SELECT-only queries. The
five BrewPlan projections read all persisted scalar fields without tracking or navigation loading.
The original16-table verifier runs first, then five additional queries read the combined plan,
revision, ingredient, step, and session tables:21 data SELECTs total. Both sets run during read
database preflight, before client query budgets begin. The caller owns the open Npgsql connection.

Generate the fixed candidate asset from the accepted synthetic data with:

```powershell
dotnet server/tests/BrewBotApp.TestSupport/bin/Release/net10.0/BrewBotApp.TestSupport.dll generate-manifest --fixture-profile brew-plan-v1
```

The generated `Fixtures/Reads/brew-plan-fixtures.manifest.json` is a checked-in expected snapshot,
not a runtime-generated fallback. Candidate verification fails when it is missing or stale. The
current persistent database still uses `baseline-v1`; this candidate snapshot does not establish
that the existing database contains those BrewPlan rows. Loading the complete candidate dataset
into a separately authorized database generation remains a later maintenance step.

## `actual-results-v1`

`actual-results-v1` extends `inventory-history-v1` (30 tables) to 33 unique tables for the
two-migration `ActualResultInputs` schema (`20261007192548_InitialFullSchema` +
`20261215090725_ActualResultInputs`), adding synthetic `OwnerC` actual-result history scenarios
and three new tables (`brew_calculation`, `calculation_measurement_input`, `calculation_usage_input`)
while upgrading `brew_session` row hashing to the 18-column schema (`boil_step_id`).

`ActualResultReadFixtureProfile` delegates the 30 predecessor tables to
`InventoryHistoryReadFixtureProfile` and runs 4 additional untracked SELECT-only projections
(`ActualResultSessionFixtureQueries.Sessions`, `ActualResultFixtureQueries.Calculations`,
`ActualResultFixtureQueries.MeasurementInputs`, and `ActualResultFixtureQueries.UsageInputs`).

Generate the fixed `actual-results-v1` snapshot with:

```powershell
dotnet server/tests/BrewBotApp.TestSupport/bin/Release/net10.0/BrewBotApp.TestSupport.dll generate-manifest --fixture-profile actual-results-v1
```
