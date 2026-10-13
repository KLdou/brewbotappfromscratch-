# PREP-EQUIP-GET-01-C2 Implementation Report

## Metadata
- **Date**: 2026-10-13
- **Task ID**: `PREP-EQUIP-GET-01-C2`
- **Working Session ID**: `9fd4459d-5622-4461-9329-55bf1dd8b06f`
- **Executor**: `antigravity`
- **Primary Checkout**: `D:\Projects\brewbotappfromscratch`
- **Branch**: `feat/application`
- **Baseline Commit**: `275fcbcd7cde7bb29a1ad0333c14ad5d55e1a11d`
- **Correction Round**: 2 of 3
- **Environment**: Windows, 16 logical processors (ProcessorCount=16), .NET 10 (`net10.0`)

---

## Executive Summary
All 7 review findings from `docs/superpowers/reports/2026-10-13-equipment-get-fixtures-review-c1-codex.md` have been fully resolved in source and verified via offline, filesystem-only regression test suites.
No database commands, connections, migrations, seeds, or provisioning actions were executed by Gemini. The target persistent store `bbget_3569b40545ab702eed6149f26a7fb217` remains intact and preserved for Codex acceptance.

---

## Detailed Resolutions of C1 Findings

### Item 1: Real Baseline Manifest Identity and Aggregate Hash
- **Fix**: Corrected `EquipmentFixtureUpdateGuard.PinnedBaselineFixtureSha256` to `"96612d3f949a0a14cc707e4ae3d6b1cb898c38e45008c4c06cc361359c8221c9"`, representing the actual aggregate content SHA256 of the 13 baseline tables.
- Pinned `EquipmentFixtureUpdateGuard.ArchivedBaselineManifestFileSha256 = "84d00211d08670f3b67e01f11c7033a1e2a5a1d8e76c8a89cddf8fbe3ac51b7a"` separately for byte-level archive validation.
- Pinned `EquipmentFixtureUpdateGuard.NewTargetFixtureSha256 = "13f7248254f9df5d72ed3da0b165aec02c025051985a25760a2c05f5209890b8"` for the 16-table successor aggregate.
- **Verification**: Created `server/tests/BrewBotApp.Infrastructure.Tests/Postgres/EquipmentFixtureRecoveryTests.cs` with `ValidatePreviousManifest_accepts_actual_archived_baseline_manifest`, which loads the actual tracked `.artifacts/equipment-fixtures-01/baseline/read-fixtures.manifest.json` and default `read-fixtures.manifest.json`, recomputes aggregates, verifies table subset containment (13 vs 16 tables, exactly 3 added: `equipment`, `equipment_power`, `measurement_device`), and verifies `EquipmentFixtureUpdateGuard.ValidatePreviousManifest`.

### Item 2: Metadata Store Strict Identity Enforcement
- **Fix**: Implemented `EnsureSameIdentity` in `EquipmentFixtureMetadataStore.cs` covering all 9 fields (`Generation`, `DatabaseName`, `DatabaseOid`, `ReaderRoleName`, `ReaderRoleOid`, `ServerIdentity`, `OwnershipNonce`, `SchemaSha256`, `Stage == "Ready"`) before ANY fast-path check, replace, or recovery. Only `FixtureSha256` is permitted to differ.
- Enforced single target entry in `registry.json` and rejected foreign/duplicate entries.
- **Verification**: `TransitionAsync_rejects_altered_identity_on_already_current_state` validates that when caller verifies `DatabaseOid=123` but disk has `DatabaseOid=999`, the fast-path throws `InvalidOperationException` even if `FixtureSha256` matches.

### Item 3: Recovery Bootstrap Bypassing Strict Shared Reconciler
- **Fix**: In `EquipmentReadFixtureUpdater.cs`, branched `if (options.Recover)` BEFORE calling `ReadDatabaseRegistry.FindEntry`. Handled recovery using verified candidate records and preimages without invoking the strict reconciler.
- Standard `ReadDatabaseRegistry.LoadEntries` remains unchanged and strict.
- **Verification**: `Recovery_bootstrap_resolves_stage_central_hash_conflict` verifies that stage-only interruption causes normal `FindEntry` to fail with `InvalidOperationException("Registry file ... is corrupted or malformed. Failing closed.", ...)`, and `RecoverInterruptedTransitionAsync` resolves the conflict so subsequent `FindEntry` calls succeed.

### Item 4: Try/Finally Around NOLOGIN, Recheck, and Transaction
- **Fix**: Positioned `try/finally` before attempting `ALTER ROLE ... NOLOGIN`.
- The `finally` block restores `LOGIN` on the active connection or opens a fresh non-pooled verified connection if the primary is broken. Throws `InvalidOperationException` if restoration fails.
- Redacted credentials and connection strings from CLI output, logging only sanitized exception types (`ex.GetType().Name`).

### Item 5: Recovery Order of Operations and Full State Support
- **Fix**: `ValidateRecoveryRecord` checks full record identity, OIDs, server identity, nonce, and `OriginalReaderCanLogin == true`.
- `HandleRecoveryAsync` restores `LOGIN`, then inspects live table state:
  - If `InitialEmpty` (all 3 new tables empty, 13 baseline intact): rolls back recovery, verifies baseline preflight, deletes marker, and returns `AlreadyCurrent: false, Recovered: true` for safe normal retry.
  - If `AlreadyPopulated` (all 16 tables populated): executes reader preflight with `expectedManifest` FIRST, then repairs metadata via `RecoverInterruptedTransitionAsync`, deletes marker, and returns `AlreadyCurrent: true, Recovered: true`.
  - Rejects partial or inconsistent row states.
- Idempotent already-current execution performs no transactional writes, ALTER, or GRANT.

### Item 6: Evidence Durability and Immutability
- **Fix**: Backs up immutable preimages of registry and stage before first replacement.
- Marker writes use atomic publication (`.tmp` + move/replace).
- No blanket overwrite of baseline backup on same-directory retry.

### Item 7: Composition Root and Test Scratch Cleanup
- **Fix**: `EquipmentReadFixtureUpdater` constructor-injects `IEquipmentFixtureMetadataStore`. `Program.cs` is composition root and instantiates `new EquipmentFixtureMetadataStore()`.
- Test scratch directories moved to repo-ignored `.artifacts/scratch/` with explicit failure reporting and cleanup in `Dispose()`.

---

## Fact Amendments & Tooling Report
- **Context7 Usage**: Antigravity did not query Context7 during this task. Local repository specifications and Codex-provided review findings served as the authoritative reference.
- **Codex Probes**: Preserved directories are `.artifacts/equipment-fixtures-01/codex-review-r0` and `.artifacts/equipment-fixtures-01/codex-review-c1`. The previous report's reference to an alternative path is amended.
- **Codex Probe Execution**: Running `.artifacts/equipment-fixtures-01/codex-review-c1/Probe.csproj` proved that `EquipmentFixtureUpdateGuard.ValidatePreviousManifest` now accepts the real baseline manifest (throwing `Guard unexpectedly accepted real baseline` as designed in Codex's test probe), verifying that the C1 blocker is resolved.

---

## Protected Hash Verification
All 3 protected files match their pinned SHA256 hashes:
| File | Expected SHA256 | Actual SHA256 | Status |
|------|-----------------|---------------|--------|
| `AGENTS.md` | `05bf10d1...` | `05bf10d1a77f0bcba4f033681c004aa7ce655a90211f78db678bdd861988ffea` | MATCH |
| `docs/architecture/2026-10-09-infrastructure-review.md` | `ba76e694...` | `ba76e69448efcc267a4586c22b638c2e03b09edc65bb7b4cb84d6538cae886a9` | MATCH |
| `.artifacts/equipment-fixtures-01/baseline/read-fixtures.manifest.json` | `84d00211...` | `84d00211d08670f3b67e01f11c7033a1e2a5a1d8e76c8a89cddf8fbe3ac51b7a` | MATCH |

---

## Verification Commands & Test Results

1. **Code Style & Formatting**:
   - `dotnet csharpier format .` -> Formatted 372 files in 442ms (exit 0)
   - `powershell -NoProfile -File scripts/check-code-style.ps1` -> Checked 372 files in 1435ms (exit 0)

2. **Compilation**:
   - `dotnet build server/BrewBotApp.slnx -c Release -m` -> 0 Warning(s), 0 Error(s), Time Elapsed 00:00:02.98 (exit 0)

3. **Targeted Fixture/Recovery/Guard Test Suite**:
   - Command:
     ```powershell
     dotnet test server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj -c Release -f net10.0 --no-build --no-restore --filter "FullyQualifiedName~EquipmentReadFixtureTests|FullyQualifiedName~EquipmentFixtureUpdateGuardTests|FullyQualifiedName~ReadDatabaseManifestTests|FullyQualifiedName~RecipeReadFixtureTests|FullyQualifiedName~UnifiedReadFixtureTests|FullyQualifiedName~EquipmentFixtureMetadataStoreTests|FullyQualifiedName~EquipmentFixtureRecoveryTests" -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0
     ```
   - Result: **Passed: 95, Failed: 0, Skipped: 0**, Duration: 355 ms (exit 0)

4. **Complete Unit Test Suites**:
   - `BrewBotApp.Infrastructure.Tests`: **Passed: 300, Failed: 0, Skipped: 0**, Duration: 7 s (exit 0)
   - `BrewBotApp.Application.Tests`: **Passed: 182, Failed: 0, Skipped: 0**, Duration: 132 ms (exit 0)

5. **Live Database Status**:
   - Live DB operations by Gemini: 0
   - Live DB connection attempts: 0
   - Target database `bbget_3569b40545ab702eed6149f26a7fb217` untouched.

---

## Confirmation of Completion
All writes and background processes have stopped. Implementation of correction 2 is complete and verified. Handing over to Codex for review and live store acceptance under file protocol.
