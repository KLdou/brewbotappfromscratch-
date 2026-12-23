# Report: `P2-USAGE-REPLAY-INTEGRITY` (antigravity)

- **Task ID:** `P2-USAGE-REPLAY-INTEGRITY`
- **Plan:** `D:\Projects\brewbotappfromscratch\docs\superpowers\plans\2026-12-23-usage-replay-integrity.md`
- **Branch / Base commit:** `feat/application` @ `c09bf88ca250694ff0bbb122a40c0f1361890f52`
- **Executor:** Antigravity/Gemini (`file` transport, session `a9529df5-9dba-4400-ba0a-c3a8398527b3`)
- **Date:** 2026-12-23
- **Outcome:** `completed` (all assigned gates passed; awaiting Codex independent acceptance)

## Changed Files (within allowlist)

Modified:
- `server/src/BrewBotApp.Infrastructure/Repositories/BrewSessionUsageAuditSnapshots.cs`
- `server/src/BrewBotApp.Infrastructure/Repositories/BrewSessionUsageWriteRepository.Helpers.cs`
- `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewSessionUsageWriteReplayTests.cs`
- `docs/agent-tools/sessions/usage-and-analysis.md`

Added:
- `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewSessionUsageAuditSnapshotsTests.cs`
- `docs/superpowers/reports/2026-12-23-usage-replay-integrity-antigravity.md`

No table migration, API request, public DTO, GET path, unrelated file, or Git commit was modified/created.

## Summary of Changes

1. **Audit Schema v2 (`BrewSessionUsageAuditSnapshots.cs`):**
   - Bumped `currentSchemaVersion` to `2` while keeping `legacySchemaVersion = 1`.
   - `CreateOperationAudit` always writes `"associationPreview"`:
     - For associate operations (`result.AssociationPreview != null`): persists all 9 fields (`inventoryTransactionId`, `inventoryItemId`, `packageOriginalName`, `transactionKind`, `totalOutgoingAmount`, `alreadyAllocatedAmount`, `remainingAllocatableAmount`, `unit`, `occurredAt`) using canonical `"D"` GUIDs, invariant decimal strings, and roundtrip `"O"` timestamps.
     - For all other operations: writes explicit `"associationPreview": null`.
   - `TryParseOperationAudit` now accepts `bool requireAssociationPreview` (passed from `BrewSessionUsageWriteRepository.Helpers.cs` as `string.Equals(action, associateTxAuditAction, StringComparison.Ordinal)`):
     - Fails closed (`false` -> `CommandFailureKind.InvalidData`, `Field = "IdempotencyKey"`, no exception, clean rollback, zero writes) on null/non-object root, unsupported/wrong-kind `schemaVersion`, non-string/numeric-like/unknown/lowercase/non-`Committed` `status` (strict `TryReadRequiredString` + ordinal equality with `nameof(BrewIngredientUsageOperationStatus.Committed)`), and all nested JSON kind mismatches.
     - For `schemaVersion == 1`: allows absent or explicit `null` `associationPreview`, returns `AssociationPreview = null` (never synthesizes from live state); rejects unexpected non-null `associationPreview`.
     - For `schemaVersion == 2`: requires `"associationPreview"` property; requires explicit `null` when `!requireAssociationPreview`; requires full valid 9-field object when `requireAssociationPreview` using `InventoryAuditJson.TryReadRequiredGuid` (non-empty GUIDs), `InventoryAuditJson.TryReadRequiredNonWhitespaceString` (non-empty, non-whitespace, no `\0`), invariant decimal strings, and roundtrip `DateTimeOffset?`, plus consistency checks: `totalOutgoingAmount > 0`, `0 <= alreadyAllocatedAmount <= totalOutgoingAmount`, `remainingAllocatableAmount == totalOutgoingAmount - alreadyAllocatedAmount`, matching outer `inventoryItemId` and `unit`, and matching `usage.InventoryItemId` and `usage.Unit` when `usage` is present.

2. **Tool Card (`docs/agent-tools/sessions/usage-and-analysis.md`):**
   - Documented `schemaVersion = 2` exact replay semantics for `brew_session_associate_transaction`, the `schemaVersion = 1` legacy limitation (`AssociationPreview = null`, never synthesized from live state), and fail-closed `InvalidData` (`IdempotencyKey`) rules.

3. **Tests:**
   - `BrewSessionUsageWriteReplayTests.cs`:
     - `AssociateStandaloneTransactionAsync_replay_preserves_original_full_preview_after_subsequent_allocation` (BRE-06: associate 60 of 100, then 20 under a different key, replay first with original version -> returns exact original 9-field preview `already=0, remaining=100` and original `Usage`, zero writes/recalcs, clean rollback; verifies stored audit `schemaVersion = 2`).
     - `Replay_fails_closed_as_InvalidData_without_exception_or_writes_on_malformed_or_non_committed_audits` (via real repository calls + legacy v1 record replay).
     - `Legacy_v1_associate_replay_returns_null_preview_without_synthesizing_from_live_state`.
   - `BrewSessionUsageAuditSnapshotsTests.cs` (28 tests): v2 roundtrip (associate with 6-decimal precision and microsecond timestamp + non-associate explicit null), v1 compatibility and corrupt v1 preview rejection, non-object/null roots, unsupported/wrong-kind `schemaVersion`, non-string/numeric-like/unknown/non-`Committed` `status`, missing/wrong-kind `associationPreview`, wrong nested JSON kinds, empty/blank/`\0` identifiers, outer/`usage` mismatches, invalid amount math, and corrupt nested kinds in `usage`/`affectedPlans`/`warnings`.

## RED Evidence (before implementation)

- Log: `.artifacts/usage-501/red/red-tests.log`
- TRX: `.artifacts/usage-501/red/Kanstantsin_DESKTOP-GC5CBVH_2026-12-23_17_55_18_net10.0.trx`
- Counters: `total=8 executed=8 passed=6 failed=2 skipped=0` (`exit=1`, elapsed `26.19s`)
- Behavioral failures:
  1. `AssociateStandaloneTransactionAsync_replay_preserves_original_full_preview_after_subsequent_allocation`: `Assert.Equal() Failure: Values differ Expected: 2 Actual: 1` (stored audit lacked schema v2 and `associationPreview`).
  2. `Replay_fails_closed_as_InvalidData_without_exception_or_writes_on_malformed_or_non_committed_audits`: `System.InvalidOperationException : The requested operation requires an element of type 'String', but the target element has type 'Number'.` (called `statusEl.GetString()` without checking `JsonValueKind.String`).

## Intermediate Failure Fixed Before Final Run

- Initial full run (`.artifacts/usage-501/gates/07-infra-tests.log`): `total=3021 passed=2993 failed=28 skipped=0`. All 28 failures were `TypeInitializationException` in the new `BrewSessionUsageAuditSnapshotsTests` due to passing `123000` instead of `123` as the `millisecond` argument in `DateTimeOffset`. Fixed with `new DateTimeOffset(2026, 12, 23, 13, 30, 15, 123, TimeSpan.Zero).AddTicks(4560)` to preserve microsecond precision, then re-ran `csharpier`, `check-code-style.ps1`, `git diff --check`, `Release` build, and full `BrewBotApp.Infrastructure.Tests`.

## Final Verification Gates

- Logical processors: `16`
- Concurrency: build `-m`; test `RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`

Initial style/format pass (`.artifacts/usage-501/gates/`):
- `dotnet tool restore`: `exit=0`, `0.40s`
- `dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore`: `exit=0`, `33.38s`
- `dotnet csharpier format .`: `exit=0`, `1.50s`
- `./scripts/check-code-style.ps1`: `exit=0`, `39.36s`
- `git diff --check`: `exit=0`, `0.06s`

Final pass after test timestamp fix (`.artifacts/usage-501/gates-final/`):
- `dotnet csharpier format server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewSessionUsageAuditSnapshotsTests.cs`: `exit=0`, `1.10s`
- `./scripts/check-code-style.ps1`: `exit=0`, `37.70s`
- `git diff --check`: `exit=0`, `0.06s`
- `dotnet build server/BrewBotApp.slnx -c Release -m`: `exit=0`, `7.50s` (`0 Warning(s)`, `0 Error(s)`)
- `dotnet test server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj -c Release --no-build --logger trx --results-directory .artifacts/usage-501/gates-final/trx-20261223-150041 -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`: `exit=0`, `153.57s`

Test summary line:
`BrewBotApp.Infrastructure.Tests (Release, --no-build): PASS passed=3021 failed=0 skipped=0 total=3021 executed=3021 elapsed=153.57s exit=0`

Current-run TRX:
`D:\Projects\brewbotappfromscratch\.artifacts\usage-501\gates-final\trx-20261223-150041\Kanstantsin_DESKTOP-GC5CBVH_2026-12-23_18_01_31_net10.0.trx`
- All 31 new/added tests verified `Passed` in current-run TRX (`31/31`).

## Scope Exclusions & Limitations

- Per `docs/decisions/2026-10-11-targeted-integration-tests.md` and the plan: no GET path or database schema changed, so no GET or mutating PostgreSQL integration suites were run.
- Existing `schemaVersion = 1` audit rows remain replayable with `AssociationPreview = null`; legacy snapshots did not store the preview and are never reconstructed from live state.

## Cleanup & Retained Evidence

- No stray files created outside the allowlist and `.artifacts/usage-501/`.
- Retained under ignored `.artifacts/usage-501/` for Codex independent acceptance:
  - `red/` (RED log and TRX)
  - `gates/` (initial format/style/build/test logs and TRX)
  - `gates-final/` (final style/diff/build/test logs and TRX)
- No cleanup failures.

## Stop Confirmation

All task commands, builds, test runs, and file writes for `P2-USAGE-REPLAY-INTEGRITY` have stopped. No Git commit, merge, or push was performed.
