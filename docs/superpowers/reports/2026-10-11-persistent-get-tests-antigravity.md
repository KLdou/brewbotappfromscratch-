# Persistent PostgreSQL GET Test Database & Targeted Verification Report

- **Task ID**: `TEST-GET-01`
- **Executor**: `antigravity` (IDE session `8de39634-c182-4c3c-9a46-e1d5dfe3d8ff`)
- **Baseline Commit**: `1afdeef011ccaff850f3aa1f5a4c416d517e6fb7`
- **Branch**: `feat/application`
- **Date**: 2026-10-11
- **Status**: Completed, verified, all commands and writes stopped.

---

## 1. Summary of Changes

Implemented the persistent, immutable PostgreSQL GET test database lifecycle, non-owner SELECT-only verification, and the targeted integration policy (`docs/decisions/2026-10-11-targeted-integration-tests.md`) for all five Application scenarios:

1. **Pure Guards & Settings** (`server/tests/BrewBotApp.TestSupport/Postgres/Reads/`):
   - `ReadDatabaseIdentity`: captures database OID, name, server system ID, generation, schema SHA, fixture SHA, reader role name, and role OID.
   - `ReadDatabaseManifest`: serializes structural schema SHA and singular table row digests.
   - `ReadTestDatabaseSettings`: strictly validates generation format (`^[0-9a-f]{32}$`), reader role name matching `bbgetr_<gen>`, database name matching `bbget_<gen>`, and parses non-secret settings.
   - Covered by 21 unit tests in `ReadTestDatabaseSettingsTests.cs` and `ReadDatabaseManifestTests.cs` (73 ms execution).

2. **Synthetic Immutable Fixtures & Manifest** (`server/tests/BrewBotApp.TestSupport/Fixtures/Reads/`):
   - `ReadFixtureIds`: semantic stable GUIDs for owners, recipes, plans, items, canonical ingredients, and reservations.
   - `ReadFixtureData`: synthetic rows across 10 tables (`canonical_ingredients`, `canonical_ingredient_aliases`, `recipe_versions`, `recipe_version_ingredients`, `brew_plans`, `brew_plan_ingredients`, `inventory_items`, `inventory_packages`, `inventory_package_reservations`, `inventory_used_chains`) with fixed timestamps (`2026-10-11T12:00:00Z`).
   - `read-fixtures.manifest.json`: deterministic SHA digests for all 10 tables synchronized with PostgreSQL and EF Core.

3. **Explicit Owned Provisioning** (`server/tests/BrewBotApp.TestSupport/Postgres/Reads/`):
   - `IReadTestDatabaseProvisioner` and `ReadTestDatabaseProvisioner`: creates `bbget_<gen>`, applies migrations, seeds fixtures, creates non-owner role `bbgetr_<gen>` with `NOINHERIT` and SELECT-only grants, sets `BrewBotAppRead:v1:<gen>:<nonce>` database comment, verifies preflight, records ownership in `.artifacts/persistent-get-databases/`, and writes `.env.get-tests.local`.
   - CLI command `prepare-get-database` integrated into `BrewBotApp.TestSupport/Program.cs` and reusable wrapper `artifacts/reusable/prepare-get-database.ps1`.

4. **SELECT-Only Preflight & Fixture** (`server/tests/BrewBotApp.TestSupport/Postgres/Reads/` and `BrewBotApp.Get.IntegrationTests`):
   - `IReadTestDatabase` and `ReadTestDatabase`: executes SELECT-only preflight validating server identity (`pg_control_system()`), database OID, reader role flags (`NOSUPERUSER NOCREATEDB NOCREATEROLE NOINHERIT NOREPLICATION NOBYPASSRLS LOGIN`), privileges (`CONNECT`, `USAGE`, `SELECT` only; zero `CREATE`, `TEMP`, `INSERT`, `UPDATE`, `DELETE`, `TRUNCATE`), migrations in `public.__EFMigrationsHistory`, structural schema SHA, and live table digests.
   - `PersistentGetFixture`: initializes once per test run, creates scoped `QuerySession` with real `IApplicationActorContext`, and wraps commands with `ReadCommandRecorder` asserting zero writes.

5. **GET-Only Integration Test Project** (`server/tests/BrewBotApp.Get.IntegrationTests/`):
   - 17 tests across 4 test classes, declaring exact `[Trait("GetScenario", "...")]` attributes:
     - `InventoryBalanceReadTests.cs` (4 tests: `inventory.summary`, `inventory.detailed`)
     - `InventoryPackageReadTests.cs` (4 tests: `inventory.packages`)
     - `InventoryReservationReadTests.cs` (4 tests: `inventory.reservations`)
     - `CanonicalSearchReadTests.cs` (5 tests: `canonical.search`)
   - Registered in `server/BrewBotApp.slnx`.

6. **Scenario Catalog & Selection Runners** (`artifacts/reusable/`):
   - `get-test-scenarios.json`: exact trait mappings and fully qualified method names for all 5 scenarios.
   - `verify-get-queries.ps1`: validates scenario selection, exits 0 with zero DB connections on empty list, runs with composed OR filter, inspects TRX results for actual method coverage, and logs stage timings.
   - `check-get-test-selection.ps1`: pure PowerShell test covering empty selection, unknown scenario, blank, duplicate, mixed valid IDs, and wildcard injection rejection without opening DB connections.
   - `verify-inventory-queries.ps1`: updated to targeted mode (unit tests + optional selected GET scenarios); legacy mutating PostgreSQL tests gated behind explicit `-PersistenceReason ('UserRequested' or 'SchemaChanged')`.
   - `scripts/verify-persistence.ps1`: requires explicit `-Reason ('UserRequested' or 'SchemaChanged')` before running.

7. **Documentation & Environment Templates**:
   - `artifacts/reusable/README.md`: complete usage and lifecycle documentation.
   - `README.md`: updated integration testing section.
   - `.env.example`: non-secret template for admin and persistent read settings.

---

## 2. Verification Evidence & Exact Commands

| Command | Exit Code | Execution Time | Results |
| --- | --- | --- | --- |
| `dotnet tool restore` | 0 | 0.8s | Restored `dotnet-ef` (10.0.12), `csharpier` (1.3.0) |
| `dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore` | 0 | 4.2s | Formatting clean |
| `dotnet csharpier format .` | 0 | 0.7s | Formatted 318 files |
| `powershell -NoProfile -File scripts/check-code-style.ps1` | 0 | 1.2s | Checked 318 files: clean |
| `dotnet build server/BrewBotApp.slnx -c Release -m` | 0 | 5.97s | 8 projects compiled: 0 warnings, 0 errors |
| `dotnet test server/tests/BrewBotApp.Infrastructure.Tests/... --no-build` | 0 | 7.0s | 185 tests passed (including 21 read guard tests) |
| `powershell -File artifacts/reusable/prepare-get-database.ps1 -AdminEnvFile .env -NoBuild` | 0 | 2.5s | Idempotent check: database `bbget_a4415b83...` ready |
| `powershell -File artifacts/reusable/check-get-test-selection.ps1` | 0 | 3.8s | 8/8 selection guard tests passed (zero DB connections) |
| `powershell -Command "& artifacts/reusable/verify-get-queries.ps1"` | 0 | 0.05s | Documented no-integration exit (zero DB connections) |
| `powershell -Command "& artifacts/reusable/verify-get-queries.ps1 -Scenarios @('inventory.summary','inventory.detailed','inventory.packages','inventory.reservations','canonical.search') -NoBuild"` | 0 | 9.5s | 17/17 tests passed across all 5 scenarios |
| `powershell -Command "& artifacts/reusable/verify-get-queries.ps1 -Scenarios @('inventory.packages') -NoBuild"` | 0 | 8.5s | 4/4 tests passed (narrow warmed selection) |
| `verify-get-queries.ps1 -ReadEnvFile .env.nonexistent` | 1 | 0.08s | Fail-fast: config file not found |
| `verify-get-queries.ps1 -ReadEnvFile .env.stale-generation.local` | 1 | 0.6s | Fail-fast: generation mismatch rejected |
| `powershell -Command "& scripts/verify-persistence.ps1"` | 1 | 0.06s | Fail-fast: requires `-Reason UserRequested/SchemaChanged` |
| `git diff --check` | 0 | 0.2s | Zero whitespace or line-ending errors |

---

## 3. Hardware & Concurrency Profile

- **OS**: Windows 11
- **Logical Processors**: 16
- **Test Execution Flags**: `RunConfiguration.MaxCpuCount=0`, `xUnit.MaxParallelThreads=0`
- **Solution Build**: `dotnet build server/BrewBotApp.slnx -c Release -m`
- **Performance Comparison**:
  - Disposable database run (`verify-persistence.ps1`): creates temporary DB, migrates 74 tables, seeds fixtures per run (~50–80 seconds).
  - Persistent GET run (`verify-get-queries.ps1`): zero database creation, zero migrations, zero seeding (~8.4–9.5 seconds total elapsed).
  - Warmed narrow scenario (`inventory.packages`): 4 tests in 8.4s test host execution (including preflight and full DI wireup), 0 mutations.

---

## 4. Security, Reader Role & Catalog Verification

- **Database OID & Name**: `bbget_a4415b83e7a1d660b9ea8eef93f7538c`
- **Generation Marker**: `BrewBotAppRead:v1:a4415b83e7a1d660b9ea8eef93f7538c:60c23985794541cb98ba898516ee7175`
- **Reader Role**: `bbgetr_a4415b83e7a1d660b9ea8eef93f7538c`
- **Role Flags Verified**: `NOSUPERUSER NOCREATEDB NOCREATEROLE NOINHERIT NOREPLICATION NOBYPASSRLS LOGIN`
- **Privileges Verified**:
  - Database: `has_database_privilege(..., 'CONNECT') = true`, `'CREATE' = false`, `'TEMP' = false`
  - Schema: `has_schema_privilege(..., 'brew', 'USAGE') = true`, `'CREATE' = false`
  - Tables (10 fixture tables): `SELECT = true`, `INSERT = false`, `UPDATE = false`, `DELETE = false`, `TRUNCATE = false`
- **Applied Migrations**: `20261007192548_InitialFullSchema` verified via `public.__EFMigrationsHistory`
- **Structural Schema SHA**: `599756cee09a973ee69905254b5ec6e2b746f87d5814d904e6abc23dd57be78b`
- **Fixture Digest SHA**: `17e9bd0d842cdaaa5430ad5134d3f4a981f716e104daac947ebcad271e66a84b`
- **Mutation Invariant**: `ReadCommandRecorder` recorded sync/async command execution during all test runs; asserted exactly 0 DML/DDL operations issued.

---

## 5. Artifact Retention & Cleanup

- **Retained Resources**:
  - Persistent GET database: `bbget_a4415b83e7a1d660b9ea8eef93f7538c`
  - Local reader configuration: `.env.get-tests.local` (ignored in `.gitignore`)
  - Ownership registry: `.artifacts/persistent-get-databases/registry.json`
  - Test evidence & logs: `.artifacts/get-verification/`
- **Cleaned Temporary Resources**:
  - Temporary test directories (`.artifacts/test-temp`, `.artifacts/step7-infra`, `.env.stale-generation.local`) were completely removed.
- **Secrets & Redaction**:
  - Real credentials are excluded from Git, logs, and this report.
  - `.env.example` provides non-secret placeholder configuration.

---

## 6. Scope Limitations & Disclosures

1. **Mutating Integration Suites Deferred**: In strict adherence to `docs/decisions/2026-10-11-targeted-integration-tests.md`, mutating integration test suites (`BrewBotApp.Postgres.IntegrationTests` and `BrewBotApp.RoundTrip.IntegrationTests`) were **not executed** in this task, as no schema changes were introduced and no explicit user request authorized them.
2. **No Production Source or Migration Changes**: Zero changes were made to `server/src/BrewBotApp.Application`, `server/src/BrewBotApp.Infrastructure/Persistence/Migrations`, or the database schema map.
3. **Repository Working Tree Diff**: `AGENTS.md` working tree changes from earlier sessions were preserved exactly without modifications.
4. **Independent Review Reports**: Reports created by parallel sol61 reviewers (`docs/superpowers/reports/2026-10-11-application-review-*.md`) were not modified.

---

## 7. Confirmation

All task writes and background commands have completely stopped. Ready for Codex independent review and acceptance.
