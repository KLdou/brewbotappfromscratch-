# P2-DOWN-GUARD-12 — Implementer Report (Antigravity)

- **Task:** `P2-DOWN-GUARD-12` — prevent destructive `ActualResultInputs` downgrade
- **Branch / Base:** `feat/application` at `c008f0aaf7901806559702a9d164f0a2394a9040`
- **Plan:** `docs/superpowers/plans/2026-12-28-actual-inputs-down-guard.md`
- **Status:** `blocked` (out-of-scope `migrationSourceSha256` manifest drift in `Infrastructure.Tests.Postgres.*`; `tests_final=false`, `commands_stopped=true`)

## Independent Validation (Both Verdicts)
- **12.1 (`ExternalReview/brewbot-review-f9e07a4de539.md:9`, P1 at `f9e07a4de539` and `HEAD` `c008f0a`):** **Confirmed.** `20261215090725_ActualResultInputs.cs:173-283` dropped all 7 added columns without any pre-DDL guard or table locks; only the restored `ck_brew_measurement_selection_value_role` CHECK at the end checked current `PreBoilGravity` selections, allowing silent loss of historical provenance when `PreBoilGravity` was cleared or only OG/FG/boil-step snapshots existed.
- **10.2 (`ExternalReview/brewbot-review-0257bd5181e3.md:25`, P2 at design plan `0257bd5181e3` and `HEAD` `c008f0a`):** **Confirmed.** `0257bd5181e3` was the docs-only plan/spec commit preceding `f9e07a4de539`; compared against `docs/superpowers/specs/2026-12-14-brew-measurements-and-actual-results-design.md:157-174`, the same unguarded destructive `Down` persisted verbatim at `HEAD` (`c008f0a`).

## Changes Made (Strictly Within Allowlist)
- `server/src/BrewBotApp.Infrastructure/Persistence/Migrations/20261215090725_ActualResultInputs.cs` (+55/-0, `Down` only): Added `LOCK TABLE brew.brew_calculation, brew.brew_measurement_selection, brew.brew_session, brew.calculation_measurement_input IN ACCESS EXCLUSIVE MODE;` followed by a `DO $$ ... $$` guard before the first destructive DDL (same normal migration transaction, no `suppressTransaction`). Rejects downgrade with `RAISE EXCEPTION 'Cannot downgrade 20261215090725_ActualResultInputs: ...' USING ERRCODE = 'check_violation'` (no row payloads) if ANY of the 7 added columns is non-null or `brew.brew_measurement_selection.role = 'PreBoilGravity'` exists. Never clears/backfills/deletes rows; `Up`, designer, model, target schema, and migration IDs unchanged.
- `server/tests/BrewBotApp.Infrastructure.Tests/Persistence/ActualResultInputsDowngradeTests.cs` (new): Offline EF-generated Npgsql `IMigrator.GenerateScript` tests verifying single transaction, `LOCK TABLE ... ACCESS EXCLUSIVE MODE` on all 4 tables, explicit guards for all 7 columns + `PreBoilGravity` before first destructive DDL, no `DELETE`/`UPDATE`, and untouched `Up` script.
- `server/tests/BrewBotApp.Postgres.IntegrationTests/Schema/ActualResultInputSchemaTests.cs` (+258/-0, compiled only, not executed): Added owned disposable DB tests for (1) legacy null-provenance `Up -> Down -> Up` preservation and (2) explicit guard rejection on standalone `PreBoilGravity` and on historical provenance after clearing `PreBoilGravity`, verifying committed data and `__EFMigrationsHistory` via fresh contexts.

## Verification & Evidence
- **Behavioral RED (`.artifacts/down12/red`):** `./scripts/run-task-gates.ps1 -OutDir .artifacts/down12/red -Phase red -SkipFull -FocusedProject infra -FocusedFilter 'FullyQualifiedName~ActualResultInputsDowngradeTests'` -> `build` EXIT 0 (`0W/0E`, `40.76s`), `focused` EXIT 1 (`1/2` passed; `Down_script_locks_all_affected_tables_and_guards_all_seven_columns_and_PreBoilGravity_before_destructive_ddl_in_single_transaction` failed: missing `LOCK TABLE` / guard).
- **Final offline gates (`.artifacts/down12/final`):** `./scripts/run-task-gates.ps1 -OutDir .artifacts/down12/final -Phase final -FocusedProject infra -FocusedFilter 'FullyQualifiedName~ActualResultInputsDowngradeTests'` -> `ALL_PASSED=False` (`cpu_count=16`, `max_cpu_count=0`, `max_parallel_threads=0`, `skip_style=true`):
  - `diff-check`: EXIT 0 (`0.07s`) | `git-status`: EXIT 0 (`0.09s`)
  - `build` (Release, incl. `Postgres.IntegrationTests`): EXIT 0 (`19.12s`, `0` warnings, `0` errors)
  - `focused` (`ActualResultInputsDowngradeTests`): EXIT 0 (`8.82s`, `2/2` passed) — `.artifacts/down12/final/trx-focused/focused.trx`
  - `app` (`Application.Tests`): EXIT 0 (`4.45s`, `1307/1307` passed) — `.artifacts/down12/final/trx-app/app.trx`
  - `infra` (`Infrastructure.Tests`): EXIT 1 (`50.01s`, `3144/3439` passed, **`295` failed**) — `.artifacts/down12/final/trx-infra/infra.trx` | `CONCURRENT_WALL`: `52.14s`

## Essential Out-of-Scope Blocker (Not Modified)
- All `295/295` failures in `Infrastructure.Tests` (`0` failures outside `BrewBotApp.Infrastructure.Tests.Postgres.*`) are caused solely by `migrationSourceSha256` changing from `6ea518a5729433d3ebdbf25e2ffd2fb0b11abad23fe6d4a4af15a97c43ee2919` to `3a14d07ee2842a5b82fac21a67780c24e4c5314e6...` when `20261215090725_ActualResultInputs.cs` was edited.
- Out-of-scope files pinning the old hash (left untouched per allowlist):
  - 8 manifests under `server/tests/BrewBotApp.TestSupport/Fixtures/Reads/`: `actual-results-fixtures.manifest.json`, `brew-measurement-fixtures.manifest.json`, `brew-plan-fixtures.manifest.json`, `brew-plan-resources-fixtures.manifest.json`, `brew-session-detail-fixtures.manifest.json`, `inventory-history-fixtures.manifest.json`, `read-fixtures.manifest.json`, `session-analysis-fixtures.manifest.json`.
  - 5 profile tests under `server/tests/BrewBotApp.Infrastructure.Tests/Postgres/`: `ActualResultReadFixtureProfileTests.cs`, `BrewMeasurementReadFixtureProfileTests.cs`, `BrewPlanResourcesFixtureProfileTests.cs`, `BrewSessionDetailReadFixtureProfileTests.cs`, `InventoryHistoryReadFixtureProfileTests.cs`.

## Cleanup, Limitations & Pending Integration
- No staging, commits, out-of-scope edits, or live DB runs performed. Pending owned PostgreSQL integration run of `ActualResultInputSchemaTests` for Codex.
- All task writes and commands have stopped prior to publishing `RESULT`.


## Codex Correction 1 (`P2-DOWN-GUARD-12-C1`)
- **Status:** `completed` (`tests_final=true`, `commands_stopped=true`)
- **Migration Formatting & Hash:** Verified `20261215090725_ActualResultInputs.cs` before hashing: `dotnet format style --verify-no-changes` EXIT 0, `dotnet csharpier check` EXIT 0, all 5 migration `.cs` files LF-only (`HAS_CR=False`), `Up` untouched (`git diff` only adds 55 lines in `Down`). Computed exact `ReadDatabaseManifest.HashFiles` (`StringComparer.Ordinal` over `Migrations/*.cs`):
  - Previous: `6ea518a5729433d3ebdbf25e2ffd2fb0b11abad23fe6d4a4af15a97c43ee2919`
  - Current: `3a14d07ee2842a5b82fac21a67780c24e4c5314e6b4465ea7e97c6cb352c3e72`
- **Pin Updates (13 allowlisted files, `+1/-1` each):** Updated ONLY `migrationSourceSha256` in the 8 manifests under `server/tests/BrewBotApp.TestSupport/Fixtures/Reads/` and `currentMigrationSourceSha256` in the 5 `*FixtureProfileTests.cs` files under `server/tests/BrewBotApp.Infrastructure.Tests/Postgres/`. No other fixture fields, predecessor/v1 constants, archives, schema, or hash logic changed.
- **Persistent GET Fixture Implications:** `Up`, `schemaSha256`, `fixtureSha256`, and `fixtureSourceSha256` are unchanged (no schema or row drift), but existing persistent GET read-fixture databases storing the previous `migrationSourceSha256` (`6ea518a5...`) will report a `MigrationSourceSha256` mismatch under strict manifest checks until refreshed/re-stamped on an authorized DB run.
- **Final Offline Gates (`.artifacts/down12/final2`):** `./scripts/run-task-gates.ps1 -OutDir .artifacts/down12/final2 -Phase final -FocusedProject infra -FocusedFilter 'FullyQualifiedName~ActualResultInputsDowngradeTests'` -> `ALL_PASSED=True` (`cpu_count=16`, `max_cpu_count=0`, `max_parallel_threads=0`, `skip_style=true`):
  - `diff-check`: EXIT 0 (`0.11s`) | `git-status`: EXIT 0 (`0.09s`) | `build` (Release, incl. `Postgres.IntegrationTests`): EXIT 0 (`19.54s`, `0W/0E`)
  - `focused` (`ActualResultInputsDowngradeTests`): EXIT 0 (`8.83s`, `2/2` passed) — `.artifacts/down12/final2/trx-focused/focused.trx`
  - `app` (`Application.Tests`): EXIT 0 (`3.89s`, `1307/1307` passed) — `.artifacts/down12/final2/trx-app/app.trx`
  - `infra` (`Infrastructure.Tests`): EXIT 0 (`55.74s`, `3439/3439` passed, `0` failed, `0` skipped) — `.artifacts/down12/final2/trx-infra/infra.trx` | `CONCURRENT_WALL`: `57.91s`
- **Retained Evidence & Pending:** Initial RED (`.artifacts/down12/red`) and prior blocked run (`.artifacts/down12/final`) preserved. No staging, commits, or live DB runs performed; owned PostgreSQL integration run (`ActualResultInputSchemaTests`) remains pending for Codex. All task writes and commands stopped before publishing `RESULT`.


## Codex acceptance — correction 1 and owned PostgreSQL (2026-12-28)
- Verified Release TRX final2: focused 2/2, Application 1307/1307, Infrastructure 3439/3439.
  All 13 pin diffs are single-value replacements; the Up schema and designer are unchanged.
- Migration gate: dotnet test BrewBotApp.Postgres.IntegrationTests Release --no-build
  --filter FullyQualifiedName~ActualResultInputSchemaTests (MaxCpuCount=0, xUnit threads=4).
  Owned disposable run 2f46cc84f4f544a5acc4c5c4ef23808f under .artifacts/down12/pg-<id>,
  pg.trx: 3/3 passed, exit 0. Real upgrade and legacy Up/Down/Up succeeded. Both guarded
  downgrades failed as intended and preserved data and migration history. TestSupport cleanup
  exit 0; cleanup-report.json HasFailures=false. Not a full persistence or GET run.
- Roll back application code without dropping populated columns. Never clear historical
  values to bypass rejection. Persistent GET databases were not modified or refreshed.
