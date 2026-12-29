# Report: P2-NTF-SCHEMA-C1 (Antigravity)

- **Task:** `P2-NTF-SCHEMA-C1` (`sequence = 1097`, base `HEAD = 0648570bae3e5b1c1959177e8ea6fd0446a9c8f4`, branch `feat/application`)
- **Outcome:** `blocked` (offline gates 100% green and live PG `FullSchemaTests`/`RoundTrip` passed with 0 schema differences; `verify-persistence.ps1` blocked on 2 out-of-allowlist failures in `Postgres.IntegrationTests`)
- **tests_final:** `false`

## Completed in C1
- **Option A Navigation Names:** Renamed all 4 `brew_session -> brew_session_step` navigation pairs to `BrewSessionStepByUserIdId{Boil,MashIn,MashOut,GravityCheck}StepId` / `BrewSessionByUserIdId{Boil,MashIn,MashOut,GravityCheck}StepIdItems` across `BrewSessionRow.cs`, `BrewSessionStepRow.cs`, `BrewSessionConfiguration.cs`, `navigation-manifest.json`, `20261229113734_SessionReminderSteps.Designer.cs`, `BrewBotDbContextModelSnapshot.cs`, `ActualResultInputMappingTests.cs`, `SessionReminderStepsMappingTests.cs`, and `BrewingRoundTripTests.cs`. `EfSourceSchemaContract` untouched.
- **Projection Contract:** Updated `ActualResultFixtureContractTests.cs` to assert all 21 ordered `BrewSessionRow` properties, exact 18 `ActualResultInputs` columns projected in schema order, and the 3 new `SessionReminderSteps` columns explicitly excluded from SQL.
- **Manifests & Preflight:** Regenerated all 8 active `*.manifest.json` (`migrationSourceSha256 = b2197639f7c324bc19df1847f2f9b539518e866e5b54ca4201489f0dad93e967`), updated 5 `*FixtureProfileTests.cs`, formatted all touched C# files with `dotnet csharpier`, verified `python -B docs/architecture/schema/render.py --check` (`EXIT=0`, `74` tables, `1106` columns, `239` FKs, `165` indexes) and `dotnet ef migrations has-pending-model-changes` (`EXIT=0`, no pending changes).

## Verification Evidence
- **Offline Final Gate (`final2`, `Release`, `cpu_count=16`, `max_cpu_count=0`, `max_parallel_threads=0`):**
  - Command: `scripts/run-task-gates.ps1 -OutDir .artifacts/ntfschema/final2 -Phase final -FocusedProject infra -FocusedFilter 'FullyQualifiedName~SessionReminderSteps|FullyQualifiedName~ModelContractTests|FullyQualifiedName~ReadProvisioningMigrationTargetTests|FullyQualifiedName~GetSeedTests'`
  - `diff-check` `EXIT=0` (`0.26s`), `diff-check-staged` `EXIT=0` (`0.21s`), `build` `EXIT=0` (`7.61s`, `0w/0e`)
  - `focused`: `EXIT=0` (`10.46s`), TRX `35/35` passed (`.artifacts/ntfschema/final2/trx-focused/focused.trx`)
  - `app`: `EXIT=0` (`4.13s`), TRX `1380/1380` passed (`.artifacts/ntfschema/final2/trx-app/app.trx`)
  - `infra`: `EXIT=0` (`60.91s`), TRX `3611/3611` passed (`.artifacts/ntfschema/final2/trx-infra/infra.trx`)
  - Concurrent wall: `60.9s`; `ALL_PASSED=True`; summary: `.artifacts/ntfschema/final2/summary.json`.
- **Owned PostgreSQL `SchemaChanged` Run (`df9f570f8a3c4340951fe8cde5a89774`):**
  - Command: `scripts/verify-persistence.ps1 -EnvFile ./.env -Reason SchemaChanged -PostgresMaxParallelThreads 4`
  - `build`: `EXIT=0` (`0w/0e`, `2.04s`); `unit`: `EXIT=0` (`3611/3611`, `57s`); `roundtrip`: `13/13` passed (`0` failed, `0` skipped, including new `Session_reminder_checkpoint_step_pointers_round_trip_with_distinct_navigations`).
  - **`FullSchemaTests`: PASSED** on PostgreSQL `18.6` / Npgsql `10.0.3.0` with `0` differences (`74` tables, `1106` columns, `239` FKs, `133` UQs, `372` indexes, `660` CHECKs; `LiveStructuralSha256 == ReferenceStructuralSha256 == 9b7f8b5fc43231685d479223710c0e8d8a7517274ef18e11e5ec6464cdd19433`; `EfActualStructuralSha256 == EfExpectedStructuralSha256 == 7e8b456af5c943cf5cfb92a61fb88a46298d5ec7ea8424b9c8f726acad8c1cc6`; `.artifacts/persistence-verification/df9f570f8a3c4340951fe8cde5a89774/schema-exports/schema-comparison.json`).
  - **Cleanup:** `cleanup-report.json` confirmed `HasFailures = false`, `Findings = []`.
  - `postgres`: `EXIT=1` (`92` passed / `46` failed / `0` skipped; `.artifacts/persistence-verification/df9f570f8a3c4340951fe8cde5a89774/postgres-results/postgres.trx`):
    - **2 failures in `SessionReminderStepsSchemaTests` (fixed in allowlist):** seed SQL used `recipe.state = 'Active'` instead of `'Saved'`. Fixed, CSharpier-checked, and Release-built (`0w/0e`), awaiting re-run after blockers clear.

## Blockers (Out-of-Allowlist Files)
1. **`server/tests/BrewBotApp.Postgres.IntegrationTests/Schema/ActualResultInputSchemaTests.cs` (3 failures, not in allowlist):** Migrates an owned DB only to 2nd migration (`20261215090725_ActualResultInputs`), then queries full `BrewSessionRow` via EF (`SELECT b.gravity_check_step_id ...`), failing with `42703: column b.gravity_check_step_id does not exist`. Needs allowlist approval to project only the 2nd-migration columns (`Id`, `BoilStepId`) when reading `brew_session` on a 2-migration DB.
2. **Pre-existing DI validation failure in `BrewBotApp.Postgres.IntegrationTests.Commands.*` (41 failures, not in allowlist):** `ValidateOnBuild` fails because `IBrewSessionBoilStepCommands` requires `IBrewSessionBoilStepWriteRepository` and `IBrewActualResultCommands` requires `IBrewActualResultWriteRepository`, which are not yet registered in Infrastructure DI. Needs Codex decision on how to handle these 41 command-suite tests during `SchemaChanged` verification.
3. **Tooling bug note (not in allowlist):** `scripts/verify-persistence.ps1:123` uses `foreach ($reason in $child.FailureReasons)` which collides with parameter `[ValidateSet(...)] $Reason` when any child fails (cleanup in `finally` still succeeded).

## Pending & Stop Confirmation
- **Pending:** Unblock items #1 and #2 above, re-run `verify-persistence.ps1 -EnvFile ./.env -Reason SchemaChanged -PostgresMaxParallelThreads 4` to exit `0`, and write `docs/architecture/schema/verification-session-reminder-steps-2026-12-29.md`. Initial report preserved untouched.
- **Stop confirmation:** All task writes and commands have stopped.
