# BrewPlan resources persistent GET maintenance wiring

`update-brew-plan-resources-get-fixtures` applies or recovers the `brew-plan-v1` -> `brew-plan-resources-v1` persistent read-database transition using `BrewPlanReadFixtureUpdater.CreateForTransition(BrewPlanFixtureTransitionDefinition.Resources)`.

## Command and CLI contract

Both BrewPlan maintenance commands share `Program.RunBrewPlanMaintenanceAsync`:

- `update-brew-plan-get-fixtures`: `Legacy` transition (`baseline-v1` -> `brew-plan-v1`, 48 commands, 18 locked tables, `GRANT SELECT` on `brew.brew_plan_step` and `brew.brew_session`).
- `update-brew-plan-resources-get-fixtures`: `Resources` transition (`brew-plan-v1` -> `brew-plan-resources-v1`, 28 commands, 22 locked tables, `GRANT SELECT` on `brew.brew_plan_equipment`, `brew.brew_plan_water`, `brew.brew_plan_water_addition`, and `brew.water_profile`).

Invocation shape:

```powershell
dotnet run --project server/tests/BrewBotApp.TestSupport/BrewBotApp.TestSupport.csproj -c Release -- `
  update-brew-plan-resources-get-fixtures `
  --settings-file <path-to-.env.get-tests.local> `
  --env-file <path-to-admin-env> `
  --evidence-directory .artifacts/brew-plan-fixtures-01/<step-id> `
  [--registry-dir .artifacts/persistent-get-databases] `
  [--recover]
```

- Missing/blank values, duplicate flags, unknown flags, or an unrecognized command return exit code `2` before reading configuration or creating an updater.
- Runtime failures (including a non-default `--registry-dir`) return exit code `1` with a fixed redacted summary and exception type.
- Success returns exit code `0` and prints safe database/generation/reader/fixture-hash metadata.

## Prerequisites and runtime invariants

1. **Pre-DB validation:** `.agent-exchange/STOP` must not exist; `--settings-file`, `--env-file`, `--evidence-directory`, and default registry directory must pass path/reparse/marker checks; `ValidateManifests` validates both `brew-plan-v1` and `brew-plan-resources-v1` against accepted snapshots and current source fingerprints.
2. **Normal baseline proof (pre-lock):** `ValidateBaseline(..., Resources)` verifies identity/OIDs/server/nonce/`Ready` stage/schema/source hash; `ReadTestDatabase.ValidateAsync` proves the fresh isolated reader on `brew-plan-v1`, and for `Resources` (`UsesResourceGrantChecks`), verifies via parameterized `has_table_privilege(@role::name, ...)` and `has_any_column_privilege(@role::name, ...)` that the reader has no table or column `SELECT`, non-read privileges, or `SELECT WITH GRANT OPTION` on any of the four added resource tables before preparing recovery images or disabling reader `LOGIN`. `Legacy` preserves its existing normal behavior without the Resources-only pre-lock or locked grant checks.
3. **Locked transaction (`IsolationLevel.Serializable`):** Acquires `ACCESS EXCLUSIVE` locks on all 22 target tables (`GetTransitionTableNames()`), classifies exact 22-table baseline state (`ClassifyData(..., Resources)`), confirms absence of table/column `SELECT`, non-read privileges, and `SELECT WITH GRANT OPTION` on the four added tables, executes the 28-command `BrewPlanResourcesFixtureBatchFactory` batch (`ValidateAffectedRows(..., Resources)`), executes `CreateGrantSql()`, verifies table-level and column-level `SELECT` with zero non-read or `SELECT WITH GRANT OPTION` privileges on the four added tables, runs `SET CONSTRAINTS ALL IMMEDIATE`, and confirms exact 22-table `brew-plan-resources-v1` state before committing.
4. **Recovery (`--recover`):** Validates the `<generation>.brew-plan-recovery.marker` and six immutable images against the selected transition, classifies under the same 18/22-table `ACCESS EXCLUSIVE` locks without executing batch inserts or grants, verifies for `Resources` that the observed locked data state and full table/column/non-read privilege state agree on baseline or candidate, proves the restored reader on the selected profile (`Legacy` baseline recovery retains its existing absent table `SELECT` check on `brew_plan_step` and `brew_session`; `Resources` baseline recovery enforces the full table/column/non-read check on the four added tables), publishes the matching immutable images, and removes the marker only after exact verification.

## Boundaries

Preparing this wiring does not execute maintenance against the live database. Any live `brew-plan-resources-v1` rollout requires separate explicit authorization, admin credentials, and a dedicated evidence directory.
