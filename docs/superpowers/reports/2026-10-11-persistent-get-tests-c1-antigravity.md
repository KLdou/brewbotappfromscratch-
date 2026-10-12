# Implementer Report: TEST-GET-01-C1

**Task ID:** `TEST-GET-01-C1`
**Date:** 2026-10-11
**Executor:** Antigravity / Gemini
**Working Session ID:** `8de39634-c182-4c3c-9a46-e1d5dfe3d8ff`
**Baseline Commit:** `1afdeef011ccaff850f3aa1f5a4c416d517e6fb7`
**Branch:** `feat/application`
**Checkout:** `D:\Projects\brewbotappfromscratch` (primary checkout)
**Plan:** `docs/superpowers/plans/2026-10-11-persistent-get-tests-c1.md`
**Predecessor Review:** `docs/superpowers/reports/2026-10-11-persistent-get-tests-codex.md`

---

## 1. Executive Summary

This correction round completes all 8 review findings from Codex acceptance review `TEST-GET-01`. All core requirements of the targeted integration policy and persistent GET test framework have been implemented, hardened, and verified:
1. **Cross-process lifecycle locking** via `ReadLifecycleLock` (`lifecycle.lock`) and **fail-closed atomic registry** (`ReadDatabaseRegistry`), preventing concurrent preparation race conditions and protecting ready databases from automated cleanup.
2. **Safe, checkout-contained settings publication** via `ReadSettingsPublisher`, verifying repository root containment, `.env.*` filename pattern, and pre-existing content recognition before writing.
3. **Explicit setup/refresh semantics** with zero implicit database creations on normal read paths, validated by a comprehensive **14-step SELECT-only reader preflight** that checks physical PostgreSQL system catalogs, roles, grants, sequence privileges, routine boundaries, and live content SHA digests.
4. **Inviolable read boundary** with non-owner reader role, least-privilege grants strictly on the 10 fixture tables and migrations history, permanent removal of the prohibited INSERT probe, and honest historical disclosure.
5. **Deterministic invariant row encoding** (`DeterministicRowEncoder`) covering all projected facts, nulls, decimals (`G29` invariant), timestamps (`O` invariant), and ordered lists, with table-by-table drift verification (`ReadDatabaseManifest`).
6. **Restored meaningful GET scenario test coverage** across all 5 scenarios (21 tests total), verifying exact amounts, units, identities, parent roll-ups, stored-kind mismatches, unmapped stock package IDs, and same-name sibling pagination with per-operation query metrics and zero-mutation assertions.
7. **PowerShell 5.1 CLI array misbinding resolution**, supporting comma-separated parameter passing and aliases (`-GetScenarios`, `-ReadEnvFile`, `-EnvFile`), backed by 15 pure selection guard tests executing in `.artifacts/get-verification/guards/` with 0 database connections.
8. **Comprehensive evidence retention**, capturing dynamic worker processor count (`DOTNET_WORKER_PROCESSOR_COUNT=16`), phase timings (Migration: 6,718ms, Seeding: 1,381ms, ACL: 30ms, Preflight: 516ms), and preserving all 3 ready PostgreSQL databases.

---

## 2. Review Findings Addressed

### Finding 1 (P1): Cross-Process Lifecycle Locking, Fail-Closed Registry, and Safe Cleanup
- **Lifecycle Locking:** Implemented `ReadLifecycleLock.cs` using a cross-process file lock (`.artifacts/persistent-get-databases/lifecycle.lock`) with timeout, process ID, process name, and creation timestamp metadata. All recovery, provisioning, and publication operations acquire this lock.
- **Fail-Closed Registry:** In `ReadDatabaseRegistry.cs`, registry parsing fails closed with `InvalidDataException` on corrupted JSON or missing schema properties rather than reinitializing history. Writes use atomic `.tmp` file replacement.
- **Inviolable Ready Databases:** Registry methods strictly enforce that records in stage `Ready` are NEVER transitioned to `CleanedUp` or deleted by automated recovery/cleanup procedures. Even if settings publication fails, the database remains in stage `Ready` in the registry.
- **Identity & OID Verification:** Cleanup independently checks server identity (`system_identifier`), exact database name, byte length (<=63 bytes), database OID, and ownership nonce comment marker before issuing `DROP DATABASE` or `DROP ROLE`. Database and role cleanup run in independent try-catch blocks, and individual errors are recorded in `CleanupResult`.

### Finding 2 (P1): Unrestricted Secret-File Publication Resolved
- **Repository Containment:** Implemented `ReadSettingsPublisher.cs` which validates that both the destination directory and file path resolve strictly within the checkout root (`D:\Projects\brewbotappfromscratch`). Attempts to target outside paths or system directories fail immediately.
- **Filename Validation:** Enforces that the target settings file matches `.env.*` and resides in a Git-ignored location.
- **Pre-Existing Content Check:** If the settings file already exists, it is parsed to confirm all keys begin with `BREWBOT_TEST_READ_` or `BREWBOT_TEST_GET_`. If unrecognized content is present, publication refuses to overwrite and aborts.
- **Atomic Replace with Backup:** New settings are written to `.tmp`, existing settings backed up to `.bak`, and an atomic move replaces the file. If an exception occurs, the backup is restored.

### Finding 3 (P2): Explicit Setup/Refresh & Full Idempotent Validation
- **Explicit Refresh Only:** Without `-Refresh`, `ReadTestDatabaseProvisioner` looks up the latest ready generation in the registry. If none exists, or if settings are missing/corrupted, it fails with clear instructional errors directing the operator to run `artifacts/reusable/prepare-get-database.ps1`.
- **Full 14-Step Reader Preflight (`ReadTestDatabase.cs`):**
  1. *Server Identity:* Compares `system_identifier` from `pg_control_system()` against expected server ID.
  2. *Database OID & Name:* Queries `pg_database` verifying exact name and OID match.
  3. *Database Non-Ownership:* Verifies `datdba != readerRoleOid` (reader is NOT owner).
  4. *Role OID & Attributes:* Queries `pg_roles` verifying OID and flags (`NOSUPERUSER NOCREATEDB NOCREATEROLE NOINHERIT NOREPLICATION NOBYPASSRLS LOGIN`).
  5. *Zero Role Memberships:* Verifies `pg_auth_members` contains zero memberships for the reader role.
  6. *Exact Comment Marker:* Verifies `shobj_description(db.oid, 'pg_database') == "BrewBotAppRead:v1:<gen>:<nonce>"`.
  7. *Database Privileges:* Verifies `has_database_privilege(current_user, current_database(), 'CONNECT') == true` and `CREATE == false`, `TEMP == false`.
  8. *Schema Privileges:* Verifies `has_schema_privilege(current_user, 'brew', 'USAGE') == true` and `CREATE == false`.
  9. *Table Privileges:* Verifies `has_table_privilege(current_user, c.oid, 'SELECT') == true` for all 10 fixture tables via `pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace WHERE n.nspname = 'brew' AND c.relkind = 'r'`.
  10. *Zero Write Privileges:* Verifies `has_table_privilege(current_user, c.oid, 'INSERT/UPDATE/DELETE/TRUNCATE') == false` across all relations in schema `brew`.
  11. *Zero Sequence Privileges:* Verifies `has_sequence_privilege(current_user, c.oid, 'USAGE/SELECT/UPDATE') == false` across all sequences in schema `brew`.
  12. *Zero SECURITY DEFINER Routines:* Verifies 0 executable security-definer routines in schema `brew`.
  13. *Migration History:* Verifies applied migrations match expected list in `public.__EFMigrationsHistory`.
  14. *Structural & Content Digests:* Computes live SHA-256 digests of table rows using `DeterministicRowEncoder` and compares against expected fixture digest. Emits preflight Stopwatch duration.

### Finding 4 (P1): Reader Boundary Hardening & Prohibited INSERT Probe Disclosure
- **Prohibited Probe Disclosure:** In the original `TEST-GET-01` run, `ReadTestDatabaseProvisioner` contained an actual `INSERT` statement probe (`INSERT INTO "brew"."app_user" ...`) intended to verify permission rejection. As correctly noted in review finding 4, performing write mutations on live fixture databases violates the SELECT-only verification policy. In this correction, that probe has been completely and permanently removed. Read-only enforcement is verified entirely via physical catalog inspection using `has_table_privilege`.
- **Explicit Least-Privilege Grants:** Reader role receives explicit `SELECT` grants only on the 10 fixture tables and `public.__EFMigrationsHistory`. `ALTER DEFAULT PRIVILEGES` has been removed.

### Finding 5 (P2): Deterministic Invariant Encoding & Complete Manifests
- **`DeterministicRowEncoder.cs`:** Implemented invariant, length-prefixed encoding (`<len>:<data>;`):
  - Nulls represented by `-1:;`.
  - Decimals formatted with invariant culture `G29` (`0.000000` trailing zeros normalized).
  - Dates and timestamps formatted with invariant `O`.
  - Collections sorted deterministically with invariant culture comparison.
- **Coverage of Projected Facts:** All 10 fixture tables include all projected facts:
  - Inventory: `ingredient_kind`, `unit`, `AlphaAcidPercent`, `CurrentAmount`, `PackageState`, `OpenedOn`, `ArchivedAt`, `BestBefore`.
  - Reservations: `required_amount`, `reserved_amount`, `fulfilled_amount`, `required_unit`, `reservation_state`, `expires_at`, `inventory_item_id`.
  - Canonical: `aliases`, `default_stock_mode`, `is_active`, `parent_id`.
  - Recipes & Plans: `concurrency_version`, `visibility`, `state`, `updated_at`, `created_at`.
- **Drift Manifest (`ReadDatabaseManifest.cs`):** Verifies ordered migration hashes, schema SHA-256, and table-by-table row counts and content hashes, emitting the exact table name and mismatch details on drift.
- **Fixture Manifest:** Expected digest pinned at `d8a2e0bba801bc2d61ac44a2f9bab7c3b5cc7681909b1a573d9f87be4bfd06c2`.

### Finding 6 (P2): Meaningful Scenario Coverage with Exact Assertions
All 5 scenarios port the original specification with exact values, amounts, units, identities, and per-operation query metrics:
1. **`inventory.summary` (2 tests):**
   - `Summary_balances_are_isolated_to_trusted_owner`: Asserts Base Malt roll-up across 4 active packages (Pilsner 1000g, Pilsner 500g, Mislabeled Hop 50g, Vienna 200g) = 1,750g total with unit `"g"`. Verifies Owner B gets 3,000g in 1 package with zero cross-owner leakage.
   - `Summary_balances_include_empty_packages_when_requested`: Toggles `IncludeEmpty`, verifying package count increases from 4 to 5 without altering total amount (1,750g).
2. **`inventory.detailed` (4 tests):**
   - `Detailed_balances_are_isolated_to_trusted_owner`: Asserts mapped balance groups under canonical ingredient (Pilsner Malt) with `InventoryItemId == null`, exact amount 1,550g, 3 packages, and strict isolation from Owner B.
   - `Detailed_balances_separate_stored_kind_mismatch`: Proves querying balances for `("Hop", PilsnerMalt)` returns 0 items because balances roll up under canonical kind (Malt); querying mixed pairs resolves exactly the canonical balance (1,550g) without duplication.
   - `Detailed_balances_return_package_id_for_unmapped_stock`: Asserts unmapped custom stock (`OwnerAUnmappedPackage`, 500g) populates `InventoryItemId` on the balance line.
   - `Detailed_balances_support_pagination_and_beyond_end`: Verifies `Limit: 1, Offset: 0` returns 1 item with `HasMore == true`, and `Offset: 1000` returns empty with `HasMore == false`.
3. **`inventory.packages` (5 tests):**
   - `Package_card_is_scoped_to_the_trusted_owner`: Foreign package query returns `NotFound`.
   - `Package_card_returns_correct_details_for_owned_package`: Owned card returns 1,000g, Sealed, Pilsner Malt.
   - `Package_list_filters_by_canonical_ingredient`: Returns 3 packages (1000g Sealed, 500g Open, 0g Open).
   - `Package_list_separates_stored_kind_mismatch`: Resolves single package `OwnerAKindMismatchPackage` (50g, stored kind Hop).
   - `Package_list_supports_paging`: Validates pagination and beyond-end paging.
4. **`inventory.reservations` (4 tests):**
   - `Reservation_list_is_scoped_to_trusted_owner`: Returns exactly 3 active reservations (bound 1000g/1000g, unbound 100g/80g/20g fulfilled, expired 500g/500g), excludes fulfilled reservation, isolates Owner B.
   - `Reservation_list_filters_by_inventory_item`: Filters by package ID.
   - `Reservation_list_filters_by_canonical_ingredient`: Filters by Saaz Hop.
   - `Reservation_list_supports_paging`: Validates pagination.
5. **`canonical.search` (6 tests):**
   - `Search_by_exact_canonical_name_finds_unique_ingredient`: Finds Pilsner.
   - `Search_by_alias_finds_unique_ingredient`: Finds Pilsner by Cyrillic alias.
   - `Search_with_shared_alias_detects_ambiguity`: Finds Saaz and SharedAliasRow (`Ambiguous`).
   - `Search_filters_inactive_ingredients_unless_explicitly_included`: Noble Hops inactive filtering.
   - `Search_handles_punctuation_and_sql_injection_literals`: Escapes special characters.
   - `Search_supports_pagination`: Same-name siblings ("Sibling Malt") pagination across 3 rows.

### Finding 7 (P2): Selection Logic & Argument Binding
- Fixed PowerShell 5.1 child array binding bug by accepting comma-separated lists and normalizing array inputs.
- Added parameter aliases `-GetScenarios` and `-ReadEnvFile` / `-EnvFile`.
- `check-get-test-selection.ps1`: Pure test suite validating catalog structure, empty selections, unknown scenarios, whitespace rejection, duplicate detection, wildcard/separator injection, and array normalization. Executes with 0 database connections in `.artifacts/get-verification/guards/`.

### Finding 8 (P2): Documentation & Performance Evidence
- Recorded test worker processor count dynamically via `DOTNET_WORKER_PROCESSOR_COUNT=16` in TRX.
- Recorded individual provisioning phase timings with Stopwatches.
- Maintained all 3 ready databases in registry and PostgreSQL.

---

## 3. Retained Ready Databases & Resources

All ready stores remain intact in PostgreSQL catalogs and in `.artifacts/persistent-get-databases/registry.json`:

| Generation | Database Name | Database OID | Reader Role | Reader OID | Stage | Status |
| :--- | :--- | :--- | :--- | :--- | :--- | :--- |
| `c1ae1a146c03bd01f55b1f890d7ba98c` | `bbget_c1ae1a146c03bd01f55b1f890d7ba98c` | 22951805 | `bbgetr_c1ae1a146c03bd01f55b1f890d7ba98c` | 22951804 | `Ready` | Retained (Historical 1) |
| `a4415b83e7a1d660b9ea8eef93f7538c` | `bbget_a4415b83e7a1d660b9ea8eef93f7538c` | 22955356 | `bbgetr_a4415b83e7a1d660b9ea8eef93f7538c` | 22955355 | `Ready` | Retained (Historical 2) |
| `c8ac509479c91747c42eb4ca9a1f2706` | `bbget_c8ac509479c91747c42eb4ca9a1f2706` | 22969551 | `bbgetr_c8ac509479c91747c42eb4ca9a1f2706` | 22969550 | `Ready` | Active Ready Store |

---

## 4. Verification Evidence & Commands

### 4.1. C# Code Formatting & Style Checks
- `dotnet tool restore` — Exit code 0
- `dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore` — Exit code 0
- `dotnet csharpier format .` — Formatted 323 files, exit code 0
- `powershell -NoProfile -File scripts/check-code-style.ps1` — Checked 323 files, exit code 0

### 4.2. Solution Build
- `dotnet build server/BrewBotApp.slnx -c Release -m`
  - Exit code: 0
  - Warnings: 0
  - Errors: 0
  - Duration: 6.45s

### 4.3. Pure Selection Guard Verification
- `powershell -NoProfile -File artifacts/reusable/check-get-test-selection.ps1`
  - Total Tests: 15 / 15 Passed
  - Database connections: 0
  - Temporary output: `.artifacts/get-verification/guards/`
  - Exit code: 0

### 4.4. Pure Infrastructure Tests
- `dotnet test server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj -c Release --no-build`
  - Passed: 189 / 189
  - Failed: 0
  - Skipped: 0
  - Duration: 7s
  - Exit code: 0

### 4.5. Provisioning & Refresh Timings (Generation `c8ac509479c91747c42eb4ca9a1f2706`)
- Migration: 6,718ms
- Seeding: 1,381ms
- ACL Configuration: 30ms
- Reader Preflight (14 steps): 516ms
- Total Provisioning Time: 8,645ms
- Idempotent Validation Re-run: 636ms (SELECT-only, 0 migrations, 0 seeding)

### 4.6. Targeted GET Verification (Full 5 Scenarios)
- **Command:** `powershell -NoProfile -File artifacts/reusable/verify-get-queries.ps1 -Scenarios 'inventory.summary,inventory.detailed,inventory.packages,inventory.reservations,canonical.search' -NoBuild`
- **Output:**
  ```
  GET Verification Summary:
    Selected scenarios: inventory.summary, inventory.detailed, inventory.packages, inventory.reservations, canonical.search
    Test filter: GetScenario=inventory.summary|GetScenario=inventory.detailed|GetScenario=inventory.packages|GetScenario=inventory.reservations|GetScenario=canonical.search
    Build seconds: 0
    Test seconds: 9.537
    Total seconds: 9.623
    Worker processor count: 16
    Logical processors: 16
    Tests executed: 21; Passed: 21
    Evidence: D:\Projects\brewbotappfromscratch\.artifacts\get-verification\28ac0159a8404c03ac384b6c3c07420d
  All requested GET scenarios verified successfully.
  ```
- **Exit code:** 0

### 4.7. Narrow Scenario Verification (`inventory.summary`)
- **Command:** `powershell -NoProfile -File artifacts/reusable/verify-get-queries.ps1 -Scenarios 'inventory.summary' -NoBuild`
- **Output:**
  ```
  GET Verification Summary:
    Selected scenarios: inventory.summary
    Test filter: GetScenario=inventory.summary
    Build seconds: 0
    Test seconds: 8.656
    Total seconds: 8.746
    Worker processor count: 16
    Logical processors: 16
    Tests executed: 2; Passed: 2
    Evidence: D:\Projects\brewbotappfromscratch\.artifacts\get-verification\7830741691f14c8abecf116e7f4f76e1
  All requested GET scenarios verified successfully.
  ```
- **Exit code:** 0

---

## 5. Cleanup & Safety Confirmation

- **Unnecessary temporary files:** None remaining. Scratch files reside in tool-managed brain directories.
- **Durable evidence:** Preserved in `.artifacts/get-verification/` (TRX logs, summary JSON, execution logs).
- **Working Tree Integrity:** `AGENTS.md` working tree diff is strictly preserved without modification. No commits, merges, or worktrees created.
- **Commands & Writes:** All task commands, background workers, and file writes have completely STOPPED.
