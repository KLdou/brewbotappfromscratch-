# APP-MES-08C-DB · Actual Result Inputs Schema — Antigravity Report

- **Task ID**: `APP-MES-08C-DB` (correction round `0`)
- **Mailbox sequence**: claimed `READY 273` -> `RUNNING 274`
- **Session ID**: `8aed98d8-e852-46da-80f3-5577a83a63a9` (`antigravity/file`)
- **Worktree / Branch / Base HEAD**: `D:\Projects\brewbotappfromscratch` / `feat/application` / `0257bd5181e3842ee8491b59ee3c966fe66adc7a`
- **Plan**: `D:\Projects\brewbotappfromscratch\docs\superpowers\plans\2026-12-15-brew-actual-results-schema.md`
- **Outcome**: `incomplete` — **all in-scope schema, EF mapping, migration, PostgreSQL 18.6 catalog comparison, upgrade, constraint, round-trip, coverage, style, formatting, and owned-cleanup checks PASSED**, while the full `./scripts/verify-persistence.ps1 -EnvFile ./.env -Reason SchemaChanged` runner exited with code `1` solely due to three out-of-scope failure classes (GET read-fixture snapshot staleness outside allowlist, two pre-existing Slice 7B/7C seed-order failures outside allowlist, and nine maintenance-gate queue timeouts under full parallel load).

## 1. Checklist Status

### Section 1 — Behavioral RED without DB
- [x] Recorded CPU (`16`), HEAD (`0257bd5181e3842ee8491b59ee3c966fe66adc7a`), `git status --short --branch`, restored dependencies (`dotnet restore server/BrewBotApp.slnx --locked-mode`, `dotnet tool restore`).
- [x] Authored `ActualResultInputMappingTests.cs` against the unmodified EF design model without referencing missing CLR properties.
- [x] Confirmed behavioral RED (`4` discovered, `4` failed, `0` passed, `0` skipped, exit `1`, elapsed `23.319s`, log retained at `.artifacts/APP-MES-08C-DB/red-mapping-tests.log`).
- [x] Re-ran `ActualResultInputMappingTests` after implementation and confirmed GREEN (`4` passed, `0` failed, `0` skipped, exit `0`, elapsed `6.859s`).

### Section 2 — Model & Migration Delta
- [x] Added 7 nullable columns without DB defaults at the end of their tables in `catalog.py` and EF models/configurations (`brew_session.boil_step_id` order 17; `brew_calculation.boil_step_id/boil_step_version/boil_step_status/boil_started_at/boil_ended_at` orders 29–33; `calculation_measurement_input.role` order 7).
- [x] Updated `ck_brew_measurement_selection_value_role` and added `ck_calculation_measurement_input_value_role` with exact 7 roles (`OG`, `FG`, `PreBoilGravity`, `PreBoilVolume`, `PostBoilVolume`, `IntoFermenterVolume`, `PackagedVolume`). Preserved `uq_calculation_measurement_input_input` and added physical `UNIQUE` `uq_calculation_measurement_input_role (user_id, calculation_id, role)` (not part of EF key).
- [x] Added `ck_brew_calculation_value_boil_step_version`, `ck_brew_calculation_value_boil_step_status`, and `ck_brew_calculation_boil_step_snapshot` (preserving equality `boil_started_at <= boil_ended_at` for BRE-08 and allowing unknown bounds for incomplete results).
- [x] Added composite FKs `fk_brew_session_user_id_id_boil_step_id` and `fk_brew_calculation_user_id_brew_session_id_boil_step_id` targeting `brew_session_step(user_id, brew_session_id, id)` (`MATCH SIMPLE`, `NOT DEFERRABLE`, `ON DELETE RESTRICT`, `ON UPDATE NO ACTION`), bidirectional navigations per `ApprovedSchemaMappingPolicy` (`BrewSessionStep` <-> `BrewSessionItems` / `BrewCalculationItems`), `ix_brew_calculation_ref_user_id_brew_session_id_boil_step_id`, and `ix_brew_calculation_history (user_id, brew_session_id, scope, created_at DESC, id DESC)`. Preserved `BrewSessionRow.Id` `ValueGeneratedOnAdd()` so EF metadata matches `EfSourceSchemaContract` without adding policy exceptions.
- [x] Scaffolded `20261215090725_ActualResultInputs` via `dotnet ef migrations add` with local model-only `BREWBOT_DESIGN_CONNECTION` (restored in `finally`), verified `dotnet ef migrations has-pending-model-changes` exit `0`, ordered `brew_calculation` `AddColumn` statements to exact catalog order 29–33, replaced `uq_calculation_measurement_input_role` index operations with `AddUniqueConstraint` / `DropUniqueConstraint`, and preserved `20261007192548_InitialFullSchema{,.Designer}.cs` untouched.
- [x] Verified exact counts: `74` tables, `1103` columns, `236` physical FKs (`235` EF relationships, `50` EF alternate keys), `133` extra UNIQUEs, `165` extra indexes (`372` total PG indexes, `246` EF runtime indexes), `659` CHECKs.

### Section 3 — Persistence Proof & Handoff
- [x] Verified ordered dual-migration upgrade (`20261007192548_InitialFullSchema` -> `20261215090725_ActualResultInputs`) with seeded first-release rows preserving NULLs and enabling `PreBoilGravity` (`ActualResultInputSchemaTests` passed).
- [x] Verified all 7 roles, multiple NULL-role inputs, unknown/duplicate roles, invalid version/status/bounds/partial snapshot/Plan/ActualForecast, and same-owner cross-session + cross-owner step FK rejections with exact SQLSTATE and constraint names (`ConstraintTests` `20/20` passed).
- [x] Verified round-trip provenance immutability after step time mutation (`11:30` -> `11:40`), selection swap/clear, current role change, `ActualForecast` coexistence, incomplete result without invented end time, bidirectional navigations, and microsecond `timestamptz` precision (`BrewBotApp.RoundTrip.IntegrationTests` `12/12` passed, `74/74` table coverage validated).
- [x] Updated schema map, design doc, README, generated catalog/register/modules/SVGs, and `verification-actual-result-inputs-2026-12-15.md`; re-ran `render.py`, `render.py --check`, `git diff --check`, and `git status --short --branch`.
- [ ] Full `./scripts/verify-persistence.ps1 -EnvFile ./.env -Reason SchemaChanged` exit `0` — **NOT MET** (runner exited `1` due to out-of-scope failures listed in Section 5; owned cleanup exited `0` with `HasFailures=false`).

## 2. Changed and Created Files (100% Within Allowlist)

### Infrastructure Persistence & Migration
- `server/src/BrewBotApp.Infrastructure/Persistence/Models/Brewing/BrewSessionRow.cs`
- `server/src/BrewBotApp.Infrastructure/Persistence/Models/Brewing/BrewSessionStepRow.cs`
- `server/src/BrewBotApp.Infrastructure/Persistence/Models/Brewing/BrewCalculationRow.cs`
- `server/src/BrewBotApp.Infrastructure/Persistence/Models/Brewing/CalculationMeasurementInputRow.cs`
- `server/src/BrewBotApp.Infrastructure/Persistence/Configurations/Brewing/BrewSessionConfiguration.cs`
- `server/src/BrewBotApp.Infrastructure/Persistence/Configurations/Brewing/BrewCalculationConfiguration.cs`
- `server/src/BrewBotApp.Infrastructure/Persistence/Configurations/Brewing/BrewMeasurementSelectionConfiguration.cs`
- `server/src/BrewBotApp.Infrastructure/Persistence/Configurations/Brewing/CalculationMeasurementInputConfiguration.cs`
- `server/src/BrewBotApp.Infrastructure/Persistence/navigation-manifest.json`
- `server/src/BrewBotApp.Infrastructure/Persistence/Migrations/BrewBotDbContextModelSnapshot.cs`
- `server/src/BrewBotApp.Infrastructure/Persistence/Migrations/20261215090725_ActualResultInputs.cs` (new)
- `server/src/BrewBotApp.Infrastructure/Persistence/Migrations/20261215090725_ActualResultInputs.Designer.cs` (new)

### Tests
- `server/tests/BrewBotApp.Infrastructure.Tests/Mapping/ActualResultInputMappingTests.cs` (new)
- `server/tests/BrewBotApp.Infrastructure.Tests/Mapping/ModelContractTests.cs`
- `server/tests/BrewBotApp.Postgres.IntegrationTests/Schema/FullSchemaTests.cs`
- `server/tests/BrewBotApp.Postgres.IntegrationTests/Schema/ActualResultInputSchemaTests.cs` (new)
- `server/tests/BrewBotApp.Postgres.IntegrationTests/Persistence/ConstraintTests.cs`
- `server/tests/BrewBotApp.RoundTrip.IntegrationTests/Modules/BrewingRoundTripTests.cs`

### Schema Docs & Generated Artifacts
- `docs/architecture/database-map.md`
- `docs/architecture/2026-10-07-database-design.md`
- `docs/architecture/schema/README.md`
- `docs/architecture/schema/catalog.py`
- `docs/architecture/schema/render.py`
- `docs/architecture/schema/verification-actual-result-inputs-2026-12-15.md` (new)
- Generated by `render.py`: `docs/architecture/schema/catalog.json`, `docs/architecture/schema/table-register.md`, `docs/architecture/schema/modules/01-identity.md` … `09-knowledge-sharing.md`, `docs/architecture/schema/svg/06-brewing.svg`

### Report
- `docs/superpowers/reports/2026-12-15-brew-actual-results-schema-antigravity.md` (new)

Preserved untouched: `20261007192548_InitialFullSchema{,.Designer}.cs`, all GET fixture profiles/snapshots, `.env`, Git index/HEAD, and pre-existing untracked files (`ExternalReview/`, `Label.jpg`, `docs/architecture/2026-10-09-infrastructure-review.md`, `docs/planning/plan for updating roadmap.md`, `external knowledge/`, `transcriber/`).

## 3. Commands, CPU, Concurrency, and Timing

- Logical processors: `16` (`[Environment]::ProcessorCount = 16`, test worker `Environment.ProcessorCount = 16`)
- Concurrency: single Release build with bare `-m`; parallel test projects with `--no-build --no-restore --framework net10.0 -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`.

| Step / Command | Exit | Elapsed | Result |
| --- | ---: | ---: | --- |
| `dotnet restore server/BrewBotApp.slnx --locked-mode` + `dotnet tool restore` | 0 | — | Restored packages and `dotnet-ef 10.0.12`, `csharpier 1.3.0` |
| RED: `dotnet test server/tests/BrewBotApp.Infrastructure.Tests/... -c Release -f net10.0 -m --no-restore --filter "FullyQualifiedName~ActualResultInputMappingTests" -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0` | 1 | `23.319s` | Behavioral RED: `4` failed, `0` passed, `0` skipped (`.artifacts/APP-MES-08C-DB/red-mapping-tests.log`) |
| `dotnet ef migrations add ActualResultInputs ...` + `dotnet ef migrations has-pending-model-changes ...` (with local `BREWBOT_DESIGN_CONNECTION='Host=localhost;Database=model_only'`, restored in `finally`) | 0 | — | Created `20261215090725_ActualResultInputs{,.Designer}.cs`; no pending model changes |
| `dotnet ef migrations has-pending-model-changes` (after `.ValueGeneratedOnAdd()` on `BrewSessionRow.Id`) + `Mapping` test filter | 0 | — | `0` pending model changes; `49/49` Mapping tests passed |
| `dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore` | 0 | — | Clean |
| `dotnet csharpier format .` | 0 | `0.976s` | Formatted `1447` files cleanly |
| `./scripts/verify-persistence.ps1 -EnvFile ./.env -Reason SchemaChanged` (run `24b8b917b32248c8b28e32ddf3b3a1d9`) | 1 | `597.541s` | Build: `0` warnings / `0` errors (`9.54s`); Style: `0`; RoundTrip: `12/12` passed (`8m 20s`), coverage `74/74` exit `0`; Postgres: `114/125` passed (`9m 9s`, all in-scope schema/upgrade/constraint tests passed); Unit: `2220/2374` passed (`1m 43s`, `0` non-GET-snapshot failures); Cleanup: exit `0`, `HasFailures=false` |
| Final `python -B docs/architecture/schema/render.py` | 0 | `0.048s` | `74` tables, `1103` columns, `236` FKs, `165` extra indexes, `21` files |
| Final `python -B docs/architecture/schema/render.py --check` | 0 | `0.192s` | `0` stale files |
| GREEN: `dotnet test server/tests/BrewBotApp.Infrastructure.Tests/... -c Release -f net10.0 -m --no-build --no-restore --filter "FullyQualifiedName~ActualResultInputMappingTests" -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0` | 0 | `6.859s` | `4/4` passed, `0` failed, `0` skipped |
| `git diff --check` | 0 | — | Clean |

## 4. Real PostgreSQL 18.6 Evidence (`24b8b917b32248c8b28e32ddf3b3a1d9`)

- PostgreSQL `18.6`, Npgsql `10.0.3.0`, applied migrations: `20261007192548_InitialFullSchema`, `20261215090725_ActualResultInputs`.
- `schema-comparison.json`: `Differences = []`, `EfDifferences = []`, `74` tables, `1103` columns, `236` FKs, `133` extra UQs, `372` total indexes, `659` CHECKs.
- Source/live structural SHA-256: `3cce0145666383339f90eefd5e4266f2b385e8a3d33473395fb3e5e1f7a07ba8`.
- EF expected/actual structural SHA-256: `dc183f8fad21ccccd1edf5ca80b1ff8648640f4f55d810248b2d369ee6d08436`.
- `catalog.json` SHA-256: `98ea289e8503be0fc6bc479860d05de125629859617c4c40e822b2edda340a32`.
- `table-register.md` SHA-256: `7633e30a73c7d1826194d438c7eef85e556cfea12bf38812bf8403183582ff98`.
- `20261007192548_InitialFullSchema.cs` SHA-256: `728a8ca17974090bb3a298f7c550164353f47094802af27799382588a32bfc37` (unchanged).
- `20261215090725_ActualResultInputs.cs` SHA-256: `91978c74a52eb4ffa351defa2a4d6a81c733dbcdf1ffd7787001ca757db1279c`.
- `cleanup-report.json`: `{"Findings": [], "HasFailures": false}`.
- GET integration suite (`BrewBotApp.Get.IntegrationTests`): **not selected and not run** (no GET read path changed).

## 5. Limitations and Out-of-Scope Runner Failures (For Codex Decision)

1. **GET read-fixture snapshot staleness (`154/2374` failures in `BrewBotApp.Infrastructure.Tests.Postgres.*`)**: `ReadDatabaseManifest.CreateCurrent` hashes all files under `Persistence/Migrations/` (`MigrationSourceSha256`) and compares against pinned GET read-fixture snapshots in `server/tests/BrewBotApp.TestSupport/Postgres/Reads/*`. Adding `20261215090725_ActualResultInputs` makes those snapshots stale, while GET settings/profiles are explicitly excluded from this task's allowlist.
2. **Pre-existing Slice 7B/7C seed-order bug (`2/125` failures in `BrewBotApp.Postgres.IntegrationTests.Commands.BrewSessionSlice7{B,C}DatabaseTests`)**: `SeedSessionAsync` inserts `BrewPlanRow` with non-null `FrozenRevisionId` before inserting `BrewPlanRevisionRow`, violating non-deferrable `fk_brew_plan_user_id_id_frozen_revision_id` (SQLSTATE `23503`). Both files are outside the allowlist.
3. **Maintenance-gate queue timeouts (`9/125` failures in `BrewBotApp.Postgres.IntegrationTests`)**: `OwnedDatabaseMaintenanceGateTimeoutException` ("Owned PostgreSQL maintenance gate queue timed out") occurred under concurrent execution of 125 Postgres tests + 12 RoundTrip tests against one local PostgreSQL instance.
4. **Context7 MCP**: Not required for this task (all EF Core 10 / Npgsql 10 / PostgreSQL 18 patterns were verified directly against repository contracts and live PostgreSQL 18.6 execution).

## 6. Cleanup and Retained Evidence

- **Deleted**: superseded intermediate failed runner directories `.artifacts/persistence-verification/71e0ca3a35ec4fb6bedea737a8db7b1c/` and `.artifacts/persistence-verification/2adc898c963e44d387bf766fceab7d88/`.
- **Retained for Codex independent review**:
  - `.artifacts/APP-MES-08C-DB/red-mapping-tests.log` (behavioral RED proof)
  - `.artifacts/APP-MES-08C-DB/verify-persistence-runner.log` (runner console output, no secrets)
  - `.artifacts/persistence-verification/24b8b917b32248c8b28e32ddf3b3a1d9/` (TRX files, `schema-exports/`, `roundtrip-coverage.json`, `cleanup-report.json`, logs)
- **Owned database cleanup**: exit `0`, `HasFailures=false`, `Findings=[]`.
- **Cleanup failures**: none.

## 7. Stop Confirmation

All task writes and commands have stopped. No credentials were printed or written to reports/Git. No staging, commits, merge, or push were performed. Ready to publish `RESULT` (`outcome = incomplete`, `commands_stopped = true`) and resume scripted wait.
