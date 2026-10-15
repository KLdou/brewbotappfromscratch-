# BrewPlan resources read fixture profile

`brew-plan-resources-v1` is the closed read fixture profile for the BrewPlan candidate plus
equipment, water profile, water group, and water addition facts. Its fixed snapshot is
`brew-plan-resources-fixtures.manifest.json`.

The profile contains 22 complete scalar table inventories. It reuses the `brew-plan-v1` rows,
recomputes the complete `brew_plan_ingredient` table from both fixture sources, and adds the four
resource table projections. Every row is encoded deterministically and every table contributes
its complete row count and content hash. The source fingerprint covers the exact eight-file
`brew-plan-v1` source closure and five resource source files, with paths sorted ordinally and
content hashes framed by the shared deterministic row encoder.

The current `brew-plan-fixtures.manifest.json` remains the active `brew-plan-v1` snapshot. Adding
the closed selector changes its source fingerprint even though its 18 table facts do not change.
Its `fixtureSourceSha256` was therefore updated as a source-only provenance change. The original
snapshot is retained byte-for-byte as `brew-plan-fixtures.pre-resources.manifest.json` with SHA-256
`e8829b127456891fc5e8553c5ed6dce98515307d51f97d318fb29619a1da8f13`.

Publishing this profile identifier in synthetic test settings only selects the fixed manifest for
read-only preflight. It does not authorize database provisioning, fixture insertion, ACL changes,
or migration. Live verification of all 22 tables is deferred until a separately approved fixture
rollout supplies the four table read grants and rows.
