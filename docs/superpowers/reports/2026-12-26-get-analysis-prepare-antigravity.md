# P2-GET-ANALYSIS-PREPARE — Antigravity/Gemini Report

- **Task ID:** `P2-GET-ANALYSIS-PREPARE`
- **Plan:** `D:\Projects\brewbotappfromscratch\docs\superpowers\plans\2026-12-26-get-analysis-prepare.md`
- **Branch / Base HEAD:** `feat/application` @ `bd820f3b66658b9729beabf784cd57df5d63203c`
- **Session ID:** `3110c073-c8d0-4493-bd8e-632cfea610d5`
- **Mailbox Claim:** sequence `591 -> 592` (`READY -> RUNNING`)
- **Outcome:** `completed` (offline test-only `prepare-session-analysis-get` tooling implemented and unit tested; no DB access, no real settings/registry/credentials accessed, no switch/activation, no production/schema edits, no commits)
- **Logical Processors / Concurrency:** `16` logical CPUs; Release build `-m`; both unit test suites run concurrently with `--no-build -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`.

## Changed Files (All Within Allowlist)

### Modified
- `server/tests/BrewBotApp.TestSupport/Postgres/Reads/ActualResultGetGuard.cs` — extracted explicit-profile overload of `RequireMatchingReadyRegistryEntry(..., expectedProfileId, operation, stage)`; existing 5-arg overload delegates unchanged.
- `server/tests/BrewBotApp.TestSupport/Program.cs` — added exact dispatch for `SessionAnalysisGetCommands.PrepareCommand` and updated `Usage:` line only.

### New
- `server/tests/BrewBotApp.TestSupport/Postgres/Reads/SessionAnalysisGetPaths.cs` — fixed repository-local paths (`.env`, active A `.env.get-tests.local`, predecessor recovery marker `actual-results-v1/operation-state.json`, target dir/settings `session-analysis-v1/.env.get-tests.local`, own marker `session-analysis-v1/operation-state.json`), path-collision/off-root/reparse/Git-ignored checks, and strict unexpected-file check in `session-analysis-v1/`.
- `server/tests/BrewBotApp.TestSupport/Postgres/Reads/SessionAnalysisGetGuard.cs` — pins `session-analysis-v1` (36 tables, schema SHA-256 `3cce0145666383339f90eefd5e4266f2b385e8a3d33473395fb3e5e1f7a07ba8`, fixture SHA-256 `755b9574feb8e94c649e9f5e96be7d4b5546a184fca9a205e6608543fd57911c`, 2 migrations, empty `usage_ledger_allocation` SHA-256 `e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855`), environment-override checks, pending-predecessor/own-recovery checks, `ExistingReadyTargetWithoutSettings` check, provisioned/published/live identity match check, and byte-immutability check.
- `server/tests/BrewBotApp.TestSupport/Postgres/Reads/SessionAnalysisGetMaintenance.cs` — `PrepareAsync` under shared `ReadLifecycleLock`: validates paths/env/manifests/assembly migrations/recovery/registry/target dir; validates A (`actual-results-v1`) read-only with unchanged bytes; reuses completely valid existing B (`session-analysis-v1`, distinct same-server identity, no reprovision); otherwise refuses unlinked `Ready` B, calls `provisionNewGeneration` with `ExpectedServerIdentity = entryA.ServerIdentity`, `SkipBroadRecovery = true`, `AcquireLifecycleLock = false`, `Refresh = true`, and `OnReadyBeforePublish` saving `PrepareReadyUnpublished`; verifies published B/registry/live B/provisioned match; revalidates A live on success; clears only own `operation-state.json`. Retains all evidence on failure.
- `server/tests/BrewBotApp.TestSupport/Postgres/Reads/SessionAnalysisGetCommands.cs` — accepts only `prepare-session-analysis-get --env-file <value>` (exit `2` on invalid/extra/unsupported args), redacts DB/role/generation/secrets/raw exceptions in stdout/stderr (`operation=... stage=... failure=... sqlstate=...`), and wires `ReadTestDatabaseProvisioner` internal overload with `SessionAnalysisGetSeed`.
- `server/tests/BrewBotApp.TestSupport/Postgres/Reads/SessionAnalysisGetMaintenance.md` — documents fixed paths, pinned manifests, `prepare-session-analysis-get --env-file ./.env`, child-only `BREWBOT_TEST_READ_ENV_FILE` GET usage, stale/interrupted recovery, empty-ledger gap, and redaction limits.
- `server/tests/BrewBotApp.Infrastructure.Tests/Postgres/SessionAnalysisGetCommandTests.cs`
- `server/tests/BrewBotApp.Infrastructure.Tests/Postgres/SessionAnalysisGetGuardTests.cs`
- `server/tests/BrewBotApp.Infrastructure.Tests/Postgres/SessionAnalysisGetMaintenanceTests.cs`

## TDD RED Evidence (Before Implementation)

- `red-build-2.log`: `dotnet build server/BrewBotApp.slnx -c Release -m` -> `exit=0`, `10389 ms`.
- `red-infra-bb2dcf98/Kanstantsin_DESKTOP-GC5CBVH_2026-12-26_16_20_27_net10.0.trx` (`FullyQualifiedName~SessionAnalysisGet`): `exit=1`, `passed=4 failed=28 executed=32 total=32`, `elapsed=4299 ms`:
  - `SessionAnalysisGetCommandTests`: 10 invalid-arg theories returned `0` instead of `2`; success output empty; failure/unexpected exceptions returned `0` instead of `1`.
  - `SessionAnalysisGetGuardTests`: missing `ActualResultGetOperationException` on env overrides, path collision, off-root/tracked paths, unexpected target-dir files, pending/own recovery markers, and provisioned identity mismatch.
  - `SessionAnalysisGetMaintenanceTests` + `Guard_rejects_existing_ready_target_without_settings_file`: `ReadDatabaseRegistry.SaveEntry` rejected test fixture entry format (subsequently corrected to match `ReadDatabaseRegistryEntry` field order and 32-hex generation / 48-hex nonce regexes; initial `BREWBOT_TEST_DB_CONNECTION` and `DB_OID` test env keys also corrected to `BREWBOT_TEST_ADMIN_CONNECTION` and `BREWBOT_TEST_READ_DATABASE_OID`).

## Verification Commands & Results

1. **Formatting & style (after final edit):**
   - `dotnet tool restore` -> `exit=0` (`tool-restore.log`)
   - `dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore --include <9 C# files>` -> `exit=0` (`format-style.log`)
   - `dotnet csharpier format <9 C# files>` -> `exit=0` (`csharpier-format.log`); re-formatted `SessionAnalysisGetMaintenanceTests.cs` after key fix (`csharpier-fix2.log`)
   - `./scripts/check-code-style.ps1` -> `exit=0` (`check-code-style-3.log`)
   - `git diff --check` -> `exit=0` (`git-diff-check-3.log`)
2. **Final Release build & unit suites (16 CPUs, `--no-build`, `MaxCpuCount=0`, `MaxParallelThreads=0`):**
   - `dotnet build server/BrewBotApp.slnx -c Release -m` -> `exit=0`, `5788 ms` (`final-build-3.log`)
   - `SessionAnalysisGetMaintenanceTests` targeted probe -> `passed=5 failed=0 executed=5`, `exit=0` (`probe-maint.log`)
   - `BrewBotApp.Application.Tests` — PASS, `passed=1266 failed=0 skipped=0 executed=1266`, `elapsed=3923 ms`, `exit=0` (`.artifacts/get-analysis-prepare-591/green-app-20261226-163208/Kanstantsin_DESKTOP-GC5CBVH_2026-12-26_16_32_11_net10.0.trx`)
   - `BrewBotApp.Infrastructure.Tests` — PASS, `passed=3124 failed=0 skipped=0 executed=3124`, `elapsed=203453 ms`, `exit=0` (`.artifacts/get-analysis-prepare-591/green-infra-20261226-163208/Kanstantsin_DESKTOP-GC5CBVH_2026-12-26_16_32_12_net10.0.trx`; includes `SessionAnalysisGet`: `32/32` passed)
3. **Unselected / deferred checks:** No live PostgreSQL provisioning, database connection, registry mutation, or integration tests were executed (Codex runs actual provisioning after acceptance).

## Limitations & Coverage Notes

- `DefaultExecutePrepareAsync` wires the real `ReadTestDatabaseProvisioner` internal overload, `SessionAnalysisGetSeed`, and `ActualResultGetReader`; offline unit tests verify request wiring via `SessionAnalysisProvisionRequest` and fake reader/provisioner delegates without touching a database.
- `usage_ledger_allocation` remains intentionally empty (`rowCount=0`); populated ledger allocations are a documented coverage gap for a future profile.

## Cleanup, Retained Evidence & Stop Confirmation

- **Cleaned:** Deleted superseded compile-error `red-build.log`, intermediate builds/style logs (`final-build*.log`, `check-code-style{,-2}.log`, `git-diff-check{,-2}.log`, `csharpier-fix.log`), and superseded failed green run directories (`1623*`, `1627*`).
- **Retained under `.artifacts/get-analysis-prepare-591/`:** `red-build-2.log`, `red-infra.*`, `red-infra-bb2dcf98/`, `tool-restore.log`, `format-style.log`, `csharpier-format.log`, `csharpier-fix2.log`, `check-code-style-3.log`, `git-diff-check-3.log`, `final-build-3.log`, `probe-maint*`, `green-app-20261226-163208*`, `green-infra-20261226-163208*`.
- **Stop confirmation:** All task commands and file writes for `P2-GET-ANALYSIS-PREPARE` have stopped before publishing `RESULT` (`sequence = 593`, `outcome = "completed"`, `commands_stopped = true`).

## Codex independent acceptance — REVIEWING 594

- Reviewed the complete patch against the assignment; intervening changes through e28d59c were instructions/docs only. Initial maintenance setup failures are not behavioral RED evidence.
- Extended the reuse test with a second unlinked Ready generation. Infrastructure filter FullyQualifiedName~Reuses_existing_b_only RED 0/1/0, 10.77s including build, exit 1 (no exception). Exclude only the settings-linked generation from the orphan check on reuse and after publication. Simplified child-only reader example.
- Final full tool restore, solution style diagnostics, CSharpier, style check, diff check and Release -m build (8.14s) exit 0. 16 CPUs, concurrent --no-build unit projects with both parallelism settings 0, current TRX:
  - Application PASS 1266/0/0, 3.89s, exit 0.
  - Infrastructure PASS 3124/0/0, 209.09s, exit 0.
- Offline tooling only. No live provisioning, integration suites, switch or database writes. Separate authorized B provisioning remains pending after the user-requested pause; no claim of live proof.
- Removed step-owned logs/TRX under get-analysis-prepare-{591,594,594b} after verification; retained ignored next-step drafts for resume.
