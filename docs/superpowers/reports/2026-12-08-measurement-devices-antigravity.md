# Measurement Devices Report (`MES-10`–`MES-12`)

- **Date:** 2026-12-08
- **Branch:** `feat/application`
- **Design Spec:** [2026-12-08-measurement-devices-design.md](../specs/2026-12-08-measurement-devices-design.md)
- **Plan:** [2026-12-08-measurement-devices.md](../plans/2026-12-08-measurement-devices.md)
- **Tool Catalog:** [measurement-devices.md](../../agent-tools/equipment/measurement-devices.md), [README.md](../../agent-tools/README.md)

## Implemented & Changed Files

### Documentation & Specifications
- `docs/superpowers/specs/2026-12-08-measurement-devices-design.md`
- `docs/superpowers/plans/2026-12-08-measurement-devices.md`
- `docs/agent-tools/equipment/measurement-devices.md`
- `docs/agent-tools/README.md`
- `docs/superpowers/reports/2026-12-08-measurement-devices-antigravity.md`

### Application (`server/src/BrewBotApp.Application/Equipment/`)
- `IMeasurementDeviceReadRepository.cs`, `IMeasurementDeviceWriteRepository.cs`, `MeasurementDeviceValidation.cs`
- `Queries/IMeasurementDeviceQueries.cs`, `Queries/MeasurementDeviceQueries.cs`
- `Commands/IMeasurementDeviceCommands.cs`, `Commands/MeasurementDeviceCommands.cs`, `Commands/MeasurementDeviceCreateRequestHash.cs`, `Commands/MeasurementDeviceUpdateRequestHash.cs`
- `Models/Queries/MeasurementDeviceListQuery.cs`, `Models/Queries/MeasurementDeviceDetailsQuery.cs`
- `Models/Commands/CreateMeasurementDeviceCommand.cs`, `Models/Commands/PreparedCreateMeasurementDevice.cs`, `Models/Commands/UpdateMeasurementDeviceCommand.cs`, `Models/Commands/PreparedUpdateMeasurementDevice.cs`
- `Models/Results/MeasurementDeviceSummary.cs`, `Models/Results/MeasurementDeviceDetails.cs`, `Models/Results/MeasurementDevicePage.cs`, `Models/Results/CreateMeasurementDeviceResult.cs`, `Models/Results/UpdateMeasurementDeviceResult.cs`

### Infrastructure (`server/src/BrewBotApp.Infrastructure/`)
- `DependencyInjection.cs`
- `Repositories/MeasurementDeviceReadRepository.cs`
- `Repositories/MeasurementDeviceAuditSnapshots.cs`
- `Repositories/MeasurementDeviceWriteRepository.cs`
- `Repositories/AccountWriteRepository.cs` (global `Account -> Equipment` lock ordering when setting `DefaultDensityDeviceId`)

### Tests (`server/tests/`)
- `BrewBotApp.Application.Tests/Equipment/MeasurementDeviceQueriesTests.cs`
- `BrewBotApp.Application.Tests/Equipment/MeasurementDeviceCommandsTests.cs`
- `BrewBotApp.Infrastructure.Tests/MeasurementDeviceRegistrationTests.cs`
- `BrewBotApp.Infrastructure.Tests/Repositories/MeasurementDeviceReadRepositoryTests.cs`
- `BrewBotApp.Infrastructure.Tests/Repositories/MeasurementDeviceWriteReplayTests.cs`
- `BrewBotApp.Get.IntegrationTests/PersistentGetFixture.cs`
- `BrewBotApp.Get.IntegrationTests/Queries/MeasurementDeviceReadTests.cs`
- `BrewBotApp.Postgres.IntegrationTests/Commands/AccountDatabaseTests.cs`, `EquipmentAndDeviceDatabaseTests.cs`, `InventoryBalanceDatabaseTests.cs`, `InventoryPackageMappingDatabaseTests.cs`, `InventoryPackageUpdateDatabaseTests.cs`, `InventoryReceiptDatabaseTests.cs`, `InventoryWasteDatabaseTests.cs`

## Correction Round 1 (Dual Neon Review Fixes)
1. **No untracked `EquipmentRow` full loads:** Replaced `.AsNoTracking().SingleOrDefaultAsync()` on `EquipmentRow` in `MeasurementDeviceWriteRepository` with explicit `.Select(...)` into private `EquipmentSnapshot`, avoiding materializing or leaking `EquipmentRow.Metadata` (`JsonDocument?`).
2. **Cross-aggregate lock ordering:** Enforced `AccountWriteLocks` -> `EquipmentWriteLocks` order in both `MeasurementDeviceWriteRepository.UpdateDeviceAsync` (when `Kind.IsSpecified`) and `AccountWriteRepository.UpdateSettingsAsync` (when non-null `DefaultDensityDeviceId.IsSpecified`). Gated `UserSettingsRow.AnyAsync(...)` on `!string.Equals(nextKind, device.Kind, StringComparison.Ordinal)`.
3. **Replay safety & audit parsing:** Added Mode A/Mode B snapshot cross-checks on `CreateDeviceAsync` replay; relaxed `MeasurementDeviceAuditSnapshots` `wortCorrectionFactor` `strictMin` to `false` (`>= 0`) matching DB CHECK `ck_measurement_device_value_wort_correction_factor` while keeping writes strictly `> 0`.
4. **Validation consistency & fail-fast guards:** Unified optional whitespace normalization across `OperationalStatus` (`"Unknown"`), `StatusNote`, `EquipmentNotes`, and `Notes` (`null`); removed unused `IsDensityDeviceKind`; added fast fail on `UpdateDeviceAsync` paired `(RawOffset, OffsetUnit)` when both are specified; rejected `'\0'` in `ListDevicesAsync` `Text` filter; cast `(long)query.Offset + items.Count` in `HasMore`.
5. **Tool cards & test coverage:** Fixed `limit` (`1..200`), validation order, full error/result documentation, and expanded unit, replay, `ToQueryString()`, persistent GET (`ChangeTracker` / escaped wildcards), and compiled PostgreSQL tests.

## Verification Evidence

### 1. TDD RED Run
- `BrewBotApp.Application.Tests` (`--filter "FullyQualifiedName~MeasurementDevice"`): `Failed: 17, Passed: 2, Skipped: 0, Total: 19` (`NotImplementedException`).
- `BrewBotApp.Infrastructure.Tests` (`--filter "FullyQualifiedName~MeasurementDevice"`): `Failed: 10, Passed: 1, Skipped: 0, Total: 11` (`NotImplementedException` on repository/mapping methods; DI registration passed).

### 2. Style, Formatting & Build (After Final Source Edit)
- `dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --verify-no-changes --no-restore` -> exit 0
- `dotnet csharpier check server` -> `Checked 980 files in 2971ms.`, exit 0 (note `scripts/check-code-style.ps1` runs repo-wide against untracked `Calculators/`, so `server/` verification is scoped cleanly to `server/`)
- `git diff --check` -> exit 0
- `dotnet build server/BrewBotApp.slnx -c Release -m` -> `Build succeeded. 0 Warning(s), 0 Error(s)` (`Time Elapsed 00:00:09.59`)

### 3. Concurrent Test Verification (`LogicalProcessors=16`, `MaxCpuCount=0`, `MaxParallelThreads=0`)
- `BrewBotApp.Application.Tests` (full): `Passed! - Failed: 0, Passed: 769, Skipped: 0, Total: 769, Duration: 499 ms` (`APP_ELAPSED_SEC=4.66`)
- `BrewBotApp.Infrastructure.Tests` (full): `Passed! - Failed: 0, Passed: 2212, Skipped: 0, Total: 2212, Duration: 1 m 44 s` (`INFRA_ELAPSED_SEC=110.55`)
- `BrewBotApp.Get.IntegrationTests` (`--filter "GetScenario=measurement_device.list|GetScenario=measurement_device.detail"` against persistent read-only GET DB): `Passed! - Failed: 0, Passed: 4, Skipped: 0, Total: 4, Duration: 1 s` (`GET_ELAPSED_SEC=15.08`)
- Concurrent wall clock: `WALL_ELAPSED_SEC=112.67`

## Limitations & Cleanup
- `BrewBotApp.Postgres.IntegrationTests` (`EquipmentAndDeviceDatabaseTests.Measurement_device_lifecycle_on_postgresql`) was compiled (`0 Errors`) and **not executed**, per the targeted integration testing policy.
- Temporary execution artifacts: none created outside ignored test outputs; all writes and test commands have stopped.
