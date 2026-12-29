# Report: P2-NTF-SCHEMA-C2 (Antigravity)

- **Task:** `P2-NTF-SCHEMA-C2` (`sequence = 1101`, base `HEAD = 0648570bae3e5b1c1959177e8ea6fd0446a9c8f4`, branch `feat/application`)
- **Outcome:** `completed`
- **tests_final:** `true`

## Changes in C2 (on top of P2-NTF-SCHEMA + C1)
- `server/tests/BrewBotApp.Postgres.IntegrationTests/Schema/ActualResultInputSchemaTests.cs`: Kept pinned to `20261215090725_ActualResultInputs`; projected exact second-migration columns (`Id`, `BoilStepId`) on all three `BrewSessionRow` reads (including `storedSession`) and replaced the line 271 entity load/update with a scoped `ExecuteUpdateAsync` asserting exactly 1 updated row.
- `server/tests/BrewBotApp.Postgres.IntegrationTests/Commands/PostgresCommandTestServiceCollectionExtensions.cs`: Mirrored scoped `IBrewSessionBoilStepWriteRepository` and `IBrewActualResultWriteRepository` registrations from `DependencyInjection.cs:222,255`; preserved `ValidateScopes` and `ValidateOnBuild`; no production changes.
- `server/tests/BrewBotApp.Postgres.IntegrationTests/Schema/SessionReminderStepsSchemaTests.cs`: Verified fixed `recipe.state = 'Saved'` seed (from end of C1) against real PostgreSQL 18.6.
- `docs/architecture/schema/verification-session-reminder-steps-2026-12-29.md`: Recorded full passing `SchemaChanged` evidence from run `a29aee24ba274da1a8a3aaa9993f90c5`. Preserved both prior reports untouched.

## Verification Evidence
- **CSharpier & Schema Docs:** `dotnet csharpier check` `EXIT=0` on all touched files; `python -B docs/architecture/schema/render.py --check` `EXIT=0` (`74` tables, `1106` columns, `239` FKs, `165` indexes); `dotnet ef migrations has-pending-model-changes` `EXIT=0` (no pending changes).
- **Offline Final Gate (`final3`, `Release`, `cpu_count=16`, `max_cpu_count=0`, `max_parallel_threads=0`):**
  - Command: `scripts/run-task-gates.ps1 -OutDir .artifacts/ntfschema/final3 -Phase final -FocusedProject infra -FocusedFilter 'FullyQualifiedName~SessionReminderSteps|FullyQualifiedName~ModelContractTests|FullyQualifiedName~ReadProvisioningMigrationTargetTests|FullyQualifiedName~GetSeedTests'`
  - `diff-check` `EXIT=0` (`0.25s`), `diff-check-staged` `EXIT=0` (`0.22s`), `build` `EXIT=0` (`7.5s`, `0w/0e`)
  - `focused`: `EXIT=0` (`10.27s`), TRX `35/35` passed (`.artifacts/ntfschema/final3/trx-focused/focused.trx`)
  - `app`: `EXIT=0` (`4.13s`), TRX `1380/1380` passed (`.artifacts/ntfschema/final3/trx-app/app.trx`)
  - `infra`: `EXIT=0` (`65.2s`), TRX `3611/3611` passed (`.artifacts/ntfschema/final3/trx-infra/infra.trx`)
  - Concurrent wall: `65.19s`; `ALL_PASSED=True`; summary: `.artifacts/ntfschema/final3/summary.json`.
- **Owned PostgreSQL `SchemaChanged` Verification (`a29aee24ba274da1a8a3aaa9993f90c5`):**
  - Command: `scripts/verify-persistence.ps1 -EnvFile ./.env -Reason SchemaChanged -PostgresMaxParallelThreads 4`
  - Runner exit: **`0`**, elapsed `738.218s`, `cpu_count=16`, `unit`/`roundtrip` `xUnit.MaxParallelThreads=0`, `postgres` `xUnit.MaxParallelThreads=4`.
  - `build`: `EXIT=0` (`0w/0e`, `2.02s`)
  - `unit`: `EXIT=0`, `3611` passed / `0` failed / `0` skipped (`55s`, `.artifacts/persistence-verification/a29aee24ba274da1a8a3aaa9993f90c5/unit-results/unit.trx`)
  - `postgres`: `EXIT=0`, `138` passed / `0` failed / `0` skipped (`11m 22s`, `.artifacts/persistence-verification/a29aee24ba274da1a8a3aaa9993f90c5/postgres-results/postgres.trx`)
  - `roundtrip`: `EXIT=0`, `13` passed / `0` failed / `0` skipped (`8m 53s`, `.artifacts/persistence-verification/a29aee24ba274da1a8a3aaa9993f90c5/roundtrip-results/roundtrip.trx`)
  - Schema comparison (`schema-exports/schema-comparison.json`): PostgreSQL `18.6`, Npgsql `10.0.3.0`, `74` tables, `1106` columns, `239` FKs, `133` UQs, `372` indexes, `660` CHECKs, `Differences = []`, `EfDifferences = []`, `LiveStructuralSha256 == ReferenceStructuralSha256 == 9b7f8b5fc43231685d479223710c0e8d8a7517274ef18e11e5ec6464cdd19433`.
  - Round-trip coverage (`roundtrip-coverage.json`): `EXIT=0`, `passed = true`, `missingPassingProofTables = []`.
  - Cleanup (`cleanup-report.json`): `EXIT=0`, `HasFailures = false`, `Findings = []`.

## Notes, Hygiene & Stop Confirmation
- An earlier C2 persistence run (`b1e3b8fdbfe6423f9b3ac6f5e371531b`) passed `3611/3611` unit and `137/138` postgres with 1 transient Windows file-lock `UnauthorizedAccessException` in `OwnedDatabaseRegistry.Save` (cleanup `HasFailures = false`); immediate re-run `a29aee24ba274da1a8a3aaa9993f90c5` passed `3762/3762` with `EXIT=0`.
- Persistent GET manifests (`migrationSourceSha256 = b2197639f7c324bc19df1847f2f9b539518e866e5b54ca4201489f0dad93e967`) were updated offline; any live persistent GET DB provisioned against the older hash will flag stale on preflight until separately refreshed (no persistent GET DB or application DB was accessed).
- No files staged or committed; no changes to gate tooling or out-of-allowlist files.
- **Stop confirmation:** All task writes and commands have stopped.

## Codex acceptance
Reviewed scoped DDL and model, constrained historical migration targets, registry
and projection changes, test-only DI, lost-data guard and tests. Independently checked
RED failures, final3 summary and TRX, PostgreSQL TRX, structural hashes, empty diff and
all three cleanup reports. No live GET refresh; preflight drift remains pending.
Retain ignored test evidence locally (automatic cleanup restriction); never commit it.
Follow up separately on verify-persistence failure reporting (Reason variable shadow)
and transient registry contention. Write concurrency tests for reminders on disposable
PostgreSQL explicitly authorized after implementation, not covered by this schema proof.
