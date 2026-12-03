# Inventory history persistent GET maintenance wiring

`update-inventory-history-get-fixtures` applies or recovers the `brew-measurement-v1` -> `inventory-history-v1` persistent read-database transition using `BrewPlanReadFixtureUpdater.CreateForTransition(BrewPlanFixtureTransitionDefinition.InventoryHistory)`.

## Command and CLI contract

All five BrewPlan maintenance commands share `Program.RunBrewPlanMaintenanceAsync`:

- `update-brew-plan-get-fixtures`: `Legacy` transition (`baseline-v1` -> `brew-plan-v1`, 48 commands, 18 locked tables, `GRANT SELECT` on `brew.brew_plan_step` and `brew.brew_session`).
- `update-brew-plan-resources-get-fixtures`: `Resources` transition (`brew-plan-v1` -> `brew-plan-resources-v1`, 28 commands, 22 locked tables, `GRANT SELECT` on `brew.brew_plan_equipment`, `brew.brew_plan_water`, `brew.brew_plan_water_addition`, and `brew.water_profile`).
- `update-brew-session-detail-get-fixtures`: `SessionDetail` transition (`brew-plan-resources-v1` -> `brew-session-detail-v1`, 24 commands, 25 locked tables, `GRANT SELECT` on `brew.brew_ingredient_usage`, `brew.brew_session_step`, and `brew.brew_usage_revision`).
- `update-brew-measurement-get-fixtures`: `Measurement` transition (`brew-session-detail-v1` -> `brew-measurement-v1`, 51 commands, 29 locked tables, `GRANT SELECT` on `brew.brew_measurement`, `brew.brew_measurement_selection`, `brew.measurement_correction`, and `brew.measurement_revision`).
- `update-inventory-history-get-fixtures`: `InventoryHistory` transition (`brew-measurement-v1` -> `inventory-history-v1`, 12 commands, 30 locked tables, `GRANT SELECT` on `brew.inventory_transaction`).

Invocation shape:

```powershell
dotnet exec server/tests/BrewBotApp.TestSupport/bin/Release/net10.0/BrewBotApp.TestSupport.dll `
  update-inventory-history-get-fixtures `
  --settings-file <path-to-.env.get-tests.local> `
  --env-file <path-to-admin-env> `
  --evidence-directory .artifacts/brew-plan-fixtures-01/<step-id> `
  [--registry-dir .artifacts/persistent-get-databases] `
  [--recover]
```

- Missing or blank values, duplicate flags, unknown flags, or an unrecognized command return exit code `2` before reading configuration or creating an updater.
- Runtime failures (including a non-default `--registry-dir`) return exit code `1` with a fixed redacted summary and exception type.
- Success returns exit code `0` and prints safe database/generation/reader/fixture-hash metadata (`database=... generation=... reader=... fixtureSha=... recovered=...`).

## Rollout prerequisites and runtime invariants

1. **Pre-DB validation:** `.agent-exchange/STOP` must not exist; `--settings-file`, `--env-file`, `--evidence-directory` (dedicated fresh child under `.artifacts/brew-plan-fixtures-01` for normal execution, or existing child for `--recover`), and the repository-owned default registry directory must pass path, reparse-point, and recovery-marker checks. `ValidateManifests` verifies `brew-measurement-v1` (29 tables, fixture SHA-256 `ea1ea896af7f25f9d47515c43242a37ed977830c007d7d662713ed9ab89ee53a`) and `inventory-history-v1` (30 tables, fixture SHA-256 `164d7721ea8c6dd623640c89492f5d7eac2ede49a95a8b9121c967f52a7d63df`) against fixed assets and current source provenance, with schema SHA-256 `599756cee09a973ee69905254b5ec6e2b746f87d5814d904e6abc23dd57be78b`. The archived predecessor `brew-measurement-fixtures.pre-inventory-history.manifest.json` (`d090321137eb4fde4d9299388e07040c0cb89c2fdd48dfebd2d63d475f175ad4`) remains untouched historical evidence.
2. **Normal baseline proof (pre-lock):** `ValidateBaseline(..., InventoryHistory)` checks generation, database/reader names, independent database/reader OIDs, server identity, ownership nonce, `Ready` stage, and live schema hash, and checks competing sessions. Before preparing evidence images or disabling reader `LOGIN`, a fresh reader connection proves `brew-measurement-v1` via `ReadTestDatabase.ValidateAsync` and verifies via parameterized `has_table_privilege` and `has_any_column_privilege` that the pinned reader has no effective `SELECT`, column-only `SELECT`, `SELECT WITH GRANT OPTION`, or non-read privileges on `brew.inventory_transaction`.
3. **Locked transaction (`IsolationLevel.Serializable`):** Acquires `ACCESS EXCLUSIVE` locks on all 30 candidate-covered tables in deterministic order and computes live table facts from `InventoryHistoryReadFixtureProfile` on that transaction connection. The lock-time baseline requires the unchanged 29 `brew-measurement-v1` table tuples (including 22 `domain_operation` rows in the 22-field format) and the empty `brew.inventory_transaction` table (`0` rows, SHA-256 `e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855`), plus absent `brew.inventory_transaction` privileges. Starting a normal invocation on an already-candidate database fails without executing DML.
4. **Accepted batch, grants, and candidate commit:** Executes the 12-command `InventoryHistoryFixtureBatchFactory` batch in exact order (6 `brew.domain_operation` inserts followed by 6 `brew.inventory_transaction` inserts) without error barriers and verifies 12 individual `RecordsAffected == 1` results. Applies `GRANT SELECT ON TABLE "brew"."inventory_transaction" TO "bbgetr_3569b40545ab702eed6149f26a7fb217"`, verifies table-level and column-level `SELECT` with zero non-read or grant-option privileges, runs `SET CONSTRAINTS ALL IMMEDIATE`, and confirms the exact 30-table `inventory-history-v1` candidate (28 operations with digest `803ebf825ed6ef4dc51056184291d54ace712050a35462dea832d1956faa5279` and 6 transactions with digest `6b4f06cffcfc6069fc35a66ddb5b33c26764aa0f049afcd2f91203031ca62af1`) before committing.
5. **Post-commit proof and metadata publication:** Restores reader `LOGIN` through `BrewPlanFixtureReaderGate` (including fresh-session fallback), proves `inventory-history-v1` and exact `brew.inventory_transaction` ACLs through fresh reader connections, atomically publishes `journal.after.json`, `registry.after.json`, and `settings.after.env` (changing only the `BREWBOT_TEST_READ_FIXTURE_PROFILE` value and preserving encoding/BOM, quoting, comments, whitespace, trailing newline, and credentials), verifies exact file completion, and removes `<generation>.brew-plan-recovery.marker`.

## Outcomes, recovery (`--recover`), and unresolved state

- **Normal success outcome:** Live database holds `inventory-history-v1` (28 operations, 6 transactions) with table-level `SELECT`-only grants on `brew.inventory_transaction`; settings/journal/registry reflect `inventory-history-v1` (`164d7721ea8c6dd623640c89492f5d7eac2ede49a95a8b9121c967f52a7d63df`); recovery marker is removed while immutable before/after evidence remains for inspection.
- **Recovery (`--recover`) outcome:** Requires the original evidence directory, exact `<generation>.brew-plan-recovery.marker`, six verified image hashes and transition semantics, and live metadata matching either the saved before or after image. Locks all 30 tables without constructing/executing the batch or issuing `GRANT`/`REVOKE`/`INSERT`/`UPDATE`/`DELETE`:
  - **Exact source (`brew-measurement-v1`) + no effective `brew.inventory_transaction` grants:** restores `LOGIN`, proves `brew-measurement-v1` and baseline ACLs through fresh reader connections, publishes exact before images, and removes the marker after all three live files match.
  - **Exact fixed candidate (`inventory-history-v1`) + exact `SELECT`-only `brew.inventory_transaction` grants:** restores `LOGIN`, proves `inventory-history-v1` and candidate ACLs through fresh reader connections, atomically publishes exact after images, and removes the marker only after all three live files match.
- **Handling unresolved state:** If commit ambiguity, partial metadata publication, unexpected/incomplete table facts, inconsistent ACLs, foreign live metadata, or failed/cancelled reader validation occurs, do **not** delete `<generation>.brew-plan-recovery.marker` or discard the evidence directory (`journal.*.json`, `registry.*.json`, `settings.*.env`) or any retained `.bak` file. Diagnose the database/ACL/metadata state using the preserved evidence, resolve any external blocker or manual partial state, ensure `LOGIN` is restored if gated, and re-run `update-inventory-history-get-fixtures ... --evidence-directory <original-dir> --recover` once the database and metadata match one of the two valid recovery states.

## Authorization boundary

Preparing this maintenance command and recovery wiring does **not** select a live target or authorize changing an active database. Executing `update-inventory-history-get-fixtures` (normal or `--recover`) against an owned staged or persistent test generation requires separate explicit live maintenance authorization, administrator credentials, and a dedicated `.artifacts/brew-plan-fixtures-01/<step-id>` evidence directory.
