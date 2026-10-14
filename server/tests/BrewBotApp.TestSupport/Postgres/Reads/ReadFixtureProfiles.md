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
