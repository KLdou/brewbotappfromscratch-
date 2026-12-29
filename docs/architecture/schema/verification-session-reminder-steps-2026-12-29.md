# Session reminder steps schema verification — 2026-12-29

Status: **full persistence acceptance gate PASSED (exit 0) for all 74 storage tables** (`3762` passed, `0` failed, `0` skipped; `74/74` round-trip coverage; `0` source/EF/live differences on PostgreSQL 18.6; owned cleanup `HasFailures = false`).

## Scope and migration delta

Migration `20261229113734_SessionReminderSteps` extends `20261007192548_InitialFullSchema` and `20261215090725_ActualResultInputs` (both preserved untouched):

- `brew_session`: three nullable `uuid` columns without defaults or backfill at column orders 18–20 (`mash_in_step_id`, `mash_out_step_id`, `gravity_check_step_id`), three composite FKs (`fk_brew_session_user_id_id_mash_in_step_id`, `fk_brew_session_user_id_id_mash_out_step_id`, `fk_brew_session_user_id_id_gravity_check_step_id`) -> `brew_session_step(user_id, brew_session_id, id)` (`MATCH SIMPLE`, `NOT DEFERRABLE`, `ON DELETE RESTRICT`, `ON UPDATE NO ACTION`), covered by `uq_brew_session_owner` without redundant indexes, preserving independent `boil_step_id` and disambiguated `ByUserIdId*` EF navigations across all four pairs.
- `notification`: extended `ck_notification_value_kind` to include `'WaterSalts'`, `'BoilGravity'`, `'FinalWortGravity'`, `'IodineTest'` alongside `'StepDue'`, `'MashPh'`, `'PlanOverdue'`, `'Custom'`, and added `ck_notification_checkpoint_target` enforcing session-without-step for `WaterSalts` and step-required for `BoilGravity`, `FinalWortGravity`, and `IodineTest`.
- Guarded `Down()`: locks `brew.brew_session` and `brew.notification` in `ACCESS EXCLUSIVE MODE` and rejects lossy downgrade with `check_violation` (`23514`) before any DDL if any of the three checkpoint columns is non-null or any row uses one of the four new notification kinds.
- Combined `MigrationSourceSha256` (all 7 migration/snapshot `.cs` files, LF-normalized): `b2197639f7c324bc19df1847f2f9b539518e866e5b54ca4201489f0dad93e967`.

## Passing Verification Run (`a29aee24ba274da1a8a3aaa9993f90c5`)

From `D:\Projects\brewbotappfromscratch` on branch `feat/application` (base `HEAD = 0648570bae3e5b1c1959177e8ea6fd0446a9c8f4`), with local `.env` outside Git:

```powershell
./scripts/verify-persistence.ps1 -EnvFile ./.env -Reason SchemaChanged -PostgresMaxParallelThreads 4
```

Run ID: `a29aee24ba274da1a8a3aaa9993f90c5`, stored under ignored `.artifacts/persistence-verification/a29aee24ba274da1a8a3aaa9993f90c5/`.

- PostgreSQL: `18.6`
- Npgsql.EntityFrameworkCore.PostgreSQL: `10.0.3.0`
- Logical processors: `16` (`Environment.ProcessorCount = 16`)
- Concurrency: code-style check exit `0`; single Release build with bare `-m` (`0` warnings, `0` errors, `2.02s`); three independent test projects in parallel with `--no-build --no-restore --framework net10.0`, `RunConfiguration.MaxCpuCount=0`, `unit`/`roundtrip` `xUnit.MaxParallelThreads=0`, `postgres` `xUnit.MaxParallelThreads=4`.
- Total runner elapsed: `738.218s`, runner exit: **`0`**.

| Project | Exit | Result | Duration |
| --- | ---: | ---: | ---: |
| `BrewBotApp.Infrastructure.Tests` (`unit`) | 0 | `3611` passed, `0` failed, `0` skipped | `55s` |
| `BrewBotApp.Postgres.IntegrationTests` (`postgres`) | 0 | `138` passed, `0` failed, `0` skipped | `11m 22s` |
| `BrewBotApp.RoundTrip.IntegrationTests` (`roundtrip`) | 0 | `13` passed, `0` failed, `0` skipped | `8m 53s` |
| **Total** | **0** | **`3762` passed, `0` failed, `0` skipped** | **`738.218s`** |

### PostgreSQL catalog, coverage, and cleanup evidence

All three migrations (`20261007192548_InitialFullSchema`, `20261215090725_ActualResultInputs`, `20261229113734_SessionReminderSteps`) applied in order to an owned disposable PostgreSQL 18.6 database through Npgsql. Source SQL catalog, EF design model, and live PostgreSQL catalogs matched with **empty difference lists**:

- Counts: `74` tables, `1106` columns, `239` physical FKs (`238` EF runtime relationships, `50` EF alternate keys), `133` additional UNIQUE constraints, `165` additional indexes (`372` total PostgreSQL indexes including PK/UQ; `246` EF runtime indexes), `660` CHECK constraints.
- Source/live structural SHA-256: `9b7f8b5fc43231685d479223710c0e8d8a7517274ef18e11e5ec6464cdd19433`.
- EF expected/actual structural SHA-256: `7e8b456af5c943cf5cfb92a61fb88a46298d5ec7ea8424b9c8f726acad8c1cc6`.
- Schema comparison report SHA-256: `0936a6aadcf328f88a88079221f7703899f3c33803da3fca567a3788ec83af32`.
- Generated `catalog.json` SHA-256: `eb7f68e144c47b47c7b5164510488297ea5138c050e8b5eb9ef60bd5be7fb53f`.
- Generated `table-register.md` SHA-256: `436dcd59ee2197307722c98fdbdafccbcf4a83fc1848b0a62a801acce249047b`.
- Round-trip table coverage validation: exit `0`, `missingPassingProofTables = []`, `passed = true`.
- Owned-resource cleanup: exit `0`, `HasFailures = false`, `Findings = []`.

No GET suite was executed (`BrewBotApp.Get.IntegrationTests` not run; no GET read path changed; no provision/refresh performed). No application DB, old DB, or persistent GET DB was accessed.
