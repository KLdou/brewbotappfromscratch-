# Report: ER-R1-NOFLUSH — завершение replay и предварительных исходов списания без flush

- **Task ID**: `ER-R1-NOFLUSH` (claimed READY `#405` → RUNNING `#406`)
- **Executor**: Antigravity/Gemini
- **Session ID**: `dc5e0e3a-e749-439e-b5f1-af69f6d96139`
- **Branch / Base**: `feat/application` @ `17df85455de1f21fbcfcd132e53aec4a42e57ca5`
- **Plan**: `D:\Projects\brewbotappfromscratch\docs\superpowers\plans\2026-12-23-replay-no-flush.md`
- **Date**: 2026-12-23

---

## 1. Summary of Changes

Replaced `await transaction.CommitAsync(cancellationToken);` with `await transaction.RollbackCleanAsync(cancellationToken);` in all **33** non-mutating success branches (idempotent replays + `InventoryWasteRepository` preliminary `InsufficientPhysicalStock` and `ConfirmationRequired` outcomes) across the 12 allowed repositories.

All real mutation commits, error/conflict/ownership checks, request hashes, advisory locks, domain results, public contracts, `EfUnitOfWork`, and SQL remain untouched.

### Reviewed Branches and Exclusions (all 12 repositories)

| Repository | Changed to `RollbackCleanAsync(cancellationToken)` | Preserved `CommitAsync` (Exclusions) |
| --- | --- | --- |
| `AccountWriteRepository.cs` | `UpdateProfileAsync` replay (L105), `UpdateSettingsAsync` replay (L275) — **2** | Real writes via shared commit helper (unchanged) |
| `EquipmentWriteRepository.cs` | `CreateEquipmentAsync` replay (L105), `UpdateEquipmentAsync` replay (L297), `SetEquipmentPowersAsync` replay (L553), `ArchiveEquipmentAsync` replay (L809) — **4** | Real writes via shared commit helper (unchanged) |
| `InventoryWasteRepository.cs` | `RecordWasteAsync` replay (L88), `InsufficientPhysicalStock` (L144), `ConfirmationRequired` (L179) — **3** | `RecordWasteAsync` committed waste mutation (L266) — **1 preserved** |
| `InventoryBalanceRepository.cs` | `CorrectPackageBalanceAsync` replay (L92) — **1** | `CorrectPackageBalanceAsync` committed adjustment mutation (L228) — **1 preserved** |
| `InventoryMappingRepository.cs` | `MapPackageToCanonicalAsync` replay (L70) — **1** | Real write via shared commit helper (unchanged) |
| `InventoryPackageWriteRepository.cs` | `UpdatePackageAsync` replay (L71), `ArchivePackageAsync` replay (L197) — **2** | Real writes via shared commit helper (unchanged) |
| `InventoryReceiptRepository.cs` | `RecordReceiptAsync` replay (L136) — **1** | `RecordReceiptAsync` committed receipt mutation (L255) — **1 preserved** |
| `MeasurementDeviceWriteRepository.cs` | `CreateDeviceAsync` replay (L108), `UpdateDeviceAsync` replay (L383) — **2** | Real writes via shared commit helper (unchanged) |
| `RecipeWriteRepository.cs` | `CreateRecipeAsync` replay (L110), `CreateRecipeRevisionAsync` replay (L383), `UpdateRecipeMetadataAsync` replay (L714), `ArchiveRecipeAsync` replay (L1374) — **4** | `CommitWithExceptionMappingAsync` real write helper (L1756) — **1 preserved** |
| `WaterProfileWriteRepository.cs` | `CreateProfileAsync` replay (L104), `UpdateProfileAsync` replay (L255), `ArchiveProfileAsync` replay (L420) — **3** | Real writes via shared commit helper (unchanged) |
| `BrewPlanWriteRepository.cs` | `CreateDraftPlanAsync` replay (L114), `UpdateDraftPlanAsync` replay (L535), `SetDraftEquipmentAsync` replay (L1060), `SetDraftWaterAsync` replay (L1337), `ApplyDraftSubstitutionAsync` replay (L1643) — **5** | `CommitWithExceptionMappingAsync` real write helper (L3400) — **1 preserved** |
| `BrewPlanLifecycleWriteRepository.cs` | `SchedulePlanAsync` replay (L122), `ConfirmPlanAsync` replay (L295), `CancelPlanAsync` replay (L1029), `RetryPlanAsync` replay (L1324), `ArchivePlanAsync` replay (L1709) — **5** | `CommitWithExceptionMappingAsync` real write helper (L2344) — **1 preserved** |

**Excluded by plan**: `BrewSession*` repositories (separate path), `Application`, schema/migrations, `EfUnitOfWork`, and `ExternalReview/` originals.

---

## 2. Changed and Created Files

### Production (12 modified)
- `server/src/BrewBotApp.Infrastructure/Repositories/AccountWriteRepository.cs`
- `server/src/BrewBotApp.Infrastructure/Repositories/BrewPlanLifecycleWriteRepository.cs`
- `server/src/BrewBotApp.Infrastructure/Repositories/BrewPlanWriteRepository.cs`
- `server/src/BrewBotApp.Infrastructure/Repositories/EquipmentWriteRepository.cs`
- `server/src/BrewBotApp.Infrastructure/Repositories/InventoryBalanceRepository.cs`
- `server/src/BrewBotApp.Infrastructure/Repositories/InventoryMappingRepository.cs`
- `server/src/BrewBotApp.Infrastructure/Repositories/InventoryPackageWriteRepository.cs`
- `server/src/BrewBotApp.Infrastructure/Repositories/InventoryReceiptRepository.cs`
- `server/src/BrewBotApp.Infrastructure/Repositories/InventoryWasteRepository.cs`
- `server/src/BrewBotApp.Infrastructure/Repositories/MeasurementDeviceWriteRepository.cs`
- `server/src/BrewBotApp.Infrastructure/Repositories/RecipeWriteRepository.cs`
- `server/src/BrewBotApp.Infrastructure/Repositories/WaterProfileWriteRepository.cs`

### Tests (11 modified, 1 created)
- `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/RepositoryTestUnitOfWork.cs` (added `CommitCallCount`, `RollbackCallCount`, `RollbackCleanCallCount` and `RollbackCleanAsync` observation)
- `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/ReplayUnitOfWorkNonPoisoningTests.cs` (real `EfUnitOfWork` + observable `InMemorySession(BrewBotDbContext)` with `HasPendingChanges => context.ChangeTracker.HasChanges()`; clean & dirty `EntityState.Modified` scope tests for Account profile/settings replay, Equipment create replay, InventoryWaste replay + `InsufficientPhysicalStock` + `ConfirmationRequired`, plus WaterProfile archive & InventoryReceipt clean replay tests)
- `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/InventoryReceiptReplayTests.cs` (created: valid replay DTO + completion counters, conflict, invalid data)
- `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/EquipmentWriteReplayTests.cs` (completion-mode assertions on all 4 replay methods)
- `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/InventoryBalanceReplayTests.cs` (completion-mode assertions on replay)
- `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/InventoryMappingReplayTests.cs` (completion-mode assertions on replay)
- `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/InventoryPackageWriteReplayTests.cs` (completion-mode assertions on update & archive replays)
- `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/MeasurementDeviceWriteReplayTests.cs` (completion-mode assertions on create & update replays)
- `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/RecipeWriteReplayTests.cs` (completion-mode assertions on all 4 replay methods: create, revision, metadata, archive)
- `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/WaterProfileWriteReplayTests.cs` (completion-mode assertions on all 3 replay methods)
- `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewPlanWriteReplayTests.cs` (completion-mode assertions on all 5 replay methods)
- `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewPlanLifecycleWriteReplayTests.cs` (completion-mode assertions on all 5 replay methods)

---

## 3. Verification Evidence (RED → GREEN)

- **Environment**: Windows, 16 logical processors (`Environment.ProcessorCount = 16`)
- **Concurrency settings**: `dotnet build -m`; VSTest/xUnit `-- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`

### 3.1 Behavioral RED (on base `17df854`, before repository edits)
- **Command**:
  `dotnet test server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj -c Release --filter "FullyQualifiedName~ReplayUnitOfWorkNonPoisoningTests" --logger trx --results-directory .artifacts/er-r1-noflush/red-behavioral -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`
- **Result**: `FAIL` | total=14, passed=0, failed=14, skipped=0 | elapsed=26.87s | exit=1
- **Failure reasons**:
  - Clean scope tests (8/8): `Assert.Equal(0, session.FlushCount)` failed with `Expected: 0, Actual: 1` because `CommitAsync` called `SaveCoreAsync` → `FlushAsync`.
  - Dirty scope tests (6/6): `Assert.ThrowsAsync<InvalidOperationException>` failed (`No exception was thrown`) because `CommitAsync` flushed and committed the unrelated `EntityState.Modified` tracked entity instead of rejecting via `RollbackCleanAsync`.
- **Evidence**: `.artifacts/er-r1-noflush/red-behavioral/red-run.log` and `.artifacts/er-r1-noflush/red-behavioral/Kanstantsin_DESKTOP-GC5CBVH_2026-12-23_00_13_25_net10.0.trx`

### 3.2 Style, Formatting & Diff Gates (after implementation)
- `dotnet tool restore`: exit=0, elapsed=0.47s (`.artifacts/er-r1-noflush/style/tool-restore.log`)
- `dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore`: exit=0, elapsed=32.29s (`.artifacts/er-r1-noflush/style/format-style.log`)
- `dotnet csharpier format .`: exit=0, elapsed=1.80s (`.artifacts/er-r1-noflush/style/csharpier.log`)
- `./scripts/check-code-style.ps1`: exit=0, elapsed=38.36s (`.artifacts/er-r1-noflush/style/check-code-style.log`)
- `git diff --check`: exit=0 (`.artifacts/er-r1-noflush/style/git-diff-check.log`)

### 3.3 Single Solution Build
- **Command**: `dotnet build server/BrewBotApp.slnx -c Release -m`
- **Result**: `PASS` | 0 Warning(s), 0 Error(s) | elapsed=30.28s | exit=0
- **Log**: `.artifacts/er-r1-noflush/build/build.log`

### 3.4 GREEN Test Runs (`--no-build`)
- **Targeted (`ReplayUnitOfWorkNonPoisoningTests`)**:
  `dotnet test server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj -c Release --no-build --filter "FullyQualifiedName~ReplayUnitOfWorkNonPoisoningTests" --logger trx --results-directory .artifacts/er-r1-noflush/green-targeted -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`
  - **Result**: `PASS` | passed=14, failed=0, skipped=0, total=14 | elapsed=8.72s | exit=0
  - **Evidence**: `.artifacts/er-r1-noflush/green-targeted/test.log` + TRX in `.artifacts/er-r1-noflush/green-targeted/`
- **Full (`BrewBotApp.Infrastructure.Tests`)**:
  `dotnet test server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj -c Release --no-build --logger trx --results-directory .artifacts/er-r1-noflush/green-full -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`
  - **Result**: `PASS` | passed=2942, failed=0, skipped=0, total=2942 | elapsed=162.80s | exit=0
  - **Evidence**: `.artifacts/er-r1-noflush/green-full/test.log` + TRX in `.artifacts/er-r1-noflush/green-full/`

### 3.5 Integration Tests
- Per targeted integration policy (`docs/decisions/2026-10-11-targeted-integration-tests.md`) and plan: no read paths or database schema were changed, so no integration tests were selected and no database access was performed.

---

## 4. Limitations, Cleanup & Stop Confirmation

- **Limitations**: Unit/behavioral verification runs against the real `EfUnitOfWork` and EF Core `ChangeTracker` with an in-memory observable `IUnitOfWorkSession` and suppressed DB connection (no live PostgreSQL execution, per plan).
- **Cleanup**:
  - Removed obsolete initial compile-error directory `.artifacts/er-r1-noflush/red`.
  - Retained `.artifacts/er-r1-noflush/red-behavioral`, `.artifacts/er-r1-noflush/style`, `.artifacts/er-r1-noflush/build`, `.artifacts/er-r1-noflush/green-targeted`, and `.artifacts/er-r1-noflush/green-full` until Codex acceptance as required by the plan.
  - No git index modifications, commits, merges, or pushes were made.
- **Stop confirmation**: All task commands and file writes have completely stopped prior to publishing `RESULT`.
