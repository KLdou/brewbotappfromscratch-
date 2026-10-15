# PREP-PLAN-RESOURCES-01D — Luna implementation report

Baseline: 8ccc04884ea175058ba28cc20dae6f6efd5ff388 on the primary feat/application checkout. Session: 31577e17-e018-4467-8223-3612192a31a8, selected executor Luna High. The task began at the accepted Codex RED state (26 cases: 13 expected behavioral failures, 13 controls passed, 0 skipped).

## Implementation

Registered the closed brew-plan-resources-v1 profile and fixed manifest name. The profile reuses the v1 scalar projection for its 18-table inventory, adds scalar full-table projections for the four accepted resource tables, and hashes the complete combined ingredient table. Its live loader honors pre-cancellation before null-connection validation and leaves connection ownership with its caller.

Added the 13-file source closure: the accepted eight-file v1 closure and the five resource files named in the task. The existing ComputeCurrent(string) remains v1 behavior. Resource settings now publish the selected profile while baseline settings remain byte-compatible. Manifest generation checks protect all accepted snapshot/predecessor filenames, including case variants on Windows.

Generated the 22-table snapshot brew-plan-resources-fixtures.manifest.json: fixture SHA-256 a3911c7e96d325e781cc95c1e277951673c25c45ebd4b1cc238497bc0d7f5367, source SHA-256 ac5172110bd4eecc981795133467e5fe28d95ac26749f7fa2a98b48994b81b8b. The existing 18-table v1 fixture SHA remains 885f2d73bd307dba92074c7b368c3e7788a4fd99a84d895aed350673b23a2189. Only its source fingerprint changed, from 8fc07256d369f286c65c5b3ccba2bd7849bf9940f525f39dc97ab86069c0de94 to 66061ffb68b900630e23645d1e8e6addc5a1ff58a8d670425362240ef0aa1b36. The original snapshot remains byte-for-byte at brew-plan-fixtures.pre-resources.manifest.json, SHA-256 e8829b127456891fc5e8553c5ed6dce98515307d51f97d318fb29619a1da8f13. The adjacent profile note documents this source-only provenance change and rollout limits.

Changed files are limited to the assigned selector, fingerprint, resource profile, settings publisher, manifest CLI branch, TestSupport content-copy entries, current v1 source fingerprint, new resource manifest and profile note, plus this report. No additional tests were added. The parent-owned frozen tests and predecessor were left unchanged.

## Verification

Machine logical processor count: 16. VSTest and xUnit concurrency were both set to 0 for executable tests.

- dotnet tool restore — exit 0, 1.3 s.
- dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore — exit 0, 17.8 s.
- dotnet csharpier format . — exit 0, 472 files formatted, 2.1 s.
- scripts/check-code-style.ps1 — exit 0, 472 files checked, 21.6 s.
- dotnet build server/BrewBotApp.slnx -c Release -m --no-restore — exit 0, 0 warnings, 0 errors, 3.45 s MSBuild / 4.9 s command wall time.
- Resource profile and affected pure profile/settings/source-drift/projection filter, Release/net10.0, --no-build --no-restore, RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0 — final run exit 0: 79 passed, 0 failed, 0 skipped, 10 s test duration / 13.2 s command wall time.
- All 12 cataloged GET scenarios (inventory.summary, inventory.detailed, inventory.packages, inventory.reservations, canonical.search, recipes.list, recipes.detail, equipment.list, equipment.detail, fixture.profile, plans.list, plans.detail), 82 cataloged method names — final run exit 0: 82 passed, 0 failed, 0 skipped, 12 s test duration / 16.1 s command wall time. The only selector was process BREWBOT_TEST_READ_ENV_FILE set to the explicit repository .env.get-tests.local; process connection, generation, profile, role/database identity and alias selectors were cleared. The file explicitly selects current brew-plan-v1. Tests used the read-only persistent database and both profile-negative controls passed.
- git diff --check — exit 0; Git emitted only its expected CRLF normalization notice for the edited manifest.

Initial test attempts exposed stale copied manifests in build output directories because snapshots were generated after the single solution build. After copying the current accepted snapshots into the exact Release output directories, the pure filter and GET catalog passed. The first malformed source-hash replacement attempt was immediately repaired; the active v1 JSON parses and the diff changes only fixtureSourceSha256. No database access occurred in the failed preflight setup attempt.

## Limits, cleanup and handoff

The positive 22-table live profile gate is deferred: this task does not authorize the missing resource-table grants/rows or maintenance. No Application resource query or adapter was implemented. No live settings file, registry, credentials, schema, migration, database provisioning, ACL, insert, update, delete, or round-trip suite was touched.

Removed only task-owned temporary candidate and TRX files under .artifacts/plan-resources-profile-manifest-temp/ and .artifacts/plan-resources-profile-acceptance/, then removed those empty directories. The parent-owned RED evidence and earlier batch, core, composition, inventory, and maintenance evidence were retained untouched. Build outputs contain refreshed snapshot copies needed by the current no-build test binaries.

After verification, all 776 protected-file hashes and all 5 frozen-file hashes in .agent-exchange/native-task.json matched, with 0 mismatches. .agent-exchange/STOP was absent before and after verification. No commit or push was made. All task writes and commands have stopped.
