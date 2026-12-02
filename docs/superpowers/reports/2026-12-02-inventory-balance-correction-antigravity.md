# Report: Standalone Inventory Balance Correction (`APP-INV-BALANCE-CORRECT-01`)

- **Task ID:** `APP-INV-BALANCE-CORRECT-01`
- **Branch / Base Commit:** `feat/application` at `6dec5af2db57a0547409ee4a294024e7530a368a`
- **Plan:** `D:\Projects\brewbotappfromscratch\docs\superpowers\plans\2026-12-02-inventory-balance-correction.md`
- **Executor / Transport:** Antigravity (`antigravity/file`)
- **Date:** `2026-12-02`
- **Outcome:** `completed` (Application, Infrastructure, DI registrations, unit tests RED→GREEN, compiled PostgreSQL integration test specifications, formatting/style checks, and `docs/agent-tools/` card completed; mutating PostgreSQL execution intentionally deferred per task assignment and targeted integration policy).

## Summary of Implemented Behavior

1. **Application contract and validation (`InventoryBalanceCommands`, `InventoryBalanceRequestHash`, shared `InventoryReceiptQuantity`):**
   - Implemented `IInventoryBalanceCommands.CorrectPackageBalanceAsync(CorrectInventoryPackageBalanceCommand, CancellationToken)` returning `Task<CommandResult<CorrectInventoryPackageBalanceResult>>`.
   - Enforced exact validation precedence: `CancellationToken` -> `IApplicationActorContext.UserId` (`AuthenticationRequired`, `Field = null`) -> `command` -> `IdempotencyKey` (trim, nonblank, no NUL, `<= 256` UTF-8 bytes) -> `PackageId` -> `Unit` -> `RemainingAmount` -> `ExpectedConcurrencyVersion` (`>= 1`) -> `Reason` (no NUL, trimmed, defaults to `"Manual balance correction"` when null/blank).
   - Shared unit tokens, decimal conversion factors, canonical units (`g`, `ml`, `each`), and 6-place `MidpointRounding.AwayFromZero` rounding via `InventoryReceiptQuantity` without changing receipt behavior; permitted literal `0` in every supported unit while rejecting negative quantities, positive quantities that underflow to zero, fractional `each`, overflow, and values `> 999999999999.999999`.
   - Normalized optional `OccurredAt` to UTC microseconds (preserving `null` when absent).
   - Computed deterministic lowercase SHA-256 `RequestHash` over `CorrectInventoryPackageBalance:v1`, `PackageId`, invariant normalized `RemainingAmount`, canonical `Unit`, `ExpectedConcurrencyVersion`, normalized `Reason`, and nullable normalized `OccurredAt` using length-delimited encoding (keeping `IdempotencyKey`, actor, current stock, reservation snapshot, and commit time outside the hash).
2. **Pure reservation shortfall calculation (`InventoryReservationShortfallCalculator`):**
   - Evaluates same-unit positive active reservations without subtracting `FulfilledAmount` and regardless of historical `ExpiresAt`.
   - Emits `Package` shortfall when `max(0, pinnedDemand - corrected) > max(0, pinnedDemand - previous)`.
   - For mapped packages (`CanonicalIngredientId != null`), aggregates active same-owner same-canonical same-unit packages using `max(0, currentAmount - pinnedDemand)` per pool package and compares `max(0, poolDemand - sumOfFreeStock)` against unbound (`InventoryItemId == null`) same-canonical same-unit active positive demand, emitting `CanonicalPool` only when worsened.
   - Emits `Package` before `CanonicalPool`, deduplicates and sorts `BrewPlanIds` ascending without inventing allocation or priority among multiple plans.
3. **Persistence, shared advisory locks, and historical replay (`InventoryBalanceRepository`, `InventoryWriteLocks`, `InventoryReceiptRepository`, `DependencyInjection`):**
   - Extracted `InventoryWriteLocks` preserving the exact `brewbot:inv-receipt:v1:{ownerId:N}:{idempotencyKey}` advisory lock hash for `IdempotencyKey` and adding a distinct `brewbot:inv-stock:v1:{ownerId:N}` owner stock lock.
   - Enforced lock acquisition order: owner/key lock -> replay lookup -> owner stock lock on the new-write path (also applied on `InventoryReceiptRepository`'s new-write path after its replay check).
   - Replay projects `DomainOperationRow`, `InventoryTransactionRow` (`ManualAdjustment`, line 0 for `PackageId`) joined to `InventoryItemRow.InitialUnit`, and `DomainAuditRow` (`InventoryPackageBalanceCorrected`) with strict JSONB `schemaVersion = 1` validation (`InvalidData` on `IdempotencyKey` when corrupt/missing; `Conflict` on `IdempotencyKey` for kind/hash/status mismatch), independent of current package quantity/version/archive status or live reservations.
   - New-write path checks unknown/foreign (`NotFound` on `PackageId`), archived (`Conflict` on `PackageId`), unit mismatch (`InvalidRequest` on `Unit`), stale or `long.MaxValue` version (`Conflict` on `ExpectedConcurrencyVersion`), and unchanged quantity (`InvalidRequest` on `RemainingAmount`); updates `CurrentAmount` using EF `ConcurrencyVersion` concurrency token and catches `DbUpdateConcurrencyException` as `Conflict(ExpectedConcurrencyVersion)` and `uq_domain_operation_idempotency` as `Conflict(IdempotencyKey)`; persists `DomainOperationRow`, `InventoryTransactionRow` (`ManualAdjustment`), and `DomainAuditRow` (`Details` JSONB snapshot) in one flush and commit with UTC microsecond timestamps.
   - Registered `IInventoryBalanceCommands` and `IInventoryBalanceRepository` as scoped services in `DependencyInjection`.
4. **Tool Catalog Documentation:**
   - Added `docs/agent-tools/inventory/balance-correction.md` and linked `inventory_correct_package_balance` in `docs/agent-tools/README.md`, keeping adapter status explicitly marked as future.

## Changed and Added Files

### Added (Application)
- `server/src/BrewBotApp.Application/Inventory/Models/Commands/CorrectInventoryPackageBalanceCommand.cs`
- `server/src/BrewBotApp.Application/Inventory/Models/Commands/PreparedInventoryBalanceCorrection.cs`
- `server/src/BrewBotApp.Application/Inventory/Models/Results/CorrectInventoryPackageBalanceResult.cs`
- `server/src/BrewBotApp.Application/Inventory/Models/Results/InventoryBalanceShortfall.cs`
- `server/src/BrewBotApp.Application/Inventory/Models/Results/InventoryBalanceShortfallScope.cs`
- `server/src/BrewBotApp.Application/Inventory/IInventoryBalanceRepository.cs`
- `server/src/BrewBotApp.Application/Inventory/Balances/IInventoryBalanceCommands.cs`
- `server/src/BrewBotApp.Application/Inventory/Balances/InventoryBalanceCommands.cs`
- `server/src/BrewBotApp.Application/Inventory/Balances/InventoryBalanceRequestHash.cs`
- `server/src/BrewBotApp.Application/Inventory/Balances/InventoryReservationShortfallCalculator.cs`

### Modified (Application)
- `server/src/BrewBotApp.Application/Inventory/Receipts/InventoryReceiptQuantity.cs`

### Added (Infrastructure)
- `server/src/BrewBotApp.Infrastructure/Repositories/InventoryBalanceRepository.cs`
- `server/src/BrewBotApp.Infrastructure/Repositories/InventoryWriteLocks.cs`

### Modified (Infrastructure)
- `server/src/BrewBotApp.Infrastructure/Repositories/InventoryReceiptRepository.cs`
- `server/src/BrewBotApp.Infrastructure/DependencyInjection.cs`

### Added (Tests)
- `server/tests/BrewBotApp.Application.Tests/Inventory/InventoryBalanceCommandsTests.cs`
- `server/tests/BrewBotApp.Application.Tests/Inventory/InventoryReservationShortfallCalculatorTests.cs`
- `server/tests/BrewBotApp.Infrastructure.Tests/InventoryBalanceRegistrationTests.cs`
- `server/tests/BrewBotApp.Postgres.IntegrationTests/Commands/InventoryBalanceDatabaseTests.cs`

### Added / Modified (Documentation)
- `docs/agent-tools/inventory/balance-correction.md`
- `docs/agent-tools/README.md`
- `docs/superpowers/reports/2026-12-02-inventory-balance-correction-antigravity.md`

*(No files outside the assignment's exact write scope were modified; no git staging or commits were performed.)*

## Verification Evidence

### 1. TDD RED Phase (Minimal Compiling Scaffolds + Independent Unit Tests)

Executed with build enabled (omitting `--no-build --no-restore`) after writing compiling contract scaffolds and the three unit test suites:

1. `dotnet test server/tests/BrewBotApp.Application.Tests/BrewBotApp.Application.Tests.csproj -c Release -f net10.0 --filter 'FullyQualifiedName~InventoryReceiptCommandsTests|FullyQualifiedName~InventoryBalanceCommandsTests|FullyQualifiedName~InventoryReservationShortfallCalculatorTests' -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`
   - **Exit code:** `1`
   - **Outcome counts:** `Failed: 52, Passed: 44, Skipped: 0, Total: 96` (44 existing `InventoryReceiptCommandsTests` passed; all 52 new `InventoryBalanceCommandsTests` and `InventoryReservationShortfallCalculatorTests` failed).
   - **Test run duration / Total command elapsed:** `121 ms` / `11,638 ms`.
   - **Selected failing assertions:**
     - `InventoryReservationShortfallCalculatorTests.Existing_package_deficit_worsens_while_unchanged_pool_deficit_is_not_reemitted`: `System.NotImplementedException : The method or operation is not implemented.`
     - `InventoryReservationShortfallCalculatorTests.Exact_boundary_and_positive_corrections_emit_no_shortfall`: `System.NotImplementedException : The method or operation is not implemented.`
     - `InventoryBalanceCommandsTests.Literal_zero_is_permitted_in_every_supported_unit`: `System.NotImplementedException : The method or operation is not implemented.`
     - `InventoryBalanceCommandsTests.Unauthenticated_actor_precedes_validation_and_repository`: `System.NotImplementedException : The method or operation is not implemented.`

2. `dotnet test server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj -c Release -f net10.0 --filter 'FullyQualifiedName~InventoryReceiptRegistrationTests|FullyQualifiedName~InventoryBalanceRegistrationTests' -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`
   - **Exit code:** `1`
   - **Outcome counts:** `Failed: 1, Passed: 1, Skipped: 0, Total: 2` (`InventoryReceiptRegistrationTests` passed; `InventoryBalanceRegistrationTests` failed).
   - **Test run duration / Total command elapsed:** `338 ms` / `18,826 ms`.
   - **Selected failing assertion:**
     - `InventoryBalanceRegistrationTests.Inventory_balance_components_are_resolvable_and_scoped`: `System.InvalidOperationException : No service for type 'BrewBotApp.Application.Inventory.Balances.IInventoryBalanceCommands' has been registered.`

### 2. Formatting and Code Style Verification (After Final Source Edits)

- `dotnet tool restore` -> Exit code `0` (`dotnet-ef` `10.0.12`, `csharpier` `1.3.0`).
- `dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore` -> Exit code `0`.
- `dotnet csharpier format server` -> Exit code `0` (`Formatted 756 files in 735ms.`).
- `powershell -NoProfile -NonInteractive -File scripts/check-code-style.ps1` -> Exit code `1` (`Checked 919 files in 3125ms.`); `dotnet format style ... --verify-no-changes` inside the script succeeded, and all CSharpier formatting findings reported by `dotnet csharpier check .` were exclusively in pre-existing untracked `.\Calculators\BrewingCalculations\...` outside this assignment.
- `dotnet csharpier check server` -> Exit code `0` (`Checked 756 files in 2523ms.`).
- `dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --verify-no-changes --no-restore` -> Exit code `0`.

### 3. Final Solution Build & Concurrent GREEN Unit Tests

- **Logical processors (`[Environment]::ProcessorCount`):** `16`
- **Build concurrency:** bare `-m`
- **Test concurrency:** `RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`, running the two independent unit test projects concurrently with `--no-build --no-restore`.

1. **Solution Release build:**
   `dotnet build server/BrewBotApp.slnx -c Release -m`
   - **Exit code:** `0` (`0 Warning(s)`, `0 Error(s)`).
   - **MSBuild elapsed / Total command elapsed:** `00:00:21.76` / `22,152 ms`.
   - Compiled all 10 projects including `BrewBotApp.Postgres.IntegrationTests` (`InventoryBalanceDatabaseTests.cs`), `BrewBotApp.Get.IntegrationTests`, and `BrewBotApp.RoundTrip.IntegrationTests`.

2. **Application unit tests (concurrent job 1):**
   `dotnet test server/tests/BrewBotApp.Application.Tests/BrewBotApp.Application.Tests.csproj -c Release -f net10.0 --no-build --no-restore --filter 'FullyQualifiedName~InventoryReceiptCommandsTests|FullyQualifiedName~InventoryBalanceCommandsTests|FullyQualifiedName~InventoryReservationShortfallCalculatorTests' -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`
   - **Exit code:** `0`
   - **Outcome counts:** `Failed: 0, Passed: 96, Skipped: 0, Total: 96`
   - **Test run duration / Job elapsed:** `106 ms` / `2,969 ms`.

3. **Infrastructure registration unit tests (concurrent job 2):**
   `dotnet test server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj -c Release -f net10.0 --no-build --no-restore --filter 'FullyQualifiedName~InventoryReceiptRegistrationTests|FullyQualifiedName~InventoryBalanceRegistrationTests' -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`
   - **Exit code:** `0`
   - **Outcome counts:** `Failed: 0, Passed: 2, Skipped: 0, Total: 2`
   - **Test run duration / Job elapsed:** `197 ms` / `3,763 ms`.
   - **Concurrent jobs total wall time:** `5,950 ms`.

4. **Whitespace/diff hygiene:**
   `git diff --check` -> Exit code `0`.

## Integration Selection, Deferrals, and Limitations

- **Persistent GET integration selection:** Zero persistent GET scenarios were affected or selected (`BrewBotApp.Get.IntegrationTests` was compiled only, not executed). All new database reads occur exclusively inside the write command (`InventoryBalanceRepository`) and no query handler, projection, schema, or DI read registration changed.
- **Mutating PostgreSQL verification (`InventoryBalanceDatabaseTests`):** Deferred per the assignment instructions and the targeted integration policy (`docs/decisions/2026-10-11-targeted-integration-tests.md`), as the user did not authorize mutating PostgreSQL execution or database connections for this task. `InventoryBalanceDatabaseTests.cs` was written and verified to compile cleanly (`0 warnings, 0 errors`), while its behavioral PostgreSQL RED/GREEN execution remains deferred pending explicit authorization.
- **Context7 MCP availability:** Context7 MCP tools were not available in this Antigravity session's toolset. Implementation relied on the repository's pinned EF Core 10 / Npgsql patterns (`InventoryReceiptRepository`, `BrewBotDbContext`, `DomainAuditRowConfiguration`, `InventoryGraph`).

## Cleanup and Final State

- **Temporary task artifacts:** No `.artifacts/inventory-balance-correction/` files or owned database leases were created because no PostgreSQL integration suite was executed. All `writer.lock` and temporary mailbox replace files were cleaned up on mailbox transition.
- **Commands/Writes confirmation:** All task builds, test commands, formatting checks, and file writes have stopped prior to publishing `RESULT`. No files were staged or committed.
