# Report: P2-NTF-SCHEMA (Antigravity)

- **Task:** `P2-NTF-SCHEMA` (`sequence = 1093`, base `HEAD = 0648570bae3e5b1c1959177e8ea6fd0446a9c8f4`, branch `feat/application`)
- **Outcome:** `blocked` (requires Codex allowlist expansion + navigation policy decision on 2 out-of-scope files)
- **tests_final:** `false`

## Completed Within Allowlist
- **EF Model & Config:** Added nullable `MashInStepId` (`mash_in_step_id`, order 18), `MashOutStepId` (`mash_out_step_id`, order 19), `GravityCheckStepId` (`gravity_check_step_id`, order 20) to `BrewSessionRow`, `BrewSessionStepRow`, `BrewSessionConfiguration` (composite FKs `ON DELETE RESTRICT`, no redundant indexes, preserving `boil_step_id`), extended `NotificationConfiguration` (`ck_notification_value_kind` + `ck_notification_checkpoint_target`), and updated `navigation-manifest.json` (`239` physical FKs, `238` runtime relationships).
- **Migration:** Generated `20261229113734_SessionReminderSteps` (+ `.Designer.cs` + `BrewBotDbContextModelSnapshot.cs`), ordered `AddColumn` to match `ColumnOrder` 18–20, added `LOCK TABLE brew.brew_session, brew.notification IN ACCESS EXCLUSIVE MODE` + lossy-downgrade `DO $$` guards for all 3 columns and 4 new notification kinds before any DDL in `Down()`. Verified `dotnet ef migrations has-pending-model-changes` (`EXIT=0`, no pending changes).
- **Schema Docs & SVGs:** Updated `catalog.py`, `database-map.md`, `docs/architecture/schema/README.md`; ran `python -B docs/architecture/schema/render.py` and `--check` (`EXIT=0`, `74` tables, `1106` columns, `239` FKs, `165` indexes; updated `06-brewing.svg` and `07-communication.svg`).
- **Read Fixture Compatibility:** Added central allowlist `ReadProvisioningMigrationTarget.IsAllowedAssemblyChainForExpectedMigrations` (accepts exact-2 and exact-3 with `20261229113734_SessionReminderSteps` only; rejects arbitrary extras/gaps/live 3-migration DBs), wired into `Resolve`, `ActualResultGetSeed`, `SessionAnalysisGetSeed`, regenerated all 8 active `*.manifest.json` via `BrewBotApp.TestSupport.dll generate-manifest` (`migrationSourceSha256 = ac35fbd1e582fb3a370aeba867642a8d65d1d7d6a9957f805bb1e0d7be851767`), and updated `currentMigrationSourceSha256` in all 5 `*FixtureProfileTests.cs` plus `ReadFixtureSourceDriftTests.cs`.
- **Tests:** Added `SessionReminderStepsMappingTests`, `SessionReminderStepsDowngradeTests`, `SessionReminderStepsSchemaTests`, and updated `ModelContractTests`, `ReadProvisioningMigrationTargetTests`, `ActualResultGetSeedTests`, `SessionAnalysisGetSeedTests`, `FullSchemaTests`, and `BrewingRoundTripTests`. Formatted all touched C# files with `dotnet csharpier`.

## Verification Evidence
- **Behavioral RED:** `scripts/run-task-gates.ps1 -OutDir .artifacts/ntfschema/red -Phase red -FocusedProject infra -FocusedFilter 'FullyQualifiedName~SessionReminderSteps' -SkipFull` -> `build EXIT=0 (0w/0e, 12.98s)`, `focused EXIT=1 (8.83s)`, TRX `2/2` failed (`.artifacts/ntfschema/red/summary.json`, `.artifacts/ntfschema/red/trx-focused/focused.trx`).
- **Offline Gate (`final1`, `Release`, `cpu_count=16`, `max_cpu_count=0`, `max_parallel_threads=0`):**
  - Command: `scripts/run-task-gates.ps1 -OutDir .artifacts/ntfschema/final1 -Phase final -FocusedProject infra -FocusedFilter 'FullyQualifiedName~SessionReminderSteps|FullyQualifiedName~ModelContractTests|FullyQualifiedName~ReadProvisioningMigrationTargetTests|FullyQualifiedName~GetSeedTests'`
  - `diff-check`: `EXIT=0` (`0.25s`), `diff-check-staged`: `EXIT=0` (`0.21s`), `build`: `EXIT=0` (`7.26s`, `0w/0e`)
  - `focused`: `EXIT=0` (`10.45s`), TRX `35/35` passed (`.artifacts/ntfschema/final1/trx-focused/focused.trx`)
  - `app`: `EXIT=0` (`4.55s`), TRX `1380/1380` passed (`.artifacts/ntfschema/final1/trx-app/app.trx`)
  - `infra`: `EXIT=1` (`65.25s`), TRX `3609` passed / `2` failed / `0` skipped (`.artifacts/ntfschema/final1/trx-infra/infra.trx`, `.artifacts/ntfschema/final1/infra.log`, `.artifacts/ntfschema/final1/summary.json`).

## Blockers (Out-of-Allowlist Files)
1. **`ActualResultFixtureContractTests.cs:79` (not in allowlist):** `Actual_result_session_projection_selects_all_18_scalars_with_boil_step_id_last_without_join_or_tracking` asserts `Assert.Equal(18, properties.Length)` against `BrewSessionRow` EF model properties (now `21`). Needs allowlist authorization to assert the first 18 `ActualResultInputs` columns in order and verify the 3 new `SessionReminderSteps` columns are excluded from `ActualResultSessionFixtureQueries`.
2. **`EfSourceSchemaContractTests.Complete_ef_model_matches_catalog_under_fixed_mapping_policy` (also called by `FullSchemaTests`):** Because `brew_session` now has 4 FKs to `brew_session_step`, `EfSourceSchemaContract` requires disambiguated `ByUserIdId*` names for all 4 pairs (`BrewSessionStepByUserIdIdBoilStepId` / `BrewSessionByUserIdIdBoilStepIdItems`, `...MashInStepId`, `...MashOutStepId`, `...GravityCheckStepId`). Needs Codex decision + allowlist expansion:
   - **Option A (recommended):** Rename all 4 `brew_session -> brew_session_step` navigation pairs to `ByUserIdId*` (keeping `EfSourceSchemaContract` untouched) and allowlist `server/tests/BrewBotApp.Infrastructure.Tests/Mapping/ActualResultInputMappingTests.cs` (lines 136–137).
   - **Option B:** Preserve `BrewSessionStep`/`BrewSessionItems` for `boil_step_id` and allowlist `server/tests/BrewBotApp.TestSupport/Schema/EfSourceSchemaContract.cs` to add an exception.

## Pending & Stop Confirmation
- **Pending:** Resolve the 2 blockers above, re-run offline gates (`final2`), run `./scripts/verify-persistence.ps1 -EnvFile ./.env -Reason SchemaChanged -PostgresMaxParallelThreads 4` on dedicated owned test resources, and write `docs/architecture/schema/verification-session-reminder-steps-2026-12-29.md`.
- **Hygiene:** All modified/created files are strictly inside the assigned allowlist; no files staged or committed; no persistent GET or application DB touched.
- **Stop confirmation:** All task writes and commands have stopped.
