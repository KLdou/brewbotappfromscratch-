# Measurement Devices Implementation Plan (`MES-10`–`MES-12`)

> **Goal:** Implement Measurement Device queries (`ListDevicesAsync`, `GetDeviceDetailsAsync`) and commands (`CreateDeviceAsync`, `UpdateDeviceAsync`) across `Application` and `Infrastructure`, register them in DI and existing PostgreSQL test fixtures, write full TDD suites + persistent GET tests, and update agent tool cards.

## Steps

1. **Application Contracts & Scaffolds (RED setup)**
   - Add validation helpers (`MeasurementDeviceValidation.cs`) including vocabularies, numeric/text normalizers, and public `ValidateOffsetPairing`.
   - Add query/command/result models in `BrewBotApp.Application/Equipment/Models/{Queries,Commands,Results}/`.
   - Add `IMeasurementDeviceReadRepository`, `IMeasurementDeviceWriteRepository`, `IMeasurementDeviceQueries`, `IMeasurementDeviceCommands` and initial `NotImplementedException` scaffolds (`MeasurementDeviceQueries`, `MeasurementDeviceCommands`).
2. **Infrastructure Scaffolds & DI Wiring**
   - Add `NotImplementedException` scaffolds `MeasurementDeviceReadRepository` and `MeasurementDeviceWriteRepository` in `BrewBotApp.Infrastructure/Repositories/`.
   - Register all four services in `DependencyInjection.cs`, `PersistentGetFixture.cs` (`MeasurementDeviceQueriesFor`), and all 7 `Postgres.IntegrationTests/Commands/*DatabaseTests.cs` files.
3. **TDD Suites & Persistent GET Tests (Verify RED)**
   - Unit tests: `MeasurementDeviceQueriesTests.cs`, `MeasurementDeviceCommandsTests.cs`.
   - Repository & DI tests: `MeasurementDeviceRegistrationTests.cs`, `MeasurementDeviceReadRepositoryTests.cs` (including `ToQueryString()` SQL translation), `MeasurementDeviceWriteReplayTests.cs` (Mode A/B, replay, tracked `BrewBotDbContext`, `DefaultDensityDeviceId` guard, `uq_measurement_device_equipment`, corrupt audit).
   - Persistent GET test: `MeasurementDeviceReadTests.cs` (`measurement_device.list`, `measurement_device.detail`, SELECT count & empty `ChangeTracker`).
   - Compiled PostgreSQL round-trip test extension in `EquipmentAndDeviceDatabaseTests.cs`.
   - Build and run filtered tests to record behavioral RED failures.
4. **Implement Application & Infrastructure (Verify GREEN)**
   - Implement `MeasurementDeviceQueries`, `MeasurementDeviceCommands`, `MeasurementDeviceCreateRequestHash`, `MeasurementDeviceUpdateRequestHash`.
   - Implement `MeasurementDeviceReadRepository`, `MeasurementDeviceAuditSnapshots`, `MeasurementDeviceWriteRepository`.
   - Add `docs/agent-tools/equipment/measurement-devices.md` and update `docs/agent-tools/README.md`.
5. **Style, Build & Full Verification**
   - Run `dotnet format style ... --diagnostics IDE0011 IDE0009 IDE1006`, `dotnet csharpier format server`, check cleanly with `--verify-no-changes`, `dotnet csharpier check server`, and `git diff --check`.
   - Build `server/BrewBotApp.slnx -c Release -m` (`0 Warning(s), 0 Error(s)`).
   - Run concurrently: full `BrewBotApp.Application.Tests`, full `BrewBotApp.Infrastructure.Tests`, and scoped `BrewBotApp.Get.IntegrationTests` (`GetScenario=measurement_device.list|GetScenario=measurement_device.detail`).
   - Record report in `docs/superpowers/reports/2026-12-08-measurement-devices-antigravity.md`.
