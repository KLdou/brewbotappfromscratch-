# PREP-INV-HISTORY-01D Report (Antigravity / Gemini)

- **Task ID:** `PREP-INV-HISTORY-01D`
- **Plan:** [2026-12-03-inventory-history-fixture-maintenance.md](file:///d:/Projects/brewbotappfromscratch/docs/superpowers/plans/2026-12-03-inventory-history-fixture-maintenance.md)
- **Session ID:** `7ad3cd5f-2154-473d-a2f1-aa2a7316790b`
- **Worktree / Branch:** `D:\Projects\brewbotappfromscratch` (`feat/application`, baseline `02143b970408f84d5d2a8ca2ccc4809cddee3d5d`)
- **Outcome:** `completed`

## Summary of Changes

### Offline Maintenance Command, Transition Wiring & Recovery
- Added `BrewPlanFixtureTransitionDefinition.InventoryHistory` in [BrewPlanFixtureTransitionDefinition.cs](file:///d:/Projects/brewbotappfromscratch/server/tests/BrewBotApp.TestSupport/Postgres/Reads/BrewPlanFixtureTransitionDefinition.cs#L96-L106), pinning source `brew-measurement-v1` (`ea1ea896af7f25f9d47515c43242a37ed977830c007d7d662713ed9ab89ee53a`, `29` tables), candidate `inventory-history-v1` (`164d7721ea8c6dd623640c89492f5d7eac2ede49a95a8b9121c967f52a7d63df`, `30` tables), `12` batch commands, and exact additional grant table `["inventory_transaction"]`. Preserved `Legacy`, `Resources`, `SessionDetail`, and `Measurement` unchanged.
- Bound `update-inventory-history-get-fixtures` in [Program.cs](file:///d:/Projects/brewbotappfromscratch/server/tests/BrewBotApp.TestSupport/Program.cs) (dispatch, usage help text, and `RunBrewPlanMaintenanceAsync` transition mapping), preserving all prior commands, argument validation, and exception redaction.
- Added shared `IBrewPlanFixtureBatchFactory` implementation to [InventoryHistoryFixtureBatchFactory.cs](file:///d:/Projects/brewbotappfromscratch/server/tests/BrewBotApp.TestSupport/Postgres/Reads/InventoryHistoryFixtureBatchFactory.cs) without modifying batch ordering or row data.
- Extended [BrewPlanFixtureUpdateGuard.cs](file:///d:/Projects/brewbotappfromscratch/server/tests/BrewBotApp.TestSupport/Postgres/Reads/BrewPlanFixtureUpdateGuard.cs) (`EnsureSupported` and `BuildBaselineTables` -> `BuildSourceWithEmptyAdditionalTables`) to accept `InventoryHistory` using unchanged `29` `brew-measurement-v1` tables and empty `inventory_transaction` (`SHA-256` `e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855`), rejecting any partial/extra/missing/duplicate/drifted facts.
- Extended [BrewPlanReadFixtureUpdater.cs](file:///d:/Projects/brewbotappfromscratch/server/tests/BrewBotApp.TestSupport/Postgres/Reads/BrewPlanReadFixtureUpdater.cs#L33-L72) (`CreateForTransition`, `UsesResourceGrantChecks`, `VerifiesCandidateReaderAddedGrants`) so `InventoryHistory` locks all 30 tables in serializable order, executes the 12-command batch with individual `RecordsAffected == 1` verification, grants `SELECT`-only on `"brew"."inventory_transaction"` to `"bbgetr_3569b40545ab702eed6149f26a7fb217"`, and verifies strict baseline and candidate table/column ACLs.
- Extended [BrewPlanFixtureRecoveryStore.cs](file:///d:/Projects/brewbotappfromscratch/server/tests/BrewBotApp.TestSupport/Postgres/Reads/BrewPlanFixtureRecoveryStore.cs) (`BuildSettingsAfter`) to replace only `BREWBOT_TEST_READ_FIXTURE_PROFILE` from `brew-measurement-v1` to `inventory-history-v1` while preserving unrelated settings bytes/BOM/whitespace/comments/newline state and existing evidence/marker semantics.
- Created runbook [InventoryHistoryMaintenance.md](file:///d:/Projects/brewbotappfromscratch/server/tests/BrewBotApp.TestSupport/Fixtures/Reads/InventoryHistoryMaintenance.md) documenting invocation shape, prerequisites, 30-table lock & 12-command transaction protocol, `GRANT SELECT` scope, `--recover` behavior, unresolved-state handling, and the explicit live-database authorization boundary.

### Behavioral Tests
- [InventoryHistoryMaintenanceWiringTests.cs](file:///d:/Projects/brewbotappfromscratch/server/tests/BrewBotApp.Infrastructure.Tests/Postgres/InventoryHistoryMaintenanceWiringTests.cs): CLI dispatch/help/`RunBrewPlanMaintenanceAsync` argument & redaction tests, `12`-command disconnected batch ordering (`6` `brew.domain_operation` inserts + `6` `brew.inventory_transaction` inserts) and parameter parity, `30`-table lock inventory, exact `GRANT SELECT ON TABLE "brew"."inventory_transaction"` verification, strict ACL flags, and offline guard rejection before DB access.
- [InventoryHistoryTransitionTests.cs](file:///d:/Projects/brewbotappfromscratch/server/tests/BrewBotApp.Infrastructure.Tests/Postgres/InventoryHistoryTransitionTests.cs): Closed definition & unchanged predecessors, baseline identity/ownership/schema validation, preserved `brew-measurement-fixtures.pre-inventory-history.manifest.json` (`d090321137eb4fde4d9299388e07040c0cb89c2fdd48dfebd2d63d475f175ad4`), manifest/source drift rejection, table-order-independent baseline/candidate classification (`28` operations `803ebf825ed6ef4dc51056184291d54ace712050a35462dea832d1956faa5279`, `6` transactions `6b4f06cffcfc6069fc35a66ddb5b33c26764aa0f049afcd2f91203031ca62af1`), 22-field operation & transaction count/digest drift rejection, 12-command per-row `RecordsAffected` enforcement, and `ValidateResourceGrantInspection` ACL checks.
- [InventoryHistoryRecoveryTests.cs](file:///d:/Projects/brewbotappfromscratch/server/tests/BrewBotApp.Infrastructure.Tests/Postgres/InventoryHistoryRecoveryTests.cs): Synthetic before/after image byte fidelity (including UTF-8/UTF-16/UTF-32 BOM, quotes, comments, whitespace, CRLF/LF, trailing newline), preparation rejection of invalid/wrong/duplicate profile keys, registry order & credential preservation, partial metadata replay convergence, wrong-transition marker isolation, missing/tampered/rehashed image rejection, foreign metadata preservation, failed/cancelled reader-proof retention, and full recovery completion clearing the marker.

## Verification Evidence

- **CPU / Concurrency Environment:** `LOGICAL_PROCESSORS=16`; build used `-m`; test runs used `RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`. Both post-build unit filters ran sequentially as required by the plan.
- **TDD RED Run (after minimal compiling `BrewPlanFixtureTransitionDefinition.InventoryHistory` and test creation, before wiring implementation):**
  - Command: `dotnet test server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj -c Release -f net10.0 --filter 'FullyQualifiedName~InventoryHistory|FullyQualifiedName~BrewMeasurementMaintenance|FullyQualifiedName~BrewMeasurementTransition|FullyQualifiedName~BrewMeasurementRecovery|FullyQualifiedName~BrewPlanFixtureMaintenance|FullyQualifiedName~BrewPlanFixtureRecoveryStoreTests|FullyQualifiedName~BrewPlanFixtureReaderGateTests' -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`
  - Exit / Result: Exit `1` (`Failed: 67, Passed: 385, Skipped: 0, Total: 452, Duration: 20 s`). Failures covered CLI help/recognition (exit `2`), `ArgumentOutOfRangeException` on `CreateForTransition`/`ValidateManifests`/`ClassifyData`, and `InvalidOperationException` on `BuildSettingsAfter`. Saved at `.artifacts/inventory-history-fixture-maintenance/red-infrastructure.txt`.
- **Style & Format Verification:**
  - `dotnet tool restore` -> Exit `0`
  - `dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore` -> Exit `0`
  - `dotnet csharpier format server` -> Exit `0` (`Formatted 790 files in 754ms.`)
  - `powershell -NoProfile -NonInteractive -File scripts/check-code-style.ps1` -> Exit `1` (`159` error lines + `3` wrapped lines matching the pre-existing `Calculators/` findings; `0` findings outside `Calculators/`). Log saved at `.artifacts/inventory-history-fixture-maintenance/check-code-style.txt`.
  - `dotnet csharpier check server` -> Exit `0` (`Checked 790 files in 2654ms.`)
  - `dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --verify-no-changes --no-restore` -> Exit `0`
- **Final Solution Build:**
  - Command: `dotnet build server/BrewBotApp.slnx -c Release -m`
  - Exit / Timing: Exit `0`, `0 Warning(s)`, `0 Error(s)`, MSBuild `00:00:05.09` (`ELAPSED_MS=5461`).
- **GREEN Sequential Unit & Source-Drift Verification (`--no-build`):**
  1. Maintenance/Transition/Recovery filter (`FullyQualifiedName~InventoryHistory|FullyQualifiedName~BrewMeasurementMaintenance|FullyQualifiedName~BrewMeasurementTransition|FullyQualifiedName~BrewMeasurementRecovery|FullyQualifiedName~BrewPlanFixtureMaintenance|FullyQualifiedName~BrewPlanFixtureRecoveryStoreTests|FullyQualifiedName~BrewPlanFixtureReaderGateTests`):
     - Exit `0` (`Failed: 0, Passed: 452, Skipped: 0, Total: 452, Duration: 20 s`, `ELAPSED_MS=23449`). Saved at `.artifacts/inventory-history-fixture-maintenance/green-infrastructure.txt`.
  2. Source-drift filter (`FullyQualifiedName~ReadFixtureSourceDriftTests`):
     - Exit `0` (`Failed: 0, Passed: 86, Skipped: 0, Total: 86, Duration: 1 m 17 s`, `ELAPSED_MS=79750`). Saved at `.artifacts/inventory-history-fixture-maintenance/green-source-drift.txt`.
- **Integration Tests Selection (per targeted integration policy):** No database integration suite selected or executed because only the offline maintenance/recovery command wiring, guards, tests, and runbook changed.
- **Diff Whitespace Check:** `git diff --check` -> Exit `0`.

## Limitations, Cleanup & Confirmation

- **Tooling note:** Context7 MCP is unavailable in this IDE session; existing repository maintenance contracts and precedent (`BrewMeasurement` maintenance wiring) were followed directly.
- **Database safety:** Zero database connections, fixture loads, provisioning, refreshes, or live settings edits were performed.
- **Cleanup:** Removed empty `.artifacts/inventory-history-recovery-tests` parent directory left after `SyntheticFiles.Dispose()`. Retained verification logs (`red-infrastructure.txt`, `check-code-style.txt`, `green-infrastructure.txt`, `green-source-drift.txt`) under `.artifacts/inventory-history-fixture-maintenance/` (no credentials or secrets present).
- **Stop confirmation:** All task commands and writes stopped cleanly before publishing `RESULT`.
