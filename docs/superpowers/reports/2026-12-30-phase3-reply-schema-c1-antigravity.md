# P3-REPLY-SCHEMA-C1 — Antigravity worker report

- Task: `P3-REPLY-SCHEMA-C1` (correction round `1`, branch `feat/telegram-ai`, base `a88c357`, no commits, no external calls).
- Outcome: `incomplete` (`tests_final=false`). All three assigned blockers were reproduced RED, root-caused, and fixed (`TelegramSlashScopeDatabaseTests` 6/6, `TelegramReplyOutboxSchemaTests` 1/1, `FullSchemaTests` 1/1 with 0 diffs, offline `final2` 100% green, script regression green, code-style green, cleanup exit `0`). The full `verify-persistence.ps1` run `5c224c7a...` still exited `1` for three remaining issues documented below.

## Root Causes & Fixes

1. **`TelegramSlashScopeDatabaseTests` (`TryProcessAsync` returning `null`):**
   - Diagnosis (temporary SQL/field trace, `.artifacts/p3schemac1/diag-slash-dump/dump.trx`, then removed): `CLAIM` succeeded (`ver=2`, `17:02:05`), `BIND` succeeded (`ver=3`, `17:02:05`), then `PRE_APPEND` observed `now=2026-12-30T17:00:05Z` vs `row.UpdatedAt=2026-12-30T20:38:05.256192Z` (`LIVE=False`).
   - Cause: `BuildSlashProvider` called `new BrewBotDbContext(options)` without `TimeProvider`, falling back to `TimeProvider.System`. When Claim and Bind ran at the same `clock` tick (`baseTime + 5s`), EF left `UpdatedAt.IsModified == false`, so `BrewBotDbContext.AdvanceConcurrencyVersions()` stamped wall-clock UTC, making `HasLiveMatchingFence` reject `TryAppendPrivateAsync`. Test 1 only passed because Bind ran at `baseTime + 10s`.
   - Fix: `server/tests/BrewBotApp.Postgres.IntegrationTests/Commands/TelegramSlashScopeDatabaseTests.cs` now passes `sp.GetRequiredService<TimeProvider>()` to `BrewBotDbContext` (+ regression assertion `Assert.Equal(firstAttemptAt, afterFirst.UpdatedAt)`). No production `src/` files changed.
2. **`OwnedDatabaseRegistry.Save` Windows `UnauthorizedAccessException`:**
   - Baseline RED (`.artifacts/p3schemac1/red-registry/summary.json`, `3/4` passed): `Save` failed while `ReadEntries` held `File.OpenRead(path)` open (`UnauthorizedAccessException`). Even with `FileShare.Read | FileShare.Delete` alone, `.NET 10`'s `File.Move(overwrite: true)` still threw `UnauthorizedAccessException` (`task-138`).
   - Fix: `server/tests/BrewBotApp.TestSupport/Postgres/OwnedDatabaseRegistry.cs` opens reads with `FileShare.Read | FileShare.Delete` (blocking concurrent in-place writes), exposes internal `ReadEntries(directory, onStreamOpened)` for deterministic overlap tests, and uses `File.Replace(tempPath, path, backupPath)` when `path` exists (`File.Move(overwrite: false)` on initial create; temp & backup cleaned in `finally`).
   - Tests: `server/tests/BrewBotApp.Infrastructure.Tests/Postgres/OwnedDatabaseRegistryTests.cs` (4 tests: atomic replace during open read + snapshot isolation, in-place write `IOException` rejection, fail-closed invalid/null/locked JSON, missing directory).
3. **`scripts/verify-persistence.ps1:123` `$Reason` shadowing:**
   - Baseline RED (`scripts/tests/test-verify-persistence-failure.ps1`, exit `1`): AST-extracted child loop threw `ValidateSetFailure` when assigning `'postgres exited with 1'` to `$reason`.
   - Fix: renamed loop variable to `$failureReason` (lines 123–124 only). All exits, cleanup, reporting, and gate criteria preserved.

## Verification Evidence (logical CPUs: 16)

- Script regression (`./scripts/tests/test-verify-persistence-failure.ps1`): RED exit `1` (`ValidateSetFailure`) -> GREEN exit `0` (`PASS: ... retains -Reason 'SchemaChanged'`).
- Code style (`./scripts/check-code-style.ps1`): exit `0` (`1981` files, `8.99s`).
- `git diff --check`: exit `0` (CRLF warnings only on pre-existing snapshot/manifest).
- Offline `final2` (`.artifacts/p3schemac1/final2/summary.json`, `MaxCpuCount=0`, `MaxParallelThreads=0`, filter `'FullyQualifiedName~Telegram|FullyQualifiedName~OwnedDatabaseRegistry'`): `diff-check` exit `0`, `build` exit `0` (0w/0e, `4.5s`), `focused` exit `0` (`751/751`, `11.04s`), `app` exit `0` (`1965/1965`, `4.72s`), `infra` exit `0` (`4551/4551`, `65.26s`), `ALL_PASSED=True`.
- Full PostgreSQL `./scripts/verify-persistence.ps1 -EnvFile ./.env -Reason SchemaChanged -PostgresMaxParallelThreads 4` (`.artifacts/persistence-verification/5c224c7a280743049ac87e0f926612e8/`, log `.artifacts/p3schemac1/verify-persistence.log`, elapsed `978.804s`, wrapper exit `1`):
  - `code-style` exit `0` (`9.75s`), `build` exit `0` (0w/0e, `4.07s`), `unit` exit `0` (`4551/4551`, `1m 3s`), `roundtrip` exit `0` (`13/13`, `6m 36s`), `cleanup` exit `0` (`HasFailures=false`, 4 leases removed/absent).
  - `postgres`: exit `missing` (`Wait-Job -Timeout 900`), `190/191` passed, `1` failed, `0` skipped (`3` remaining `OwnedDatabaseTests` did not finish within `900s`). **All `TelegramSlashScopeDatabaseTests` (`6/6`), `TelegramReplyOutboxSchemaTests` (`1/1`), `FullSchemaTests` (`1/1`, `0` diffs on PG `18.6` / Npgsql `10.0.3.0`), `InventoryPackageReservationDatabaseTests`, and `BrewSessionSlice7ADatabaseTests` passed.** Zero `UnauthorizedAccessException` in `Save`.
  - First/only `postgres` failure: `OwnedDatabaseTests.Recovery_cleans_a_killed_worker_at_each_durable_allocation_milestone(stage: "RoleCommitted")` at `OwnedDatabaseRegistry.LoadAll():199` (`The owned PostgreSQL registry contains unreadable evidence.`), log `.artifacts/persistence-verification/5c224c7a280743049ac87e0f926612e8/postgres.log`.
  - `roundtrip-coverage.json`: exit `1`, `expectedTableCount: 75`, `missingPassingProofTables: []`, `passed: false` (because `scripts/verify-persistence.ps1:148` hardcodes `74`).

## Remaining Out-of-Scope / Follow-up Items

- **`scripts/verify-persistence.ps1:148`** hardcodes `@($coverage.tables).Count -eq 74` while `persistence-coverage.json` has `75` tables (all 75 proved). Left unchanged per "fix loop variable only".
- **`OwnedDatabaseRegistry.ReadEntries` / `Delete` / `Replace` transient race**: under 4-thread parallel PG execution, `LoadAll()` still threw `unreadable evidence` once (likely concurrent `Delete` between `Directory.GetFiles` and `FileStream` open, or brief `ReplaceFileW` swap window). Consider diagnosing/hardening missing-file-during-scan or `File.Move`/`File.Replace` retry in a follow-up.
- **`verify-persistence.ps1:84` `Wait-Job -Timeout 900`**: `postgres` ran 191/194 tests before hitting 900s (prior run `bc541f85...` completed 194 at ~14m).
- Unselected checks: `BrewBotApp.Get.IntegrationTests` (no GET read path changed; no persistent GET access).
- Prior evidence preserved under `.artifacts/persistence-verification/{08775092...,bc541f85...,5c224c7a...}` and `.artifacts/p3schemac1/{diag-*,red-registry,final,final2,verify-persistence.*}`. Original report untouched.

## Stop Confirmation

- All task file writes, builds, and commands have stopped before publishing `RESULT`.
