# Brew measurement persistent GET maintenance wiring

`update-brew-measurement-get-fixtures` applies or recovers the `brew-session-detail-v1` -> `brew-measurement-v1` persistent read-database transition using `BrewPlanReadFixtureUpdater.CreateForTransition(BrewPlanFixtureTransitionDefinition.Measurement)`.

## Command and CLI contract

All four BrewPlan maintenance commands share `Program.RunBrewPlanMaintenanceAsync`:

- `update-brew-plan-get-fixtures`: `Legacy` transition (`baseline-v1` -> `brew-plan-v1`, 48 commands, 18 locked tables, `GRANT SELECT` on `brew.brew_plan_step` and `brew.brew_session`).
- `update-brew-plan-resources-get-fixtures`: `Resources` transition (`brew-plan-v1` -> `brew-plan-resources-v1`, 28 commands, 22 locked tables, `GRANT SELECT` on `brew.brew_plan_equipment`, `brew.brew_plan_water`, `brew.brew_plan_water_addition`, and `brew.water_profile`).
- `update-brew-session-detail-get-fixtures`: `SessionDetail` transition (`brew-plan-resources-v1` -> `brew-session-detail-v1`, 24 commands, 25 locked tables, `GRANT SELECT` on `brew.brew_ingredient_usage`, `brew.brew_session_step`, and `brew.brew_usage_revision`).
- `update-brew-measurement-get-fixtures`: `Measurement` transition (`brew-session-detail-v1` -> `brew-measurement-v1`, 51 commands, 29 locked tables, `GRANT SELECT` on `brew.brew_measurement`, `brew.brew_measurement_selection`, `brew.measurement_correction`, and `brew.measurement_revision`).

Invocation shape:

```powershell
dotnet exec server/tests/BrewBotApp.TestSupport/bin/Release/net10.0/BrewBotApp.TestSupport.dll `
  update-brew-measurement-get-fixtures `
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

1. **Pre-DB validation:** `.agent-exchange/STOP` must not exist; `--settings-file`, `--env-file`, `--evidence-directory` (dedicated fresh child under `.artifacts/brew-plan-fixtures-01` for normal execution, or existing child for `--recover`), and the repository-owned default registry directory must pass path, reparse-point, and recovery-marker checks. `ValidateManifests` verifies `brew-session-detail-v1` (25 tables, fixture SHA-256 `60d0ce8119aa3a02241e1a0522ab97671d063191c421dd72cbe7aee451c42b6c`) and `brew-measurement-v1` (29 tables, fixture SHA-256 `ea1ea896af7f25f9d47515c43242a37ed977830c007d7d662713ed9ab89ee53a`) against fixed assets and current source provenance, with schema SHA-256 `599756cee09a973ee69905254b5ec6e2b746f87d5814d904e6abc23dd57be78b`. The archived predecessor `brew-session-detail-fixtures.pre-measurement.manifest.json` (`5a003ce9022cc28a4b43a62f651898ae613fc1c264eb90e634597fa4c72b0312`) remains untouched historical evidence.
2. **Normal baseline proof (pre-lock):** `ValidateBaseline(..., Measurement)` checks generation, database/reader names, independent database/reader OIDs, server identity, ownership nonce, `Ready` stage, and live schema hash, and checks competing sessions. Before preparing evidence images or disabling reader `LOGIN`, a fresh reader connection proves `brew-session-detail-v1` via `ReadTestDatabase.ValidateAsync` and verifies via parameterized `has_table_privilege` and `has_any_column_privilege` that the pinned reader has no effective `SELECT`, column-only `SELECT`, `SELECT WITH GRANT OPTION`, or non-read privileges on `brew.brew_measurement`, `brew.brew_measurement_selection`, `brew.measurement_correction`, or `brew.measurement_revision`.
3. **Locked transaction (`IsolationLevel.Serializable`):** Acquires `ACCESS EXCLUSIVE` locks on all 29 candidate-covered tables in deterministic order and computes live table facts from `BrewMeasurementReadFixtureProfile` on that transaction connection. The lock-time baseline requires the unchanged 25 `brew-session-detail-v1` table tuples (including eight `domain_operation` rows in the 22-field format with digest `843ab87047a173ae793c9f379a74163bd598572fbac5815d2f4e3fe3bfc181d3`) and four empty added tables (`0` rows, SHA-256 `e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855`), plus absent added-table privileges. Starting a normal invocation on an already-candidate database fails without executing DML.
4. **Accepted batch, grants, and candidate commit:** Executes the 51-command `BrewMeasurementFixtureBatchFactory` batch in exact order (14 operation inserts, 10 header inserts, 11 revision inserts, nine guarded `current_revision_id` updates, four correction inserts, and three selection inserts) without error barriers and verifies 51 individual `RecordsAffected == 1` results. Applies `GRANT SELECT ON TABLE "brew"."brew_measurement", "brew"."brew_measurement_selection", "brew"."measurement_correction", "brew"."measurement_revision" TO "bbgetr_3569b40545ab702eed6149f26a7fb217"`, verifies table-level and column-level `SELECT` with zero non-read or grant-option privileges, runs `SET CONSTRAINTS ALL IMMEDIATE`, and confirms the exact 29-table `brew-measurement-v1` candidate before committing.
5. **Post-commit proof and metadata publication:** Restores reader `LOGIN` through `BrewPlanFixtureReaderGate` (including fresh-session fallback), proves `brew-measurement-v1` and exact added-table ACLs through fresh reader connections, atomically publishes `journal.after.json`, `registry.after.json`, and `settings.after.env` (changing only the `BREWBOT_TEST_READ_FIXTURE_PROFILE` value and preserving encoding/BOM, quoting, comments, whitespace, trailing newline, and credentials), verifies exact file completion, and removes `<generation>.brew-plan-recovery.marker`.

## Outcomes, recovery (`--recover`), and unresolved state

- **Normal success outcome:** Live database holds `brew-measurement-v1` (22 operations, 10 headers, 11 revisions, 4 corrections, 3 selections) with table-level `SELECT`-only grants on the four added tables; settings/journal/registry reflect `brew-measurement-v1` (`ea1ea896af7f25f9d47515c43242a37ed977830c007d7d662713ed9ab89ee53a`); recovery marker is removed while immutable before/after evidence remains for inspection.
- **Recovery (`--recover`) outcome:** Requires the original evidence directory, exact `<generation>.brew-plan-recovery.marker`, six verified image hashes and transition semantics, and live metadata matching either the saved before or after image. Locks all 29 tables without constructing/executing the batch or issuing `GRANT`/`REVOKE`/`INSERT`/`UPDATE`/`DELETE`:
  - **Exact source (`brew-session-detail-v1`) + no effective added-table grants:** restores `LOGIN`, proves `brew-session-detail-v1` and baseline ACLs through fresh reader connections, publishes exact before images, and removes the marker after all three live files match.
  - **Exact fixed candidate (`brew-measurement-v1`) + exact `SELECT`-only added-table grants:** restores `LOGIN`, proves `brew-measurement-v1` and candidate ACLs through fresh reader connections, atomically publishes exact after images, and removes the marker only after all three live files match.
- **Handling unresolved state:** If commit ambiguity, partial metadata publication, unexpected/incomplete table facts, inconsistent ACLs, foreign live metadata, or failed/cancelled reader validation occurs, do **not** delete `<generation>.brew-plan-recovery.marker` or discard the evidence directory (`journal.*.json`, `registry.*.json`, `settings.*.env`) or any retained `.bak` file. Diagnose the database/ACL/metadata state using the preserved evidence, resolve any external blocker or manual partial state, ensure `LOGIN` is restored if gated, and re-run `update-brew-measurement-get-fixtures ... --evidence-directory <original-dir> --recover` once the database and metadata match one of the two valid recovery states.

## Authorization boundary

Preparing this maintenance command and recovery wiring does **not** authorize or perform live execution against the persistent GET database. Running `update-brew-measurement-get-fixtures` (normal or `--recover`) against the owned persistent database requires separate explicit live operation authorization, administrator credentials, and a dedicated `.artifacts/brew-plan-fixtures-01/<step-id>` evidence directory.
