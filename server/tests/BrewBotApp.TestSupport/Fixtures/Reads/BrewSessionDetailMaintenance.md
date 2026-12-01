# BrewSession detail persistent GET maintenance wiring

`update-brew-session-detail-get-fixtures` applies or recovers the `brew-plan-resources-v1` -> `brew-session-detail-v1` persistent read-database transition using `BrewPlanReadFixtureUpdater.CreateForTransition(BrewPlanFixtureTransitionDefinition.SessionDetail)`.

## Command and CLI contract

All three BrewPlan maintenance commands share `Program.RunBrewPlanMaintenanceAsync`:

- `update-brew-plan-get-fixtures`: `Legacy` transition (`baseline-v1` -> `brew-plan-v1`, 48 commands, 18 locked tables, `GRANT SELECT` on `brew.brew_plan_step` and `brew.brew_session`).
- `update-brew-plan-resources-get-fixtures`: `Resources` transition (`brew-plan-v1` -> `brew-plan-resources-v1`, 28 commands, 22 locked tables, `GRANT SELECT` on `brew.brew_plan_equipment`, `brew.brew_plan_water`, `brew.brew_plan_water_addition`, and `brew.water_profile`).
- `update-brew-session-detail-get-fixtures`: `SessionDetail` transition (`brew-plan-resources-v1` -> `brew-session-detail-v1`, 24 commands, 25 locked tables, `GRANT SELECT` on `brew.brew_ingredient_usage`, `brew.brew_session_step`, and `brew.brew_usage_revision`).

Invocation shape:

```powershell
dotnet exec server/tests/BrewBotApp.TestSupport/bin/Release/net10.0/BrewBotApp.TestSupport.dll `
  update-brew-session-detail-get-fixtures `
  --settings-file <path-to-.env.get-tests.local> `
  --env-file <path-to-admin-env> `
  --evidence-directory .artifacts/brew-plan-fixtures-01/<step-id> `
  [--registry-dir .artifacts/persistent-get-databases] `
  [--recover]
```

- Missing/blank values, duplicate flags, unknown flags, or an unrecognized command return exit code `2` before reading configuration or creating an updater.
- Runtime failures (including a non-default `--registry-dir`) return exit code `1` with a fixed redacted summary and exception type.
- Success returns exit code `0` and prints safe database/generation/reader/fixture-hash metadata (`database=... generation=... reader=... fixtureSha=... recovered=...`).

## Rollout prerequisites and runtime invariants

1. **Pre-DB validation:** `.agent-exchange/STOP` must not exist; `--settings-file`, `--env-file`, `--evidence-directory` (dedicated fresh or existing child under `.artifacts/brew-plan-fixtures-01`), and the repository-owned default registry directory must pass path, reparse-point, and recovery-marker checks. `ValidateManifests` verifies `brew-plan-resources-v1` (22 tables, fixture SHA-256 `a3911c7e96d325e781cc95c1e277951673c25c45ebd4b1cc238497bc0d7f5367`) and `brew-session-detail-v1` (25 tables, fixture SHA-256 `60d0ce8119aa3a02241e1a0522ab97671d063191c421dd72cbe7aee451c42b6c`) against fixed assets and current source provenance, with schema SHA-256 `599756cee09a973ee69905254b5ec6e2b746f87d5814d904e6abc23dd57be78b`. The archived predecessor `brew-plan-resources-fixtures.pre-session-detail.manifest.json` (`677c9f6f8e9c33a545780deec578af1791b5d2e087996e969be636439f9ef33e`) remains untouched historical evidence.
2. **Normal baseline proof (pre-lock):** `ValidateBaseline(..., SessionDetail)` checks generation, database/reader names, independent database/reader OIDs, server identity, ownership nonce, `Ready` stage, and live schema hash. A fresh reader connection proves `brew-plan-resources-v1` via `ReadTestDatabase.ValidateAsync` and verifies via parameterized `has_table_privilege` and `has_any_column_privilege` that the pinned reader has no effective `SELECT`, column-only `SELECT`, `SELECT WITH GRANT OPTION`, or non-read privileges on `brew.brew_ingredient_usage`, `brew.brew_session_step`, or `brew.brew_usage_revision` before writing immutable recovery images or disabling reader `LOGIN`.
3. **Locked transaction (`IsolationLevel.Serializable`):** Acquires `ACCESS EXCLUSIVE` locks on all 25 candidate-covered tables in deterministic order and computes live table facts from `BrewSessionDetailReadFixtureProfile` on that transaction connection. The lock-time baseline requires the 21 unchanged source facts, the two predecessor `domain_operation` rows encoded in the candidate's 22-field format (`8d734e6266ed1839b85181c4f7906bdcb745608eee8d1002256573d208782d1f`; the old 10-field digest `deefdbf6ffa322b247c974acad663ce35392035de0e35c37de8410f3c153ea11` is rejected), and three empty new tables, plus absent added-table privileges. Starting a normal invocation on an already-candidate database fails without running DML.
4. **Accepted batch, grants, and candidate commit:** Executes the 24-command `BrewSessionDetailFixtureBatchFactory` batch (6 operation inserts, 3 step inserts, 5 usage inserts, 6 usage revision inserts, and 4 guarded `current_revision_id` updates) without error barriers and verifies 24 individual `RecordsAffected == 1` results. Applies `GRANT SELECT ON TABLE "brew"."brew_ingredient_usage", "brew"."brew_session_step", "brew"."brew_usage_revision" TO "bbgetr_3569b40545ab702eed6149f26a7fb217"`, verifies table-level and column-level `SELECT` with zero non-read or grant-option privileges, runs `SET CONSTRAINTS ALL IMMEDIATE`, and confirms the exact 25-table `brew-session-detail-v1` candidate before committing.
5. **Post-commit proof and metadata publication:** Restores reader `LOGIN` through `BrewPlanFixtureReaderGate` (including fresh-session fallback), proves `brew-session-detail-v1` and exact added-table ACLs through fresh reader connections, atomically publishes `journal.after.json`, `registry.after.json`, and `settings.after.env` (changing only the `BREWBOT_TEST_READ_FIXTURE_PROFILE` value and preserving encoding/BOM, quoting, comments, whitespace, trailing newline, and credentials), verifies exact file completion, and removes `<generation>.brew-plan-recovery.marker`.

## Outcomes and recovery (`--recover`)

- **Normal success:** Live database holds `brew-session-detail-v1` (8 operations, 3 steps, 5 usages, 6 usage revisions) with `SELECT`-only grants on the three added tables; settings/journal/registry reflect `brew-session-detail-v1` (`60d0ce8119aa3a02241e1a0522ab97671d063191c421dd72cbe7aee451c42b6c`); recovery marker is removed while immutable before/after evidence remains for inspection.
- **Recovery (`--recover`):** Requires the exact `<generation>.brew-plan-recovery.marker`, six verified image hashes, matching transition scope, and live metadata matching either the saved before or after image. Locks all 25 tables without constructing/executing the batch or issuing `GRANT`/`REVOKE`/`INSERT`/`UPDATE`/`DELETE`:
  - **Exact source with both operations in the 22-field format and no effective added-table grants:** restores `LOGIN`, proves `brew-plan-resources-v1` and baseline ACLs through fresh reader connections, publishes exact before images, and removes the marker after all three live files match.
  - **Exact fixed candidate + exact `SELECT`-only added-table grants:** restores `LOGIN`, proves `brew-session-detail-v1` and candidate ACLs through fresh reader connections, atomically publishes exact after images, and removes the marker only after all three live files match.
  - **Unexpected or incomplete data, inconsistent ACLs, or failed reader proof:** fails before metadata publication, safely restores `LOGIN` if gated, and retains the marker and evidence images.
  - **Interrupted metadata publication:** some files may already hold their exact published images. A later authorized recovery validates each image and completes publication on the side selected by the locked data and ACLs.

## Authorization boundary

Preparing this maintenance command and recovery wiring does **not** authorize or perform live execution against the persistent GET database. Running `update-brew-session-detail-get-fixtures` (normal or `--recover`) against the owned persistent database requires separate explicit live operation authorization, administrator credentials, and a dedicated `.artifacts/brew-plan-fixtures-01/<step-id>` evidence directory.
