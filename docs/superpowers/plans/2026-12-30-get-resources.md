# P2-GET-RESOURCES — MAJOR-17, offline read fixture for missing GET services
AGENTS/GEMINI, handoff, test-first, database, verification, architecture,
csharp, review-and-cleanup. Codex reserves .artifacts/p2-next-seed.md.
Antigravity scope: server/tests/BrewBotApp.TestSupport/{Fixtures/Reads,
Postgres/Reads,ManifestGenerationCommand.cs,BrewBotApp.TestSupport.csproj}
and server/tests/BrewBotApp.Infrastructure.Tests/Postgres (fixture contracts
only), docs/superpowers/reports/2026-12-30-get-resources-antigravity.md.

## Goal
- Offline only. Extend session-analysis-v1 via a new closed profile
  equipment-resources-v1, not by editing existing fixture data or widening
  grants for existing roles. No provisioning/maintenance or DB traffic here.
  This will later support IAccountQueries, IEquipmentOccupancyQueries and
  IEquipmentMatchingQueries plus reservation event history.
- Keep pinned B migrations/schema, 36 predecessor table hashes/data, including
  ingredient_reference. Add user_settings, brew_equipment_use, reservation_event
  with deterministic valid, FK-consistent synthetic facts. Check predecessor
  data, schema constraints and real repositories. Include owner scope,
  default instrument/settings, occupied and free candidates, distinct active
  and released use if supported, event linked to existing reservation and
  operation. Design for focused assertions of real reads, document seed IDs.
- Follow SessionAnalysis offline pattern: independent expected data and
  ordered untracked SELECT-only live projections, canonical encoding, profile,
  source fingerprint, strict resolver, manifest command & embedded snapshot.
  Preserve old profile semantics. Regenerate only necessary source hashes
  via repo tooling, no manual hashes, no runtime auto-acceptance. Do not
  invalidate existing A/B settings or their data; no secrets.
- Behavioral RED before implementation: unsupported profile or missing facts;
  guard manifest membership, fixed data, encodings and mutation sensitivity,
  projection SQL, unknown IDs and existing profiles, meaningful negatives.
  Build final Release solution -m once; offline Infrastructure.Tests Release
  net10.0 --no-build --no-restore TRX with RunConfiguration.MaxCpuCount=0
  xUnit.MaxParallelThreads=0; verify style. Retain redacted RED/final logs,
  exit files, timings, CPU, counts and TRX in .artifacts/p2resources/.
  No stage/commit; honor STOP and stop commands/writes before RESULT.
