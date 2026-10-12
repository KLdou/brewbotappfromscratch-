# Persistent GET verification implementation plan

> **For agentic workers:** Follow the selected executor and single-writer rules in AGENTS.md.
> Use executing-plans for this bounded assignment; do not spawn additional workers, create
> worktrees or commit. Steps use checkbox syntax. Codex reviews the stopped result.

**Task family:** TEST-GET-01. Execute only on the matching file-mode READY assignment;
its mailbox pins the independently reviewed baseline and reconciled predecessor.

**Goal:** Make selected GET integration checks reuse an immutable PostgreSQL database,
with zero automatic persistence integration runs when neither schema nor user request requires them.

**Architecture:** Separate explicit provisioning, persistent reader fixtures and GET-only
tests from existing disposable persistence tests. Keep Application contracts unchanged.
Agents select named affected scenarios; no selected reads means no integration host or DB connection.

**Tech stack:** Existing .NET 10, EF Core 10.0.12, Npgsql/provider 10.0.3, xUnit 2.9.3,
VSTest adapter 4.0.0, PostgreSQL 18.6 and PowerShell 5.1+. No new package/version changes.

**Spec:** [persistent GET design](../specs/2026-10-11-persistent-get-tests-design.md).

## Global constraints and reconciliation

- The user's [targeted integration decision](../../decisions/2026-10-11-targeted-integration-tests.md)
  overrides old broad gates. This assignment authorizes initial database provisioning,
  not execution of unrelated INSERT/UPDATE/DELETE/round-trip suites.
- Root checkout `D:\Projects\brewbotappfromscratch`, branch `feat/application`; no commits/push.
- Do not begin while APP-CAN-01 is RUNNING. Codex first reconciles its stopped result,
  final shared IngredientIdentity/search names and any pending verification; the actual
  handoff supplies the reviewed baseline hash and explicitly identifies inherited work.
- Do not inspect another task's partial source or alter its live assignment. Preserve
  user AGENTS changes, old evidence, Unified read-only exports, unrelated review documents
  and transport recovery backups. No old application writes, imports or domain schema changes.
- Follow existing interfaces/constructor DI, braces/this/camelCase and pinned formatting rules.
- No automatic full test sweep, stale-lease scan, administrative connection or bootstrap
  in GET execution. Requested GET checks fail rather than skip if configuration is absent.
- Keep a separate persistent ownership registry. The disposable cleaner must never drop a
  ready read store. Names <=63 UTF-8 bytes; no global pool clearing or arbitrary target deletion.

## Exact path scope

Create:

- `server/tests/BrewBotApp.TestSupport/Postgres/Reads/ReadTestDatabaseSettings.cs`
- `server/tests/BrewBotApp.TestSupport/Postgres/Reads/ReadDatabaseIdentity.cs`
- `server/tests/BrewBotApp.TestSupport/Postgres/Reads/ReadDatabaseManifest.cs`
- `server/tests/BrewBotApp.TestSupport/Postgres/Reads/ReadDatabaseRegistry.cs`
- `server/tests/BrewBotApp.TestSupport/Postgres/Reads/IReadTestDatabase.cs`
- `server/tests/BrewBotApp.TestSupport/Postgres/Reads/ReadTestDatabase.cs`
- `server/tests/BrewBotApp.TestSupport/Postgres/Reads/IReadTestDatabaseProvisioner.cs`
- `server/tests/BrewBotApp.TestSupport/Postgres/Reads/ReadTestDatabaseProvisioner.cs`
- `server/tests/BrewBotApp.TestSupport/Fixtures/Reads/ReadFixtureIds.cs`
- `server/tests/BrewBotApp.TestSupport/Fixtures/Reads/ReadFixtureData.cs`
- `server/tests/BrewBotApp.TestSupport/Fixtures/Reads/read-fixtures.manifest.json`
- `server/tests/BrewBotApp.Get.IntegrationTests/BrewBotApp.Get.IntegrationTests.csproj`
- `server/tests/BrewBotApp.Get.IntegrationTests/packages.lock.json`
- `server/tests/BrewBotApp.Get.IntegrationTests/PersistentGetFixture.cs`
- `server/tests/BrewBotApp.Get.IntegrationTests/Queries/InventoryBalanceReadTests.cs`
- `server/tests/BrewBotApp.Get.IntegrationTests/Queries/InventoryPackageReadTests.cs`
- `server/tests/BrewBotApp.Get.IntegrationTests/Queries/InventoryReservationReadTests.cs`
- `server/tests/BrewBotApp.Get.IntegrationTests/Queries/CanonicalSearchReadTests.cs`
- `server/tests/BrewBotApp.Get.IntegrationTests/Queries/ReadCommandRecorder.cs`
- `server/tests/BrewBotApp.Infrastructure.Tests/Postgres/ReadTestDatabaseSettingsTests.cs`
- `server/tests/BrewBotApp.Infrastructure.Tests/Postgres/ReadDatabaseManifestTests.cs`
- `artifacts/reusable/get-test-scenarios.json`
- `artifacts/reusable/prepare-get-database.ps1`
- `artifacts/reusable/verify-get-queries.ps1`
- `artifacts/reusable/check-get-test-selection.ps1`
- assigned `docs/superpowers/reports/2026-10-11-persistent-get-tests-antigravity.md`.

Modify:

- `server/BrewBotApp.slnx` — add the read integration project.
- `server/tests/BrewBotApp.TestSupport/BrewBotApp.TestSupport.csproj` — manifest content only.
- `server/tests/BrewBotApp.TestSupport/Program.cs` — provision/refresh subcommands and composition root.
- `artifacts/reusable/verify-inventory-queries.ps1` — targeted default; explicit persistence mode.
- `artifacts/reusable/README.md`, `README.md`, `.env.example` — commands, prerequisites and retention.
- `scripts/verify-persistence.ps1` — require explicit UserRequested/SchemaChanged reason.

Read only: existing fixtures, PostgreSQL repository tests, owned lease/settings and
PostgresCatalogExporter. Preserve their source/semantics and existing disposable cleanup.
No changes to production source, migrations, DB map, packages/SDK versions or current tool cards.
If an essential expansion is demonstrated, report exact reason/path before editing it.

## Interfaces and command contract

Behavioral types use interfaces and constructor dependencies. Records/settings do not
need artificial interfaces; registry/canonical hashing may be static private utilities.

```csharp
public interface IReadTestDatabase : IAsyncDisposable
{
    NpgsqlDataSource DataSource { get; }
    Task<ReadDatabaseIdentity> ValidateAsync(CancellationToken cancellationToken = default);
}

public interface IReadTestDatabaseProvisioner
{
    Task<ReadDatabaseIdentity> PrepareAsync(
        bool refresh,
        CancellationToken cancellationToken = default
    );
}
```

`ReadDatabaseIdentity` contains Generation, DatabaseName, DatabaseOid, ReaderRoleName,
ReaderRoleOid, ServerIdentity, SchemaSha256 and FixtureSha256. It contains no credentials.
`ReadTestDatabaseSettings` parses read settings independently from administrative settings,
never exposes secrets in ToString/errors, and can be pure-tested using supplied strings.
Provisioner's constructor receives administrative settings, fixture/manifest expectations
and the exact local registry/settings paths; GET fixtures do not reference that provisioner.

CLI additions to TestSupport:

```text
prepare-get-database --settings-file <absolute ignored .env.get-tests.local>
prepare-get-database --settings-file <absolute ignored .env.get-tests.local> --refresh
```

Existing administrative env-file selection is used only by these commands. Reader
settings use `BREWBOT_TEST_READ_CONNECTION` and `BREWBOT_TEST_READ_GENERATION`.
Resolve paths within the primary checkout before writing local generated configuration.

Runner calls after implementation:

```powershell
# No read impact: exits without integration host, credential load or PostgreSQL connection.
powershell -NoProfile -File artifacts/reusable/verify-get-queries.ps1

# Explicit one-time preparation, separate from tests.
powershell -NoProfile -File artifacts/reusable/prepare-get-database.ps1 -EnvFile .env -NoBuild

# Only the affected GET scenarios; PowerShell invocation supports array parameters.
& ./artifacts/reusable/verify-get-queries.ps1 `
    -ReadEnvFile .env.get-tests.local `
    -Scenarios @('inventory.packages', 'inventory.reservations') -NoBuild

# Schema verification is explicitly selected; this command is not a routine GET gate.
powershell -NoProfile -File scripts/verify-persistence.ps1 -EnvFile .env -Reason SchemaChanged
```

The inventory wrapper gains `GetScenarios`, `ReadEnvFile` and `PersistenceReason`
(UserRequested/SchemaChanged). Without a persistence reason it does not load admin
configuration or execute old seeded PG classes. Preserve Baseline only with clearly
documented selection semantics; fail on conflicting modes rather than guessing.

## Steps

- [ ] **1. Reconcile names and write pure guard tests.** Read the spec and assigned baseline.
  Add source-only settings cases for missing, malformed, duplicate, placeholder, forbidden
  database names, wrong generation/role and secret-safe errors. Manifest cases compare
  schema/source changes, fixture changes, stable ordering and altered ownership/nonces.
  Observe a meaningful red failure for absent types/behavior with a focused unit command;
  do not run legacy PostgreSQL fixtures to obtain a red result.

  ```powershell
  dotnet test server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj `
      -c Release --filter 'FullyQualifiedName~ReadTestDatabaseSettingsTests|FullyQualifiedName~ReadDatabaseManifestTests' `
      -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0
  ```

- [ ] **2. Implement immutable fixtures and manifests.** Inventory the read assertions in
  the stopped baseline, assign stable semantic IDs and explicit dates, and create fixed
  synthetic owner-separated rows. Port all read cases listed in the design, including
  true alias ambiguity and stored/canonical/planned-kind mismatches. Keep expected values
  independent from the queries under test. Generate IDs deterministically from fixed
  semantic keys, never Guid.NewGuid in fixture content; ownership generation stays random.
  Build a versioned manifest with ordered migration/source hashes, normalized actual brew
  catalog digest, and ordered per-table content counts/digests. Seeding alone is not schema
  verification: reconcile the initial structural manifest with existing accepted schema
  evidence/contracts before fixing its expected digest in source.

- [ ] **3. Implement explicit owned provisioning.** Use the exact bbget/bbgetr generation
  names and separate registry/stage journal. Refuse existing unrecognized targets.
  Apply migrations and seed only during this command, with migration/seed/ACL timings.
  Grant only the described reader rights and record a read-only database ownership marker.
  If stable server identity needs pg_control_system(), grant EXECUTE on that specific
  read-only built-in function rather than adding a monitoring/admin role membership.
  Validate all rights/identity and fixture/schema hashes using SELECT. Publish the ignored
  settings file atomically only after successful validation, without printing credentials.
  Matching preparation is a no-op; stale preparation requires Refresh, which creates a
  new generation. Preserve old ready generations; independently attempt cleanup of only
  verified unfinished generation resources after failure. Implement recovery for unfinished
  own stages so a killed provisioning process does not require an unsafe manual sweep.

- [ ] **4. Implement read-only fixture/preflight.** Parse only read settings, check actual
  server/database/OIDs/marker/permissions and drift using SELECT, and expose NpgsqlDataSource.
  Do not call TestDatabaseSettings.Load, OwnedDatabaseLease.CreateAsync, migrations, seeding
  or SchemaCatalogVerifier (which creates a reference schema) from this path. Reuse the
  read-only PostgresCatalogExporter and compare manifests without DDL. Dispose own pools
  only. The new test fixture uses this data source with the existing scoped composition
  root and typed Application/repository interfaces. No per-method context writes/reset.

- [ ] **5. Add meaningful GET-only tests with traits.** Implement all five scenario IDs,
  stable paging/query-count/empty-tracker and ownership assertions from the design.
  Method setup constructs parameters/actors only; fixture data already exists. Use class
  fixtures without adding collection locks or fixed parallelism caps. Multiple classes
  share immutable database content and may have independent reader pools. Query recorder
  captures sync/async reader/scalar/nonquery paths and checks no mutation command was
  issued, separately from preflight SELECTs. Do not weaken exact query-count expectations.

  ```csharp
  [Fact]
  [Trait("GetScenario", "inventory.packages")]
  public async Task Package_card_is_scoped_to_the_trusted_owner()
  {
      var queries = fixture.PackageQueriesFor(ReadFixtureIds.OwnerA);
      var foreign = await queries.GetPackageAsync(new InventoryPackageQuery(ReadFixtureIds.OwnerBPackage));
      Assert.False(foreign.IsSuccess);
      Assert.Equal(QueryFailureKind.NotFound, foreign.Error!.Kind);
  }
  ```

  Import the existing Inventory.Models.Queries and Common.Queries namespaces. This
  example uses the accepted GetPackageAsync/query-result contract; preserve it.
  The fixture helper `PackageQueriesFor(Guid)` must construct a real request scope/actor;
  it must never pass an owner ID supplied by a tool argument as the trusted actor.

- [ ] **6. Implement explicit selection and timings.** Add the JSON catalog with the
  five exact trait values and the expected fully qualified test method names for each ID.
  Cross-scenario methods may appear in more than one catalog entry. New GET runner validates selection before configuration/build,
  skips integration entirely for an empty list, builds once unless NoBuild is requested,
  and runs the read project with an OR filter composed only from catalog values.
  Inspect TRX identities/actual coverage for every selected ID; no tests or a missing
  requested scenario is a nonzero exit. Record separate timings and redact errors/logs.
  Add the pure PowerShell selection check for empty, unknown, blank, duplicate, mixed
  valid IDs, missing discovery and no wildcard injection; these checks must not open PG.
  Update existing wrappers to stop old automatic PG execution and require a recorded
  persistence reason. Do not run the persistence wrapper in this task.

- [ ] **7. Update usage and perform final checks.** Document explicit setup/refresh,
  read credentials, all scenario IDs, stale-generation behavior, conditional integration
  policy and intentionally retained database lifecycle. Provide commands for current
  inventory/common/detailed/package/reservation/alias use and deferred write checks.
  Synchronize README, reusable tooling README and env example without real credentials.
  Then run style and one final build:

  ```powershell
  dotnet tool restore
  dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore
  dotnet csharpier format .
  powershell -NoProfile -File scripts/check-code-style.ps1
  dotnet build server/BrewBotApp.slnx -c Release -m
  ```

  After that build, run the affected pure Infrastructure tests and the new GET project
  with net10.0 --no-build --no-restore, keeping independent projects parallel and flags
  RunConfiguration.MaxCpuCount=0 / xUnit.MaxParallelThreads=0. First prepare the database
  explicitly with NoBuild; then select all five GET scenarios once. Measure provision,
  preflight, each selected host and total independently. Record actual worker CPUs.

- [ ] **8. Prove persistence, narrow selection and fail-fast without mutation.** Run
  inventory.packages a second time with NoBuild and prove same database OID/generation,
  unchanged hashes, only selected scenario methods and zero provisioning/DDL/DML. This
  second run is a specifically authorized performance experiment. Run the no-selection
  command and pure selection checker without PG settings; both must open zero DB
  connections. Missing/placeholder/wrong-generation read config must fail selected GET
  verification rather than skip/fall back. A temporary local copy of read settings with
  a stale expected marker tests rejection without modifying the persistent database.
  Check drift guards with pure manifest cases, not live fixture corruption. Validate
  denied write/DDL/TEMP privileges through SELECT has_*_privilege and role/catalog checks;
  do not execute actual mutation probes or old write suites for this proof.

- [ ] **9. Stopped report and handoff.** Run git diff --check, inspect actual TRX/selection/
  timings and stage/cleanup reports. Remove step-owned unused temporary resources;
  retain the ready persistent database, local secret settings, ownership registry and
  required acceptance evidence with explicit reasons. Record that unrelated integration
  suites were not selected by this policy. Full report includes files, exact commands,
  exits, counts, CPU/concurrency, elapsed, observed performance, recovery/retention and
  limitations. Stop all task commands/writes before publishing RESULT, then scripted wait.

## Codex acceptance and queued work

Codex reviews only stopped source, checks command selection/ACLs/preflight and actual
evidence, then runs only the necessary targeted GET/unit checks for any unresolved concern.
Do not rerun passing mutating suites. Commit reviewed files only and record the hash.
No main merge without user final feature acceptance; no push.

The user's prior two independent gpt-6.1-sol Application reviews and Unified dictionary
transfer remain authorized. This infrastructure work must not silently cancel them.
Reviewers inspect immutable source and do not start builds/DB checks while Gemini writes.

## Codex review status — 2026-10-11

Initial RESULT was reviewed and not accepted. Checklist items are reopened because lifecycle,
identity/ACL, manifest, coverage and evidence requirements remain incomplete. See
[Codex findings](../reports/2026-10-11-persistent-get-tests-codex.md) and
[correction round 1](2026-10-11-persistent-get-tests-c1.md). Existing passing GET executions
remain historical evidence; they do not close these missing guards.

## Final disposition — 2026-10-12

Accepted after stopped C2/C3 review and a trivial Codex OID-retention guard correction.
See [independent acceptance](../reports/2026-10-12-persistent-get-tests-acceptance-codex.md)
for actual test counts, catalog identities, historical evidence limitations and cleanup.
The reopened checklist above records the initial review, not the final implementation state.
