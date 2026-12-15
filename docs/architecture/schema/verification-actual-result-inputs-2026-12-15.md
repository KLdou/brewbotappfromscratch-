# Actual result inputs schema verification — 2026-12-15

Status: **full persistence acceptance gate PASSED (exit 0) for all 74 storage tables** after C1 fixture-compatibility and concurrency-limit fixes (`2545` passed, `0` failed, `0` skipped; `74/74` round-trip coverage; `0` source/EF/live differences on PostgreSQL 18.6; owned cleanup `HasFailures = false`).

## Scope and migration delta

Migration `20261215090725_ActualResultInputs` extends `20261007192548_InitialFullSchema` (preserved untouched):

- `brew_session`: nullable `boil_step_id uuid` (column order 17), composite FK `fk_brew_session_user_id_id_boil_step_id` -> `brew_session_step(user_id, brew_session_id, id)` (`MATCH SIMPLE`, `NOT DEFERRABLE`, `ON DELETE RESTRICT`, `ON UPDATE NO ACTION`), covered by `pk_brew_session` without a redundant index.
- `brew_calculation`: five nullable snapshot columns without defaults at column orders 29–33 (`boil_step_id uuid`, `boil_step_version bigint`, `boil_step_status varchar(40)`, `boil_started_at timestamptz`, `boil_ended_at timestamptz`), three CHECK constraints (`ck_brew_calculation_value_boil_step_version`, `ck_brew_calculation_value_boil_step_status`, `ck_brew_calculation_boil_step_snapshot`), composite FK `fk_brew_calculation_user_id_brew_session_id_boil_step_id` -> `brew_session_step(user_id, brew_session_id, id)`, FK-support index `ix_brew_calculation_ref_user_id_brew_session_id_boil_step_id`, and history index `ix_brew_calculation_history` on `(user_id, brew_session_id, scope, created_at DESC, id DESC)`.
- `brew_measurement_selection`: updated `ck_brew_measurement_selection_value_role` to include `'PreBoilGravity'` alongside the six first-release roles.
- `calculation_measurement_input`: nullable `role varchar(40)` (column order 7), `ck_calculation_measurement_input_value_role`, and physical `UNIQUE` constraint `uq_calculation_measurement_input_role (user_id, calculation_id, role)` alongside existing `uq_calculation_measurement_input_input`.

### Migration source SHA-256 (LF-normalized per `.gitattributes`)

- `20261007192548_InitialFullSchema.cs` (unchanged): `728a8ca17974090bb3a298f7c550164353f47094802af27799382588a32bfc37`
- `20261007192548_InitialFullSchema.Designer.cs` (unchanged): `5378e6111b8d01b787460db65081b6cc3d4cac88769cf27593b571ce7438b4a0`
- `20261215090725_ActualResultInputs.cs` (LF): `c5bc7304c088a776b7c18943640ac5c9e1f76151825baf216946da085be49aae`
- `20261215090725_ActualResultInputs.Designer.cs` (LF): `ff0a627fac141706f69beebbda74d2b26d8ce8c8f44df04eb4b7ec94e06dabc3`
- `BrewBotDbContextModelSnapshot.cs` (LF): `33e575f19bcfa292145491715ce4e7b3b088fe614b774c063138e9c99efc007b`
- Combined `MigrationSourceSha256` (all 5 `.cs` files, Ordinal-sorted LF bytes): `6ea518a5729433d3ebdbf25e2ffd2fb0b11abad23fe6d4a4af15a97c43ee2919` (superseding v1 `b7f28b204ae12a3955d6296b5783777312a6ac81de9f4129f3cefb060aec3892`).

## C1 Passing Verification Run (`60c7646b36314b18aea73848d01fd542`)

From `D:\Projects\brewbotappfromscratch` on branch `feat/application` (base HEAD `0257bd5181e3842ee8491b59ee3c966fe66adc7a`), with local `.env` outside Git:

```powershell
./scripts/verify-persistence.ps1 -EnvFile ./.env -Reason SchemaChanged -PostgresMaxParallelThreads 4
```

Run ID: `60c7646b36314b18aea73848d01fd542`, stored under ignored `.artifacts/persistence-verification/60c7646b36314b18aea73848d01fd542/`.

- PostgreSQL: `18.6`
- Npgsql.EntityFrameworkCore.PostgreSQL: `10.0.3.0`
- EF Core / `dotnet-ef`: `10.0.12`
- .NET SDK: `10.0.401` (`net10.0`, `Release`)
- Logical processors: `16` (`Environment.ProcessorCount = 16`)
- Concurrency: code-style check exit `0`; single Release build with bare `-m` (`0` warnings, `0` errors, `10.62s`); three independent test projects in parallel with `--no-build --no-restore --framework net10.0`, `RunConfiguration.MaxCpuCount=0`, `unit`/`roundtrip` `xUnit.MaxParallelThreads=0`, `postgres` `xUnit.MaxParallelThreads=4` (diagnosed `OwnedDatabaseMaintenanceGate` queue contention limit).
- Total runner elapsed: `684.441s`, runner exit: **`0`**.

| Project | Exit | Result | Duration |
| --- | ---: | ---: | ---: |
| `BrewBotApp.Infrastructure.Tests` (`unit`) | 0 | `2408` passed, `0` failed, `0` skipped | `2m 1s` |
| `BrewBotApp.Postgres.IntegrationTests` (`postgres`) | 0 | `125` passed, `0` failed, `0` skipped | `10m 34s` |
| `BrewBotApp.RoundTrip.IntegrationTests` (`roundtrip`) | 0 | `12` passed, `0` failed, `0` skipped | `7m 22s` |
| **Total** | **0** | **`2545` passed, `0` failed, `0` skipped** | **`684.441s`** |

### PostgreSQL catalog, coverage, and cleanup evidence

Both migrations (`20261007192548_InitialFullSchema`, `20261215090725_ActualResultInputs`) applied in order to an owned disposable PostgreSQL 18.6 database through Npgsql. Source SQL catalog, EF design model, and live PostgreSQL catalogs matched with **empty difference lists**:

- Counts: `74` tables, `1103` columns, `236` physical FKs (`235` EF runtime relationships, `50` EF alternate keys), `133` additional UNIQUE constraints, `165` additional indexes (`372` total PostgreSQL indexes including PK/UQ; `246` EF runtime indexes), `659` CHECK constraints.
- Source/live structural SHA-256: `3cce0145666383339f90eefd5e4266f2b385e8a3d33473395fb3e5e1f7a07ba8`.
- EF expected/actual structural SHA-256: `dc183f8fad21ccccd1edf5ca80b1ff8648640f4f55d810248b2d369ee6d08436`.
- Live catalog export SHA-256: `3cce0145666383339f90eefd5e4266f2b385e8a3d33473395fb3e5e1f7a07ba8`.
- Schema comparison report SHA-256: `0c86bd6cf7b7fc6ae88240348abdf50195e9d7f02102f458cfb0a403078dcdbb`.
- Generated `catalog.json` SHA-256: `98ea289e8503be0fc6bc479860d05de125629859617c4c40e822b2edda340a32`.
- Generated `table-register.md` SHA-256: `7633e30a73c7d1826194d438c7eef85e556cfea12bf38812bf8403183582ff98`.
- Round-trip table coverage validation: exit `0`, `74/74` tables covered, `missingPassingProofTables = []`, `passed = true`.
- Owned-resource cleanup: exit `0`, `HasFailures = false`, `Findings = []`.

## Initial Round-0 Run History (`24b8b917b32248c8b28e32ddf3b3a1d9`)

The earlier round-0 run (`24b8b917b32248c8b28e32ddf3b3a1d9`, elapsed `597.541s`, exit `1`) already matched live PostgreSQL 18.6 catalogs with `0` differences and passed `RoundTrip` (`12/12`, `74/74`), `FullSchemaTests`, `ActualResultInputSchemaTests`, `ConstraintTests` (`20/20`), and `Mapping.*` (`49/49`), but failed `unit` (`154` failures from v1 read-fixture `migrationSourceSha256` staleness and 17-vs-18 `BrewSessionRow` scalar checks) and `postgres` (`2` Slice 7B/7C seed-order `23503` failures and `9` `OwnedDatabaseMaintenanceGateTimeoutException` failures under unrestricted `xUnit.MaxParallelThreads=0`). All three causes were resolved in C1 (`APP-MES-08C-DB-C1`) without weakening any gate, preserving v1 profile SQL/facts and historical archives.

No GET suite was executed (`BrewBotApp.Get.IntegrationTests` not run; no GET read path changed; no provision/refresh performed). No application DB, old DB, or persistent GET DB was accessed.
