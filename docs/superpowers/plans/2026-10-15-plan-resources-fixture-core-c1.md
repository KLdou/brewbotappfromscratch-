# PREP-PLAN-RESOURCES-01A-C1 — accepted ingredient stage

Original objective and scope remain in `2026-10-15-plan-resources-fixture-core.md`.
Independent GPT-6.1 Sol review found that original Codex plan/test and therefore the
implementation incorrectly assigned Ingredient3 Stage=Sparge. The accepted persistence CHECK
permits Mash/Boil/Whirlpool/Fermentation/Packaging/WaterTreatment/Other. Water group Kind and
ingredient Stage are different contracts; schema expansion is neither needed nor authorized.

Codex corrected the frozen expectation to Stage=WaterTreatment for Ingredient3 only and added a
separate closed-vocabulary assertion covering all five treatment rows. This is a documented test
correction against existing schema, not an expectation weakened to obtain GREEN. The previous
458/458 result did not prove insert compatibility and is insufficient for acceptance.

Luna High changes only Ingredient3.Stage in
`server/tests/BrewBotApp.TestSupport/Fixtures/Reads/BrewPlanResourcesFixtureData.cs` and writes a
stopped correction report at
`docs/superpowers/reports/2026-10-15-plan-resources-fixture-core-c1-luna.md`.
Other rows, WaterGroup3.Kind=Sparge, dose/concentration, fixed IDs, encoders, accepted schema,
all profiles, manifests and frozen tests stay unchanged. No DB access or GET/mutating suites.

Use original formatting/style and final Release bare-m solution build gates. Then run the same
Infrastructure fixture-core filter, Release/net10.0 --no-build --no-restore and CPU/xUnit0.
Now expected226 resource tests plus233 accepted base fixture tests =459 tests. Record actual
results, elapsed time, processors, cleanup/retention and explicit stopped confirmation. No commit.
Preserve `.artifacts/plan-resources-core-luna/`: its cleanup was automatically rejected; do not
retry it or any previously rejected paths. Keep new evidence in a distinct C1-owned directory.
