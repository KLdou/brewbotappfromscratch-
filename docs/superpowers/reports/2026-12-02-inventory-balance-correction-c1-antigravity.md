# Correction Report: Standalone Inventory Balance Correction (`APP-INV-BALANCE-CORRECT-01-C1`)

- **Task ID:** `APP-INV-BALANCE-CORRECT-01-C1`
- **Branch / Base Commit:** `feat/application` at `6dec5af2db57a0547409ee4a294024e7530a368a`
- **Correction Plan:** `D:\Projects\brewbotappfromscratch\docs\superpowers\plans\2026-12-02-inventory-balance-correction-c1.md`
- **Original Plan:** `D:\Projects\brewbotappfromscratch\docs\superpowers\plans\2026-12-02-inventory-balance-correction.md`
- **Executor / Transport:** Antigravity (`antigravity/file`)
- **Date:** `2026-12-02`
- **Outcome:** `completed` (all 5 Codex review findings addressed within the exact C1 write scope, offline replay regression RED→GREEN verified, formatting/style checks and Release build passed, PostgreSQL integration execution remains deferred per policy).

## Addressed Findings

1. **Pool-filter fixture duplicate primary key (`InventoryBalanceDatabaseTests`):**
   - Replaced all 6 reused `planIgnored` arguments in `Pool_shortfall_excludes_foreign_archived_unrelated_other_unit_and_inactive_rows` with distinct `Guid.NewGuid()` brew plan IDs so every `SeedReservationAsync` call inserts a unique `BrewPlanRow`. Verified all callers of `SeedReservationAsync` across `InventoryBalanceDatabaseTests` pass distinct plan IDs, preserving the 27 g `Package` and 40 g `CanonicalPool` expectations.
2. **Scope reuse across uncommitted transactions (`InventoryBalanceDatabaseTests`):**
   - Refactored `Package_errors_no_change_zero_without_archive_max_version_and_flush_failure_rollback` so each of the 7 rejected operations runs in its own fresh `CreateScopedSession(ownerA)`, preventing `EfUnitOfWork.RollbackTransactionBestEffortAsync` from poisoning subsequent rejected-case scopes. Verified all remaining `CreateScopedSession` usages in the file do not reuse a scope after rollback or replay.
3. **Batch-independent flush and rollback verification (`InventoryBalanceDatabaseTests`):**
   - Updated `WriteCountingInterceptor` to count every occurrence of `"INSERT INTO"` and `"UPDATE "` across batched SQL commands (`InsertsObserved >= 3`, `UpdatesObserved >= 1`, `WritesObserved >= 4`).
   - Updated `FailBeforeCommitInterceptor` to query the active PostgreSQL transaction before throwing and assert that all four flushed effects (`1` `domain_operation`, `1` `inventory_transaction`, `1` `domain_audit`, and `inventory_item.current_amount == 0m`) exist before rollback.
   - Added separate-context assertions after rollback (`0` operations/transactions/audits, unchanged `100m` / version `1L`) and after retry (`1` operation, `1` `ManualAdjustment` transaction, `1` audit, `0m` / version `2L` / `ArchivedAt == null`).
4. **Strict replay validation (`InventoryBalanceRepository`, `InventoryBalanceReplayTests`):**
   - Updated `InventoryBalanceRepository.ReplayExistingOperationAsync` to compute `previousAmount = checked(correction.RemainingAmount - replayed.AmountDelta)` catching `OverflowException` as `InvalidData("IdempotencyKey")`, reject `previousAmount > 999999999999.999999m`, reject `AmountDelta` with > 6 fractional places, and reject fractional `AmountDelta` when `InitialUnit == "each"`.
   - Updated `InventoryBalanceRepository.TryParseAlertSnapshot` to reject `shortfalls` arrays longer than 2 elements, replace `Enum.TryParse` with exact ordinal string comparisons (`"Package"` / `"CanonicalPool"` only, rejecting numeric strings and wrong casing), enforce unique scope order (`Package` before `CanonicalPool`, rejecting duplicates and `[CanonicalPool, Package]`), and require `missingAmount <= 999999999999.999999m`.
   - Added offline regression suite `InventoryBalanceReplayTests` using `RepositoryTestUnitOfWork` and intercepted `BrewBotDbContext` (no network/database connection), covering valid `g` (post-archive/mutation) and `each` replay controls plus 8 corrupt-history rejection cases.
5. **Concurrency assertions and stale-version race (`InventoryBalanceDatabaseTests`):**
   - Added separate-context count assertions after `same-key-race` confirming `1` `DomainOperationRow`, `1` `InventoryTransactionRow`, and `1` `DomainAuditRow`.
   - Added a discriminating same-package, different-key stale-version race (`stale-race-1` vs `stale-race-2`, both targeting `package1` at version `3L`) with `CommitBarrierInterceptor`, `LockAttemptObserverInterceptor`, bounded 15s/30s waits, worker draining, and separate-context assertions confirming `1` committed `DomainOperationRow`, `1` committed `ManualAdjustment` ledger row (`30m`, version `4L`), and `Conflict(ExpectedConcurrencyVersion)` on the second caller.

## Changed and Added Files (C1 Scope)

- **Modified (Infrastructure):** `server/src/BrewBotApp.Infrastructure/Repositories/InventoryBalanceRepository.cs` (replay validation only)
- **Modified (Postgres Tests, compiled only):** `server/tests/BrewBotApp.Postgres.IntegrationTests/Commands/InventoryBalanceDatabaseTests.cs`
- **Added (Infrastructure Tests):** `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/InventoryBalanceReplayTests.cs`
- **Added (Report):** `docs/superpowers/reports/2026-12-02-inventory-balance-correction-c1-antigravity.md`

*(Original balance contract, `docs/agent-tools/`, and original report `docs/superpowers/reports/2026-12-02-inventory-balance-correction-antigravity.md` were preserved intact.)*

## Verification Evidence

### 1. Offline Replay Validation Regression (RED → GREEN)

- **RED (before `InventoryBalanceRepository.cs` replay-validation fixes):**
  `dotnet test server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj -c Release -f net10.0 --filter 'FullyQualifiedName~InventoryReceiptRegistrationTests|FullyQualifiedName~InventoryBalanceRegistrationTests|FullyQualifiedName~InventoryBalanceReplayTests' -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`
  - **Exit code:** `1`
  - **Outcome counts:** `Failed: 6, Passed: 6, Skipped: 0, Total: 12` (Duration: `5 s`, Total elapsed: `18,349 ms`).
  - **Failing cases (all expected `CommandError { Kind = InvalidData, Field = IdempotencyKey }`, actual `null`):**
    1. `previous-exceeds-numeric-18-6`
    2. `each-fractional-delta`
    3. `audit-duplicate-package-scope`
    4. `audit-duplicate-pool-scope`
    5. `audit-reversed-scope-order`
    6. `audit-numeric-enum-string`

### 2. Formatting and Code Style Checks (After Final C1 Edits)

- `dotnet tool restore` -> Exit code `0` (`dotnet-ef` `10.0.12`, `csharpier` `1.3.0`).
- `dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore` -> Exit code `0`.
- `dotnet csharpier format server` -> Exit code `0` (`Formatted 757 files in 849ms.`).
- `powershell -NoProfile -NonInteractive -File scripts/check-code-style.ps1` -> Exit code `1` (`Checked 920 files in 3174ms.`); `dotnet format style ... --verify-no-changes` passed, and all CSharpier formatting findings were exclusively in pre-existing untracked `.\Calculators\BrewingCalculations\...` outside this assignment.
- `dotnet csharpier check server` -> Exit code `0` (`Checked 757 files in 2521ms.`).
- `dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --verify-no-changes --no-restore` -> Exit code `0`.

### 3. Final Solution Build & Concurrent GREEN Unit Tests

- **Logical processors (`[Environment]::ProcessorCount`):** `16`
- **Build concurrency:** bare `-m`
- **Test concurrency:** `RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`, running the two independent unit test projects concurrently with `--no-build --no-restore`.

1. **Solution Release build:**
   `dotnet build server/BrewBotApp.slnx -c Release -m`
   - **Exit code:** `0` (`0 Warning(s)`, `0 Error(s)`).
   - **MSBuild elapsed / Total command elapsed:** `00:00:19.51` / `19,918 ms`.
   - Compiled all 10 projects including `BrewBotApp.Postgres.IntegrationTests` (`InventoryBalanceDatabaseTests.cs`).

2. **Application unit tests (concurrent job 1):**
   `dotnet test server/tests/BrewBotApp.Application.Tests/BrewBotApp.Application.Tests.csproj -c Release -f net10.0 --no-build --no-restore --filter 'FullyQualifiedName~InventoryReceiptCommandsTests|FullyQualifiedName~InventoryBalanceCommandsTests|FullyQualifiedName~InventoryReservationShortfallCalculatorTests' -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`
   - **Exit code:** `0`
   - **Outcome counts:** `Failed: 0, Passed: 96, Skipped: 0, Total: 96` (Test duration: `106 ms`, Job elapsed: `2,407 ms`).

3. **Infrastructure registration and replay unit tests (concurrent job 2):**
   `dotnet test server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj -c Release -f net10.0 --no-build --no-restore --filter 'FullyQualifiedName~InventoryReceiptRegistrationTests|FullyQualifiedName~InventoryBalanceRegistrationTests|FullyQualifiedName~InventoryBalanceReplayTests' -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`
   - **Exit code:** `0`
   - **Outcome counts:** `Failed: 0, Passed: 12, Skipped: 0, Total: 12` (Test duration: `5 s`, Job elapsed: `8,744 ms`).
   - **Concurrent jobs total wall time:** `10,945 ms`.

4. **Whitespace/diff hygiene:**
   `git diff --check` -> Exit code `0`.

## Deferred Checks and Limitations

- **PostgreSQL integration tests (`InventoryBalanceDatabaseTests`):** Compiled cleanly as part of `BrewBotApp.Postgres.IntegrationTests`, not executed; database connections and mutating PostgreSQL execution remain deferred pending explicit user authorization.
- **Persistent GET integration tests (`BrewBotApp.Get.IntegrationTests`):** Zero persistent GET scenarios affected (`InventoryBalanceRepository` replay validation only).
- **Context7 MCP:** Not available in this Antigravity session's toolset; no library lookup beyond repo-pinned EF Core 10 / Npgsql patterns was required.

## Cleanup and Final State

- **Cleanup:** No temporary `.artifacts/inventory-balance-correction/` files or database leases were created; `writer.lock` and atomic replace temp/backup files are cleaned on each mailbox transition.
- **Commands/Writes confirmation:** All task builds, test commands, formatting checks, and file writes have stopped prior to publishing `RESULT`. No files were staged or committed.
