# Brew plan resource fixture core

`BrewPlanResourcesFixtureData` builds a disconnected, deterministic candidate set for the
separate saved equipment and water resource read. Each factory call returns new mutable row
instances and does not register them with the active fixture profile.

The candidate contains eight saved equipment snapshots, two current water source profiles,
eight saved water groups, five treatment ingredient rows and five water addition links. IDs and
parent plan/revision references come from the accepted fixture ID sets. New snapshots use the
fixed UTC instant `2026-10-13T09:00:00Z`; the two source profiles have their separately specified
creation, update and archive times.

The rows preserve saved values as captured facts. Nullable fields remain unknown when unspecified,
including distinction from an explicit zero. Equipment snapshot values are independent of current
equipment and power values. Water profile rows are sources for the candidate groups and do not
replace the group's saved source values. No calculation, substitution, profile registration,
database access or mutation occurs here.

The four resource encoders follow EF physical scalar column order and use
`DeterministicRowEncoder`. Treatment ingredient rows reuse the accepted
`BrewPlanReadFixtureData.EncodeBrewPlanIngredient` codec. The five additional table manifests
hash only these candidate rows: encodings sorted by ID, joined by a newline without a trailing
newline, then SHA-256 over UTF-8 bytes. They are not an active-profile or combined-database
manifest.

Physical PostgreSQL catalog comparison, insert behavior and read grants remain outside this
fixture-core deliverable and require their separately approved verification step.
