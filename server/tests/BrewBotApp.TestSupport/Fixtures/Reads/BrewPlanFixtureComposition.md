# BrewPlan fixture composition

`BrewPlanFixtureProfileData` creates a deterministic candidate dataset for composition tests. Its
factories combine the accepted baseline plan, revision and ingredient facts with the separately
accepted BrewPlan fixture facts, and expose the added steps and sessions. Each factory call returns
fresh mutable persistence rows. The candidate manifests hash the full scalar row encodings for all
five BrewPlan tables and preserve the baseline manifests for the other tables.

Tests and local tooling can call the argument-free factories and `ComputeTableManifests()` directly.
This class is not registered with the active read-only database profile, and its manifests do not
describe or prove the contents of the persistent GET database. Profile selection, source
fingerprints, live materialization and database verification require a separate accepted task.
