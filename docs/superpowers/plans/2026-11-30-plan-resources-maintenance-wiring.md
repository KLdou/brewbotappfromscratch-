# PREP-PLAN-RESOURCES-01F — maintenance updater and CLI

**Goal** — add the runnable recovery-aware resource-fixture command and exact plan-detail fixture assertions for both profiles.

**Architecture** — use the existing `BrewPlanReadFixtureUpdater` and reader gate for both closed transitions. Compose the updater at the TestSupport CLI entry point with the matching recovery store and insert factory. Use the selected target profile for full locked inventory, and the selected source or target profile for fresh reader proof.

**Stack** — pinned .NET SDK 10.0.401, EF Core 10.0.12, Npgsql 10.0.3 and xUnit 2.9.3. Work in the primary checkout on `feat/application` with baseline `0fce0d288b55ae2cb010ffc15bab2f0940de959e`.

[Resource design and rollout](../specs/2026-10-15-brew-plan-resources-design.md#verified-fixture-gap-and-rollout) · [Accepted transition recovery](../reports/2026-11-30-plan-resources-transition-recovery-acceptance-codex.md) · [Existing maintenance lifecycle](2026-10-14-brew-plan-fixture-maintenance.md#database-lifecycle) · [Targeted test policy](../../decisions/2026-10-11-targeted-integration-tests.md)

## Preconditions and boundaries

Use the new-project requirements sections 35–39 and 51–54, fresh-start and viewer decisions,
accepted fixture data/profile/batch and `01E` definitions. Preserve both accepted manifests,
source fingerprints, recovery record format, default entry points and existing fixtures.
Do not change the schema, migrations, Application, runtime tool cards or source data.
Preparation authorizes no maintenance execution, role/grant changes, row changes, DB provisioning,
fixture generation, admin connection, actual settings or registry writes. A real maintenance
command and settings target must be reviewed and authorized separately after this step.
Preserve `AGENTS.md`, untracked local work and protected adjacent evidence. Stop on `STOP`.

## Command and composition

- Keep `update-brew-plan-get-fixtures` for the `Legacy` transition. Add
  `update-brew-plan-resources-get-fixtures` for `Resources`. Both use the existing flags
  `--settings-file`, `--env-file`, `--evidence-directory`, optional `--registry-dir`, and
  `--recover`. Required missing/blank values, duplicate or unknown flags return `2` before
  any configuration read or updater creation. Preserve the repository-owned default registry
  guard. Runtime failures return `1` with a fixed description and exception type only. Success
  returns `0` and the established safe operation metadata. Update usage help.
- Make `Program.Main(string[] args)` internal for the existing friend test assembly and keep it
  as the entry point. Use `Program.RunBrewPlanMaintenanceAsync(string[] args,
  Func<BrewPlanFixtureTransitionDefinition, IBrewPlanReadFixtureUpdater> createUpdater)` as its
  shared BrewPlan path. Resolve only the two exact command names. Pass only the selected singleton
  to the factory. Reject invalid input before invoking it. The production factory calls
  `BrewPlanReadFixtureUpdater.CreateForTransition(definition)`.
- `CreateForTransition` pairs `Legacy` with `BrewPlanFixtureBatchFactory` and `Resources`
  with `BrewPlanResourcesFixtureBatchFactory`. Use `BrewPlanFixtureRecoveryStore(definition)`
  and matching updater selection. Keep the existing public updater constructor as Legacy.
  The resources concrete factory may implement both existing factory interfaces. Keep the
  interfaces and accepted factory behavior unchanged.
- The updater uses `CreateBatch()`, `GetTransitionTableNames()` and `CreateGrantSql()` internally.
  These also support disconnected tests of the actual composition. The table set is the full
  target manifest, exactly 18 in Legacy and 22 in Resources. Grant SQL names only the
  definition's added tables and the pinned reader, with trusted identifiers quoted. Use
  `GRANT SELECT ON TABLE "brew"."<table>", ... TO "<pinned reader>"` with definition order.
  Use these same helpers in the real normal/recovery paths, so a passing composition test
  protects the production wiring.

## Database invariants in the prepared code

1. Keep explicit file loading, safe paths, lifecycle lock, STOP and marker checks. Match fixed
   and current manifests and selected source identity. Require exact generation/name/role,
   independent OIDs/server/nonce, Ready registry and pinned schema. Validate the matching
   recovery record and saved settings before DB access. Keep incompatible markers refused.
2. Normal Resources preparation proves the source profile through the fresh isolated reader
   and absence of effective SELECT on all four added tables before writing immutable images
   or disabling LOGIN. Keep the legacy normal behavior. Reuse the reader gate, fresh fallback
   restoration, and competing-session checks. Never terminate connections or clear global pools.
3. Use one serializable transaction with existing bounded timeouts and ACCESS EXCLUSIVE locks
   on all selected target tables. Under the lock, full inventory uses the target profile and
   selected classifier. For Resources, the exact baseline is `brew-plan-v1` plus four empty
   resource tables, the exact candidate is `brew-plan-resources-v1`. Unexpected rows, changed
   old facts, mixed or incomplete states refuse mutation and retain recovery evidence. Verify
   absence of all new effective SELECT privileges in the locked Resources baseline, and
   presence after applying the pinned grants inside the transaction.
4. Execute only the accepted transaction-bound batch on normal update. Check one affected row
   per command and exact count (Legacy 48, Resources 28). Ensure immediate constraints, exact
   full candidate facts, matching ACLs and one commit. Recovery classifies under the same
   locks and never calls the batch or grant execution. For Resources recovery, the observed
   locked state and added SELECT grants must agree on baseline or candidate.
5. Restore reader LOGIN through the existing independently checked path. Prove the selected
   profile and actual role/read-only ACL using the fresh reader before metadata publication.
   Normal and candidate recovery prove the exact candidate. Baseline recovery proves the
   selected source and absence of all added SELECT grants. Publish the matching immutable
   images, validate completion, then remove the marker. Publication/commit ambiguity or
   failed fresh reader proof leaves the marker and yields failure without claiming success.

## Codex tests and RED preparation

- Add `server/tests/BrewBotApp.Infrastructure.Tests/Postgres/BrewPlanResourcesMaintenanceWiringTests.cs`.
  Cover actual CLI entry, exact transition and option forwarding including `--recover`, input
  faults without updater construction, and real disconnected batch/table/grant composition for
  both profiles. Compile against minimal legacy/no-op scaffolds and confirm behavioral RED.
- Update exact ID expectations in
  `server/tests/BrewBotApp.Get.IntegrationTests/Queries/BrewPlanDetailReadTests.cs` only in
  P2/R2, P2/R3, P3/R5 and P8/R10. Obtain the profile from the fixture identity validated by
  preflight. Appended IDs in that order are resource I1, I2/I3, I4 and I5. Preserve the full
  legacy sequences and exact total order. Keep existing method names, SQL limits, details,
  method catalogue, other tests and fixture source unchanged.
- Evidence goes in `docs/superpowers/reports/2026-11-30-plan-resources-maintenance-wiring-red-codex.md`.
  Retain command logs in the ignored step directory until acceptance. Freeze both test files.

## Antigravity assignment and allowlist

Implement the contracts above. Write only these paths, preserving Codex frozen tests.

- `server/tests/BrewBotApp.TestSupport/Program.cs`
- `server/tests/BrewBotApp.TestSupport/Postgres/Reads/BrewPlanReadFixtureUpdater.cs`
- `server/tests/BrewBotApp.TestSupport/Postgres/Reads/BrewPlanResourcesFixtureBatchFactory.cs`
- Optional `server/tests/BrewBotApp.Infrastructure.Tests/Postgres/BrewPlanResourcesMaintenanceAdditionalTests.cs`
- New `server/tests/BrewBotApp.TestSupport/Fixtures/Reads/BrewPlanResourcesMaintenance.md` with the maintenance/recovery contract, prerequisites and exact invocation shape
- `docs/superpowers/reports/2026-11-30-plan-resources-maintenance-wiring-antigravity.md`

Run the sequence below, checking output of each command. Run the two test projects concurrently
after the build. `plans.detail` is selected because its exact expectations change. It must
use the existing SELECT-only persistent `brew-plan-v1` store. Set both `BREWBOT_TEST_READ_ENV_FILE`
and `BREWBOT_TEST_GET_ENV_FILE` explicitly to the repository's existing ignored `.env.get-tests.local`
for the GET test process only. Leave the actual file untouched. No fixture write/provisioning or
fallback. Check that no process or user connection, generation or fixture profile override is set
before using the explicit file. The new-profile GET branch and all live maintenance wiring remain pending actual controlled
rollout. No broad GET, mutating, PostgreSQL persistence or round-trip integration suite.

```powershell
dotnet tool restore
dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore
dotnet csharpier format .
powershell -NoProfile -NonInteractive -File scripts/check-code-style.ps1
dotnet build server/BrewBotApp.slnx -c Release --no-restore -m
dotnet test server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj -c Release -f net10.0 --no-build --no-restore --filter 'FullyQualifiedName~BrewPlanResources|FullyQualifiedName~BrewPlanFixtureMaintenance|FullyQualifiedName~BrewPlanFixtureRecoveryStoreTests|FullyQualifiedName~BrewPlanFixtureReaderGateTests|FullyQualifiedName~BrewPlanFixtureBatchFactoryTests' -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0
dotnet test server/tests/BrewBotApp.Get.IntegrationTests/BrewBotApp.Get.IntegrationTests.csproj -c Release -f net10.0 --no-build --no-restore --filter 'GetScenario=plans.detail' -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0
git diff --check
```

Record CPU count, concurrency, wall times, exit codes, test results, PostgreSQL reader preflight
for selected GET, redactions, limitations and cleanup. Use `.artifacts/plan-resources-maintenance-wiring-antigravity/`
for raw evidence. For new library documentation questions, use Context7 first, check package pins
and record the actual lookup or limitation. Stop all task writes and commands before `RESULT`.
Do not commit, push, merge or run worker agents. The family has used two correction rounds.

## Acceptance

- [x] Codex verifies actual RED and validates changed exact GET assertions on the old profile.
  [RED and read-only GET report](../reports/2026-11-30-plan-resources-maintenance-wiring-red-codex.md)
- [x] Antigravity returns the stopped report and evidence through the file protocol.
- [x] Codex independently reviews the normal and recovery paths and tests, verifies gates, and
  removes verified step-owned evidence. [Correction plan](2026-11-30-plan-resources-maintenance-wiring-c1.md) · [Acceptance](../reports/2026-11-30-plan-resources-maintenance-wiring-acceptance-codex.md)
- Record the focused commit hash in the mailbox and present the concrete operation for separate
  database authorization.
