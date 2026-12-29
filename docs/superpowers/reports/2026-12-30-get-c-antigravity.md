# P2-GET-C Implementation Report (Antigravity)

- **Task:** `P2-GET-C: offline provisioning command` (`equipment-resources-v1`)
- **Branch:** `feat/application` (no staging or commits performed)
- **tests_final:** `true`
- **All writes/commands stopped:** `true`

## Changes

- `server/tests/BrewBotApp.TestSupport/Postgres/Reads/ReadProvisioningMigrationTarget.cs`: allowed `equipment-resources-v1` custom-seed provisioning pinned to the approved two migrations (`20261007192548_InitialFullSchema`, `20261215090725_ActualResultInputs`).
- `server/tests/BrewBotApp.TestSupport/Postgres/Reads/EquipmentResourcesGetPaths.cs`: fixed checkout-local Git-ignored paths for A, B, C (`.artifacts/persistent-get-databases/equipment-resources-v1/.env.get-tests.local`), predecessor recovery markers (A and B), own marker (C), and `./.env` admin file with reparse-point and target-dir checks.
- `server/tests/BrewBotApp.TestSupport/Postgres/Reads/EquipmentResourcesGetGuard.cs`: pinned 39-table `equipment-resources-v1` manifest (`fixtureSha256=cbcbad9374a03ed0c619a0712adfaa5d6fd91714bba90a4c2b1b96da0a5e8506`), predecessor A/B checks, env override, pending recovery, duplicate Ready target, and identity verification guards.
- `server/tests/BrewBotApp.TestSupport/Postgres/Reads/EquipmentResourcesGetSeed.cs`: layered parameterized `NpgsqlBatch` (`user_settings`, `brew_equipment_use`, `reservation_event`) over `SessionAnalysisGetSeed` in a transaction with `SET CONSTRAINTS ALL IMMEDIATE` and migration pinning.
- `server/tests/BrewBotApp.TestSupport/Postgres/Reads/EquipmentResourcesGetMaintenance.cs`: single-lock orchestration preserving A and B byte-for-byte (with live SELECT preflight and post-provision revalidation), idempotent reuse of validated C, `PrepareReadyUnpublished` recovery marker, and no broad recovery.
- `server/tests/BrewBotApp.TestSupport/Postgres/Reads/EquipmentResourcesGetCommands.cs` & `server/tests/BrewBotApp.TestSupport/Program.cs`: added `prepare-equipment-resources-get --env-file ./.env` CLI routing and redacted diagnostics without changing predecessor CLI behavior.
- `server/tests/BrewBotApp.TestSupport/Postgres/Reads/EquipmentResourcesGetMaintenance.md`: documented exact command, pinned manifests (A/B/C), child-only GET verification, and interrupted publication recovery.
- `server/tests/BrewBotApp.Infrastructure.Tests/Postgres/EquipmentResourcesGet{Command,Seed,Maintenance}Tests.cs`: offline tests for CLI routing/redaction, seed order/types/migrations, create/reuse via fakes, guards before callbacks, wrong identity, env overrides, and interrupted publication.

## Verification

Environment: `CPU_COUNT=16`, `CONFIG=Release`, `RunConfiguration.MaxCpuCount=0`, `xUnit.MaxParallelThreads=0`.

- **Behavioral RED (`scripts/run-task-gates.ps1 -OutDir .artifacts/p2getC/red -Phase baseline -SkipFull -FocusedFilter 'FullyQualifiedName~EquipmentResourcesGetCommandTests' -FocusedProject infra`):**
  - `build`: passed, 0 warnings, 0 errors, `14.03s`, exit `0`.
  - `focused`: failed as expected (unsupported command `prepare-equipment-resources-get`), `0/1` passed (`failed=1`, `skipped=0`), `3.67s`, exit `1`, TRX: `.artifacts/p2getC/red/trx-focused/focused.trx`.
- **Style (`dotnet csharpier check` on all 10 changed C# files):** passed (`1.35s`, exit `0`).
- **Final (`scripts/run-task-gates.ps1 -OutDir .artifacts/p2getC/final2 -Phase final -FocusedFilter 'FullyQualifiedName~EquipmentResourcesGet' -FocusedProject infra`):**
  - `diff-check` / `diff-check-staged` / `git-status`: exit `0` (`0.25s` / `0.22s` / `0.22s`).
  - `build` (`-m`, Release): passed, 0 warnings, 0 errors, `6.76s`, exit `0`.
  - `focused` (`EquipmentResourcesGet`, infra): passed, `26/26` passed (`failed=0`, `skipped=0`), `5.52s`, exit `0`, TRX: `.artifacts/p2getC/final2/trx-focused/focused.trx`.
  - `app` (`Application.Tests`): passed, `1418/1418` passed (`failed=0`, `skipped=0`), `4.92s`, exit `0`, TRX: `.artifacts/p2getC/final2/trx-app/app.trx`.
  - `infra` (`Infrastructure.Tests`): passed, `3749/3749` passed (`failed=0`, `skipped=0`), `64.03s`, exit `0`, TRX: `.artifacts/p2getC/final2/trx-infra/infra.trx` (`CONCURRENT_WALL=64.02s`).
  - Summary: `.artifacts/p2getC/final2/summary.json` (`ALL_PASSED=True`).

## Cleanup, limitations, and pending checks

- No live PostgreSQL server was contacted and no database or `.env.get-tests.local` file was provisioned or modified.
- Temp directories created by unit tests are disposed in `IDisposable.Dispose()`.
- Pending/unselected checks: live provisioning of `equipment-resources-v1` and child-only GET verification against a real PostgreSQL instance (out of scope for `P2-GET-C`).
- All task writes and background commands have stopped.
