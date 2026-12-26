# Reusable test and verification tooling

This directory contains reusable test runners and database maintenance tooling adhering to the
[targeted integration policy](../../docs/decisions/2026-10-11-targeted-integration-tests.md).

## External review inbox

From the project root in PowerShell 5.1 or newer, run
`./artifacts/reusable/get-external-review-status.ps1 | Format-Table Status,Path,Registered`.
The script only reads the local `ExternalReview/` inbox and the
[versioned register](../../docs/development/external-reviews.csv). It requires no SDK or database.
To see new or replaced submissions including their hashes, run
`./artifacts/reusable/get-external-review-status.ps1 | Where-Object { !$_.Registered } | Format-List`.
To list all open register entries regardless of whether the file is still in `ExternalReview/`, run
`Import-Csv -LiteralPath docs/development/external-reviews.csv -Encoding UTF8 | Where-Object { $_.Status -ne 'DONE' } | Format-Table Status,Path,Updated`.

Append a CSV row for each new path/hash pair using forward slashes and a YYYY-MM-DD date.
Update the matching row as findings are assessed. Preserve past versions and follow the
[status definitions](../../docs/agent-rules/external-reviews.md). Do not store report contents or credentials.

## Targeted integration policy summary

During routine development, integration tests run selectively:
- If no database read path is affected, run **no integration tests**.
- If a GET query, repository projection, filter, ordering, paging, or DI registration changes, run **only affected GET scenarios** on the persistent read database.
- Mutating integration tests (INSERT, UPDATE, DELETE, migrations, round-trip suites) run **only on explicit user request or database schema changes**.
- Task completion, commit, or CI does not automatically authorize mutating suites.

---

## 1. Persistent GET test database: `prepare-get-database.ps1`

Provisions or refreshes an owned, persistent read-only PostgreSQL database containing fixed fixtures for all GET scenarios.

```powershell
# Idempotent provision/check (no-op if active generation matches manifest and passes preflight)
powershell -File artifacts/reusable/prepare-get-database.ps1 -EnvFile .env

# Explicit refresh (creates a new generation, applies migrations, seeds fixtures, and publishes .env.get-tests.local)
powershell -File artifacts/reusable/prepare-get-database.ps1 -EnvFile .env -Refresh

# Reuse existing build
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
- **Explicit table-by-table grants**: Grants `SELECT` only on the 13 fixture tables in `brew` and `__EFMigrationsHistory` in `public`. Zero privileges on sequences, zero write privileges, and no default wide grants. Prohibited `INSERT` probes have been completely removed.
- **Origin marker**: Comment `BrewBotAppRead:v1:<gen>:<nonce>` stamped on the database.
- **Atomic configuration publication**: Settings file is validated for repo root containment and written via temporary file with atomic replacement.

---

## 2. Selective GET query runner: `verify-get-queries.ps1`

Runs targeted GET-only integration tests against the persistent database with non-owner credentials.

```powershell
# Run a single affected scenario
powershell -File artifacts/reusable/verify-get-queries.ps1 -Scenarios @('inventory.packages')

# When calling PowerShell 5.1 with -File, pass multiple IDs as one comma-separated argument
powershell -File artifacts/reusable/verify-get-queries.ps1 -Scenarios 'inventory.summary,inventory.detailed'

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

### Supported scenario IDs (`artifacts/reusable/get-test-scenarios.json`)
| Scenario ID | Trait value | Description |
| --- | --- | --- |
| `inventory.summary` | `inventory.summary` | Common grouping, root balances, and summary queries |
| `inventory.detailed` | `inventory.detailed` | Detailed stock, selections, ordering, and paging |
| `inventory.packages` | `inventory.packages` | Package card, package list, filters, and owner scoping |
| `inventory.reservations` | `inventory.reservations` | Reservation card, reservation list, status filters, and owner scoping |
| `canonical.search` | `canonical.search` | Canonical exact name, alias lookup, disambiguation, and SQL literal handling |
| `recipes.list` | `recipes.list` | Owner recipe listing, paging, search and target projections |
| `recipes.detail` | `recipes.detail` | Owner recipe version details, ingredients, steps, and candidate/corrupt pointer handling |
| `equipment.list` | `equipment.list` | Owner equipment list, pagination, filters, status and capacity projections |
| `equipment.detail` | `equipment.detail` | Owner equipment details, physical power rows and optional measurement device |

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
9. Table privileges: `SELECT` only on the 13 fixture tables.
10. Zero write privileges on any table in `brew`.
11. Zero privileges on sequences in `brew`.
12. Zero executable `SECURITY DEFINER` routines in `brew`.
13. Applied migrations in `public.__EFMigrationsHistory`.
14. Structural schema SHA and independently computed live fixture digest verification.

---

## 3. Pure selection guard: `check-get-test-selection.ps1`

Validates scenario selection syntax, aliases, array passing across CLI processes, rejection of unknown IDs, empty strings, duplicates, and wildcard injection without opening database connections or building.

```powershell
powershell -File artifacts/reusable/check-get-test-selection.ps1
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

## Separate `actual-results-v1` persistent GET generation

For provisioning a separate two-migration `actual-results-v1` persistent GET generation alongside
`inventory-history-v1` with reversible local reader switching (`prepare-actual-results-get`,
`select-actual-results-get activate`, `select-actual-results-get rollback`), see
[ActualResultGetMaintenance.md](../../server/tests/BrewBotApp.TestSupport/Postgres/Reads/ActualResultGetMaintenance.md).
