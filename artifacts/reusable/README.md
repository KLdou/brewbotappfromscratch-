# Reusable test and verification tooling

This directory contains reusable test runners and database maintenance tooling adhering to the
[targeted integration policy](../../docs/decisions/2026-10-11-targeted-integration-tests.md).

## External review inbox

Inbox commands (`get-external-review-status.ps1`), CSV register rules and status definitions live
in [docs/agent-rules/external-reviews.md](../../docs/agent-rules/external-reviews.md).

## Targeted integration policy summary

During routine development, integration tests run selectively:
- If no database read path is affected, run **no integration tests**.
- If a GET query, repository projection, filter, ordering, paging, or DI registration changes, run **only affected GET scenarios** on the persistent read database.
- Mutating integration tests (INSERT, UPDATE, DELETE, migrations, round-trip suites) run **only on explicit user request or database schema changes**.
- Task completion, commit, or CI does not automatically authorize mutating suites.

---

## 1. Persistent GET test database: `prepare-get-database.ps1` (`baseline-v1` only)

Provisions or refreshes an owned, persistent read-only PostgreSQL database for the legacy `baseline-v1` fixtures **only** (16 fixture tables; new generations stop at `20261007192548_InitialFullSchema`).

> **Do not** use `prepare-get-database.ps1` or `-Refresh` to prepare or maintain profiles **A** (`actual-results-v1`), **B** (`session-analysis-v1`), or **C** (`equipment-resources-v1`). Those profiles require the first two migrations only, excluding `SessionReminderSteps` (`20261007192548_InitialFullSchema`, `20261215090725_ActualResultInputs`) and their own per-profile maintenance commands:
> - **A (`actual-results-v1`, 33 tables, active `.env.get-tests.local`):** [ActualResultGetMaintenance.md](../../server/tests/BrewBotApp.TestSupport/Postgres/Reads/ActualResultGetMaintenance.md)
> - **B (`session-analysis-v1`, 36 tables, `.artifacts/persistent-get-databases/session-analysis-v1/.env.get-tests.local`):** [SessionAnalysisGetMaintenance.md](../../server/tests/BrewBotApp.TestSupport/Postgres/Reads/SessionAnalysisGetMaintenance.md)
> - **C (`equipment-resources-v1`, 39 tables, `.artifacts/persistent-get-databases/equipment-resources-v1/.env.get-tests.local`):** [EquipmentResourcesGetMaintenance.md](../../server/tests/BrewBotApp.TestSupport/Postgres/Reads/EquipmentResourcesGetMaintenance.md)

```powershell
# Legacy baseline-v1 only: idempotent provision/check
powershell -File artifacts/reusable/prepare-get-database.ps1 -EnvFile .env

# Legacy baseline-v1 only: explicit refresh (creates a new baseline-v1 generation)
powershell -File artifacts/reusable/prepare-get-database.ps1 -EnvFile .env -Refresh

# Reuse existing build (baseline-v1 only)
powershell -File artifacts/reusable/prepare-get-database.ps1 -EnvFile .env -NoBuild
```

### Parameters and aliases
- `-EnvFile` (alias: `-AdminEnvFile`): Path to environment file containing `BREWBOT_TEST_ADMIN_CONNECTION`.
- `-SettingsFile`: Optional target settings file path (defaults to `.env.get-tests.local` in repository root). Enforces containment within repo root and `.env.*` filename pattern.
- `-Refresh`: When specified, provisions a new generation, seeds fixtures, applies explicit table-by-table ACLs, and publishes settings atomically. When omitted, verifies existing ready generation via 14-step reader preflight and fails closed if drifted or missing.
- `-NoBuild`: Skips building the solution before running the preparation tool.

### Key lifecycle guarantees
- **Inviolable Ready stores**: Once a database generation reaches `Stage = "Ready"`, it is NEVER deleted by cleanup or subsequent test runs.
- **Cross-process lifecycle lock**: Protects registry operations, recovery, and provisioning from race conditions.
- **Dedicated non-owner reader role**: Role `bbgetr_<gen>` is created with `NOSUPERUSER NOCREATEDB NOCREATEROLE NOINHERIT NOREPLICATION NOBYPASSRLS LOGIN` and `default_transaction_read_only = on`. The database is owned by the admin user, NOT the reader role.
- **Explicit table-by-table grants**: Grants `SELECT` only on the profile's fixture tables in `brew` (16 tables for `baseline-v1`; 33 for `actual-results-v1`, 36 for `session-analysis-v1`, 39 for `equipment-resources-v1`) and `__EFMigrationsHistory` in `public`. Zero privileges on sequences, zero write privileges, and no default wide grants. Prohibited `INSERT` probes have been completely removed.
- **Origin marker**: Comment `BrewBotAppRead:v1:<gen>:<nonce>` stamped on the database.
- **Atomic configuration publication**: Settings file is validated for repo root containment and written via temporary file with atomic replacement.

---

## 2. Selective GET query runner: `verify-get-queries.ps1`

Runs targeted GET-only integration tests against the persistent database with non-owner credentials.

```powershell
# Profile A (active .env.get-tests.local): run a single affected scenario
powershell -File artifacts/reusable/verify-get-queries.ps1 -Scenarios @('inventory.packages')

# When calling PowerShell 5.1 with -File, pass multiple IDs as one comma-separated argument
powershell -File artifacts/reusable/verify-get-queries.ps1 -Scenarios 'inventory.summary,inventory.detailed'

# Profile B (session-analysis-v1): child-only explicit reader file without switching A
powershell -File artifacts/reusable/verify-get-queries.ps1 -ReadEnvFile .artifacts/persistent-get-databases/session-analysis-v1/.env.get-tests.local -Scenarios 'sessions.timeline,sessions.forecast.analysis' -NoBuild

# Profile C (equipment-resources-v1): requires child-only explicit C reader file without switching A
powershell -File artifacts/reusable/verify-get-queries.ps1 -ReadEnvFile .artifacts/persistent-get-databases/equipment-resources-v1/.env.get-tests.local -Scenarios 'account.profile,equipment.occupancy,equipment.matching,plans.reservation_events' -NoBuild

# Run using aliases
powershell -File artifacts/reusable/verify-get-queries.ps1 -GetScenarios 'canonical.search' -EnvFile .env.get-tests.local -NoBuild

# Empty selection: exits 0 immediately without opening database connections
powershell -File artifacts/reusable/verify-get-queries.ps1
```

### Parameters and aliases
- `-Scenarios` (alias: `-GetScenarios`): Scenario IDs to run. With `powershell -File`, pass multiple IDs in one comma-separated string; the wrapper converts its array input to this form for the child process.
- `-ReadEnvFile` (alias: `-EnvFile`): Path to read test environment file (defaults to `BREWBOT_TEST_READ_ENV_FILE` / `.env.get-tests.local`).
- `-Configuration`: Build configuration (`Release` by default).
- `-NoBuild`: Skips building before executing tests.
- `-CatalogPath`: Optional override path to a scenario catalog JSON file (defaults to `artifacts/reusable/get-test-scenarios.json`; used by offline guards with scratch copies).

### Supported scenario IDs ([`artifacts/reusable/get-test-scenarios.json`](get-test-scenarios.json))
All 48 scenario IDs use letter-led dot-separated segments allowing internal underscores (for example, `beer_style.search`, `water_calculation.mash_ph`, `sessions.forecast.analysis`, `plans.reservation_events`).

| Scenario ID | Trait value | Description |
| --- | --- | --- |
| `account.profile` | `account.profile` | Owned account profile, user settings, default density device summary, and missing actor handling |
| `actualresults.current` | `actualresults.current` | Owned current actual brew result pointer resolution, boil snapshot, inputs, visibility, and SELECT-only guards |
| `actualresults.details` | `actualresults.details` | Owned actual brew result details by ID, historical boil bounds, raw vs corrected measurement inputs, legacy nulls, and scope isolation |
| `actualresults.history` | `actualresults.history` | Owned actual brew result history ordering, tie-splitting pagination, scope filtering, and visibility |
| `beer_style.detail` | `beer_style.detail` | Beer style detail lookup, active visibility, and single-SELECT budget |
| `beer_style.search` | `beer_style.search` | Beer style search by standard code, text, inactive flag, and escaped wildcards |
| `canonical.browse` | `canonical.browse` | Canonical ingredient catalog browsing by parent, kind, inactive flag, and escaped text |
| `canonical.detail` | `canonical.detail` | Canonical ingredient detail with hierarchy, inactive ancestor preservation, and active visibility |
| `canonical.search` | `canonical.search` | Canonical exact name/alias lookup and resolved-ID inventory flow |
| `equipment.detail` | `equipment.detail` | Owner equipment details, physical power rows and optional measurement device |
| `equipment.list` | `equipment.list` | Owner equipment list, pagination, filters, status and capacity projections |
| `equipment.matching` | `equipment.matching` | Owned equipment matching with occupied vs free status, capacity/power criteria, and no foreign or archived leaks |
| `equipment.occupancy` | `equipment.occupancy` | Owned active equipment occupancy, ended-use exclusion, filters, ordered paging, and owner isolation |
| `fixture.profile` | `fixture.profile` | SELECT-only refusal of unselected fixture profiles on the current persistent store |
| `inventory.detailed` | `inventory.detailed` | Detailed stock, selections, ordering and paging |
| `inventory.freshness` | `inventory.freshness` | Owned inventory freshness alerts for expired, expiring-soon, open, and milled packages with owner isolation and paging |
| `inventory.history` | `inventory.history` | Owned inventory package movement history ordering, signed deltas, correction links, archive opt-in and paging |
| `inventory.matching` | `inventory.matching` | Owned inventory package matching, ranking, expired exclusion, AA recalculation, reservation checks, and hierarchy/tag substitutes |
| `inventory.packages` | `inventory.packages` | Package list/card, filters and scoped resolution |
| `inventory.reservations` | `inventory.reservations` | Reservation list/card and ownership/status filters |
| `inventory.summary` | `inventory.summary` | Common grouping and summary queries |
| `measurement_device.detail` | `measurement_device.detail` | Owned measurement device detail, archive visibility, and single-SELECT budget |
| `measurement_device.list` | `measurement_device.list` | Owned measurement device list, archive/text filters, partial offset projection, and paging |
| `measurements.detail` | `measurements.detail` | Owned brew measurement detail, revision history, saved corrections, explicit selections, and void/unset/archive visibility |
| `measurements.list` | `measurements.list` | Owned brew session measurement list, current revision snapshots, saved corrections, explicit selections, filters and paging |
| `plans.adaptation` | `plans.adaptation` | Owned read-only brew plan adaptation preview, scaling, stock pool check and cross-owner isolation |
| `plans.coverage` | `plans.coverage` | Owned read-only brew plan stock coverage for Draft and Planned revisions |
| `plans.detail` | `plans.detail` | Owned current or explicitly selected historical BrewPlan revision snapshots and session reference |
| `plans.list` | `plans.list` | Owned BrewPlan list, current revision summaries, literal search, statuses and paging |
| `plans.reservation_events` | `plans.reservation_events` | Owned brew plan reservation event history including fulfilled reservations, IncludeEvents toggle, and owner isolation |
| `plans.reservations` | `plans.reservations` | Owned read-only brew plan reservations and ownership enforcement |
| `plans.resources` | `plans.resources` | Owned plan revision equipment and water snapshots, linked treatment ingredients, and SELECT-only access guards |
| `plans.substitution` | `plans.substitution` | Owned read-only brew plan ingredient substitution calculation and replacement package availability |
| `recipes.detail` | `recipes.detail` | Owner recipe version details, ingredients, steps, and candidate/corrupt pointer handling |
| `recipes.list` | `recipes.list` | Owner recipe listing, paging, search and target projections |
| `recipes.preview` | `recipes.preview` | Owned read-only recipe preview and calculation against persistent catalog with zero mutations |
| `sessions.detail` | `sessions.detail` | Owned actual brew session details, frozen plan reference, effective ingredient usage without voided rows, and actual steps |
| `sessions.forecast` | `sessions.forecast` | Owned read-only brew session actual composition forecast with ownership and archive enforcement |
| `sessions.forecast.analysis` | `sessions.forecast.analysis` | Owned brew session forecast provenance, preboil gravity selection, late mapped usage, and isolation |
| `sessions.list` | `sessions.list` | Owned actual brew sessions, archive and status filters, stable pagination, and frozen plan references |
| `sessions.progress` | `sessions.progress` | Owned read-only brew session progress, elapsed/remaining/overdue timings, active and upcoming step selection, and visibility |
| `sessions.timeline` | `sessions.timeline` | Owned brew session timeline with typed correction and legacy null metadata on session-analysis profile |
| `water_calculation.mash_ph` | `water_calculation.mash_ph` | Owned read-only mash pH calculation from plan water snapshot with ownership enforcement |
| `water_calculation.salts` | `water_calculation.salts` | Owned read-only water salt calculation using profile and inventory reads without mutations |
| `water_calculation.style_compare` | `water_calculation.style_compare` | Owned read-only water profile vs beer style comparison without mutations |
| `water_calculation.volumes` | `water_calculation.volumes` | Owned read-only water volume calculation from plan and equipment snapshots with ownership enforcement |
| `water_profile.detail` | `water_profile.detail` | Owned water profile detail, archive visibility, and single-SELECT budget |
| `water_profile.list` | `water_profile.list` | Owned water profile list, archive/isolation/wildcard filters, and paging |

### Reader preflight validation
Before executing tests, `PersistentGetFixture` validates the persistent store via a 14-step SELECT-only preflight:
1. Server system identity (`system_identifier`).
2. Database name and OID.
3. Database owner is not the reader role (`datdba != readerRoleOid`).
4. Reader role name, OID, and flags (`NOSUPERUSER NOCREATEDB NOCREATEROLE NOINHERIT LOGIN`).
5. Zero role memberships.
6. Ownership comment marker match.
7. Database privileges: `CONNECT` only, zero `CREATE` or `TEMP`.
8. Schema privileges: `brew` `USAGE` only.
9. Table privileges: `SELECT` only on the profile's fixture tables (16 for `baseline-v1`; 33 for `actual-results-v1`, 36 for `session-analysis-v1`, 39 for `equipment-resources-v1`).
10. Zero write privileges on any table in `brew`.
11. Zero privileges on sequences in `brew`.
12. Zero executable `SECURITY DEFINER` routines in `brew`.
13. Applied migrations in `public.__EFMigrationsHistory` (profile-specific target vs current assembly: `baseline-v1` stops at `20261007192548_InitialFullSchema`; profiles A/B/C require `20261007192548_InitialFullSchema` and `20261215090725_ActualResultInputs`).
14. Structural schema SHA and independently computed live fixture digest verification.

---

## 3. Offline selection and catalog guard: `check-get-test-selection.ps1`

Validates scenario selection syntax, aliases, array passing across CLI processes, positive underscore IDs, rejection of unknown IDs, empty strings, duplicates, wildcard/separator injection, bidirectional exact catalog-to-discovery correspondence, and per-scenario `GetScenario` trait associations without opening database connections or executing tests. Negative catalog cases use isolated scratch copies under `.artifacts/` via `-CatalogPath` and never mutate the tracked catalog.

Prerequisites:
- A built `Release` `BrewBotApp.Get.IntegrationTests` assembly (run `dotnet build server/BrewBotApp.slnx -c Release -m` once beforehand) so `dotnet test --no-build --no-restore --list-tests` can inspect compiled test discovery and `GetScenario` traits offline.
- No PostgreSQL server, credentials, or `.env` files are required; positive selection checks pass a nonexistent scratch `-ReadEnvFile` path so test execution is never reached.

```powershell
powershell -NoProfile -NonInteractive -File artifacts/reusable/check-get-test-selection.ps1
```

---

## 4. Pure GET log redaction guard: `check-get-log-redaction.ps1`

Checks the runner's actual `Write-RedactedLog` function against synthetic credential diagnostics,
including quoted and escaped values, incomplete quotes, connection-setting lines, and an ordinary
diagnostic. It parses the function from `verify-get-queries.ps1` and does not run the GET runner,
build a project, open a database connection, or read environment files. The cases contain only
synthetic values.

```powershell
powershell -NoProfile -NonInteractive -File artifacts/reusable/check-get-log-redaction.ps1
```

Prerequisites: Windows PowerShell 5.1 or PowerShell 7+ and the standard PowerShell language parser.
Run from any directory; the script resolves the repository root from its own location. Keep this
guard alongside changes to `Write-RedactedLog` so credential fragments are not exposed by failure
diagnostics.

---

## 5. Multi-layer inventory verification: `verify-inventory-queries.ps1`

Verifies code style, builds the solution, runs pure Application and Infrastructure tests, and optionally invokes GET scenarios (passing scenarios safely across PowerShell 5.1 CLI child processes) or legacy mutating integration tests.

```powershell
# Default targeted mode: pure unit tests + selected GET scenarios (zero mutating DB execution)
powershell -File artifacts/reusable/verify-inventory-queries.ps1 -Scenarios @('inventory.packages', 'inventory.reservations')

# Legacy mutating persistence mode (strictly requires UserRequested or SchemaChanged reason)
powershell -File artifacts/reusable/verify-inventory-queries.ps1 -EnvFile .env -PersistenceReason UserRequested
```

---

## 6. Unified catalog dataset and fixture refresh

The persistent GET read store incorporates the 354 global canonical ingredients from the Unified dictionary along with 15 synthetic scenario rows (369 canonical rows total in `read-fixtures.manifest.json`).

- **Dataset Location:** `server/tests/BrewBotApp.TestSupport/Fixtures/Reads/Unified/`
- **Source Dictionary:** `unified-dictionary.source.json` (SHA-256 `0ff77207b3dcf1858c308bc1e18fdf3053f5628563f0f584d550261f889a183b`, covered by `-text` in `.gitattributes`).
- **Provenance Manifest:** `unified-provenance.manifest.json` (LF line endings, verified transfer provenance, counts, and ambiguous alias pairings).
- **When Refresh is Required:** An explicit database refresh (`prepare-get-database.ps1 -Refresh`) is required **only** when fixture table row content hashes or database migrations change. Routine metadata, documentation, or test assertion edits that do not alter fixture table contents reuse the active Ready generation.
- **Ready Store Preservation:** When a refresh does occur, all prior Ready generations in the registry are strictly preserved (zero deletion of verified Ready generations).


## Equipment fixtures in the existing GET generation

The user authorized updating the existing `bbget_3569b40545ab702eed6149f26a7fb217` generation,
not `-Refresh` (which creates another generation). Codex accepted the bounded maintenance and executed
it successfully on 2026-10-13. See
[maintenance plan](../../docs/superpowers/plans/2026-10-13-equipment-get-fixtures.md) and
[current-generation decision](../../docs/decisions/2026-10-13-update-current-get-equipment-fixtures.md).

The separately authorized command used ignored admin settings and the exact archived predecessor
manifest. Gemini ran no database commands. Independent reader verification confirmed
12 equipment, 6 power rows and 3 measurement devices, and SELECT grants for
those tables, while preserving original 13 table contents, schema, generation, roles/OIDs, credentials
and every other registry generation. No database/role create/drop, migrations or broad cleanup.
GET verification remains SELECT-only with existing reader credentials and no fallback.
The accepted fixture hash is `13f7248254f9df5d72ed3da0b165aec02c025051985a25760a2c05f5209890b8`.
This historical authorization is not permission to mutate another generation or refresh fixtures again.

```powershell
dotnet exec server/tests/BrewBotApp.TestSupport/bin/Release/net10.0/BrewBotApp.TestSupport.dll update-equipment-get-fixtures --env-file .env --settings-file .env.get-tests.local --previous-manifest server/tests/BrewBotApp.TestSupport/Fixtures/Reads/equipment-fixtures.predecessor.manifest.json --evidence-directory <absolute-unique-step-owned-path>
```

An unresolved recovery marker blocks normal maintenance. Preserve its exact old/new archived files
and use `--recover` only after independently reviewed recovery and target identity/content checks.
Do not clear or overwrite marker/evidence to bypass a failure. Persistent Ready generations survive
all test runs and are excluded from disposable-database cleanup. Never print settings/secrets.

## Separate persistent GET generations (A / B / C)

Do not use `prepare-get-database.ps1 -Refresh` for profiles A, B, or C. Each profile has its own dedicated maintenance path and pinned manifest:

- **Profile A (`actual-results-v1`, 33 tables, active `.env.get-tests.local`):** provisioning and reversible local reader switching (`prepare-actual-results-get`, `select-actual-results-get activate`, `select-actual-results-get rollback`) in [ActualResultGetMaintenance.md](../../server/tests/BrewBotApp.TestSupport/Postgres/Reads/ActualResultGetMaintenance.md).
- **Profile B (`session-analysis-v1`, 36 tables, `.artifacts/persistent-get-databases/session-analysis-v1/.env.get-tests.local`):** separate preparation without switching A (`prepare-session-analysis-get`) in [SessionAnalysisGetMaintenance.md](../../server/tests/BrewBotApp.TestSupport/Postgres/Reads/SessionAnalysisGetMaintenance.md).
- **Profile C (`equipment-resources-v1`, 39 tables, `.artifacts/persistent-get-databases/equipment-resources-v1/.env.get-tests.local`):** separate preparation without switching A (`prepare-equipment-resources-get`) and child-only explicit C reader verification in [EquipmentResourcesGetMaintenance.md](../../server/tests/BrewBotApp.TestSupport/Postgres/Reads/EquipmentResourcesGetMaintenance.md).
