# P2-GET-TARGET-10 — pin legacy GET creation to its profile

Antigravity/file on primary feat/application 29668f6. Codex owns acceptance, register,
docs and commits. Read AGENTS, handoff, test-first, architecture, csharp, database,
verification and review rules. Context7 first for dependency docs. No DB access,
provisioning, refresh, lifecycle commands, credentials, staging, commits or P3.

## Validate independently
10.3 ExternalReview/brewbot-review-0257bd5181e3.md:31 (design), 12.2
ExternalReview/brewbot-review-f9e07a4de539.md:21 (implementation). Check both SHA
and HEAD. Differentiate Program.cs prepare-get-database (legacy one migration, both
manifest and fallback), current ActualResult/SessionAnalysis two-migration seedAction
profiles and reuse of existing databases. RED before production; report if disproved.

## Contract
- Fresh generation only: use trusted legacy profile's exact InitialFullSchema target
  for legacy seed; no unbounded latest migration there. Current custom profiles
  require exact full assembly chain as today. Reject incompatible/mixed lists and
  structural schema before migrating, verify applied list exactly before seeding on
  both routes. No arbitrary target, downgrade of existing databases, loosening identity,
  hash, ACL, cleanup or preflight checks. Do not change reuse, live data, schema,
  migrations, manifests, fixture data or profile fingerprints.
- Test real production decision and Npgsql generated SQL offline (legacy excludes second
  migration and current includes it, reject mismatched profiles and applied lists).
  Verify seed uses only legacy columns. Add an owned disposable integration test for
  production migration path + legacy ReadFixtureData.SeedAsync and verification of
  applied migrations and live table fingerprints, using existing owned lease patterns,
  compile only. Do not run mutating suites yourself. Report any remaining gaps.
- Check whether migrationSourceSha256 is stored or calculated at live preflight:
  report evidence only, no extra changes.

## Allowed changes
- server/tests/BrewBotApp.TestSupport/Postgres/Reads/ReadTestDatabaseProvisioner.cs
- server/tests/BrewBotApp.TestSupport/Postgres/Reads/ReadProvisioningMigrationTarget.cs if needed
- server/tests/BrewBotApp.Infrastructure.Tests/Postgres/ReadProvisioningMigrationTargetTests.cs
- server/tests/BrewBotApp.Postgres.IntegrationTests/Schema/ReadProvisioningMigrationTests.cs
- docs/superpowers/reports/2026-12-28-get-profile-migration-target-antigravity.md with verdicts,
  commands, timings, CPU, totals, files, cleanup and limitations.

## Gates from root; unique retry dirs and retain evidence
    ./scripts/run-task-gates.ps1 -OutDir .artifacts/get103/red -Phase red -SkipFull -FocusedProject infra -FocusedFilter 'FullyQualifiedName~ReadProvisioningMigrationTargetTests'
    ./scripts/run-task-gates.ps1 -OutDir .artifacts/get103/final -Phase final -FocusedProject infra -FocusedFilter 'FullyQualifiedName~ReadProvisioningMigrationTargetTests|FullyQualifiedName~ReadFixtureProfile'
Full offline Application and Infrastructure. Style at pre-commit only. Stop commands and writes.
Publish RESULT including result.report_path equal to top-level absolute report_path, lowercase
completed, message, Boolean tests_final and commands_stopped. Remove own lock; scripted wait.


## Codex correction 1 — P2-GET-TARGET-10-C1 (base unchanged)
Preserve Program fallback when no default file exists. For baseline validate using
the two pinned constants and exact assembly prefix; do NOT load a disk manifest.
Keep trusted current manifest checks intact. Add behavioral RED for true absence
(e.g. injectable loader throwing if invoked on baseline or isolated child; no moving
shared files or changing cwd). Same allowed scope; check for similar dependencies
on fresh path. Run focused RED and full final as above under get103/red3 and
get103/final3 (unique retries). No DB. Append correction evidence; publish RESULT
only after all writes and commands stop then wait.
