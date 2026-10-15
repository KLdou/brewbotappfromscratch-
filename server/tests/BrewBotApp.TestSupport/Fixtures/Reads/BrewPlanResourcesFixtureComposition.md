# BrewPlan resource fixture composition

`BrewPlanResourcesFixtureProfileData` composes the accepted BrewPlan candidate with five saved
water-treatment ingredients and the four resource tables. It returns fresh ingredient rows and
22 sorted table manifests: the complete21-row ingredient table replaces the predecessor's16-row
manifest, the four new resource table manifests are added, and all17 unaffected manifests remain
verbatim. It reuses the accepted fact factories and scalar encoders; unspecified values stay null.

Tests and future maintenance tooling can call the argument-free composition methods directly.
This resource candidate is not registered with the active read-only profile. Its manifests do not
prove the contents of the persistent GET database. The four `BrewPlanResourcesFixtureQueries`
builders explicitly project every scalar with AsNoTracking for future complete-table preflight.
Constructing or translating them does not execute SQL or open a connection. These are fixture
inventory queries, not client-facing owner-scoped query contracts.

Profile selection, source provenance, live materialization, recoverable update orchestration and
physical PostgreSQL verification remain separate steps. Database maintenance requires explicit
approval after the concrete operation is independently reviewed. No runtime adapter is implemented.
