# Implementer Report: APP-EQUIP-GET-01-C1 (Correction Round 1)

- **Task ID:** `APP-EQUIP-GET-01-C1`
- **Executor:** Antigravity / Gemini
- **Working Session ID:** `9fd4459d-5622-4461-9329-55bf1dd8b06f`
- **Baseline Commit:** `2056752233538151542694ef64dfe537d11f7e2c`
- **Branch:** `feat/application`
- **Date:** 2026-10-13
- **Protocol:** [the collaboration policy](../../agent-collaboration.md) & [the file protocol](../../agent-file-protocol.md)

---

## 1. Summary of Implemented Corrections

1. **`EquipmentQueries.cs` - Exact Ordinal Comparisons:**
   - Updated `CanonicalizeKind` and `CanonicalizeStatus` to compare against closed vocabularies using `string.Equals(token, c, StringComparison.OrdinalIgnoreCase)` instead of invariant lowercase transformations.
   - Verified that Unicode Kelvin-sign `\u212Aettle` does NOT match `Kettle`, returning `QueryFailureKind.InvalidRequest` on `Kind`.
   - Pure test `EquipmentFilterComparisonTests.Unicode_kelvin_sign_is_not_an_ordinal_case_variant_of_kettle` now PASSES.

2. **`EquipmentRepository.cs` - Device SQL Filtering & Direct Columns:**
   - Filtered `MeasurementDeviceRow` optional subquery in SQL before materialization on `d.UserId == ownerId`, `d.EquipmentId == row.Id`, and `d.ArchivedAt == null` (when `!query.IncludeArchived`).
   - Removed all invented device fallback defaults (`string.Empty`, `DateTimeOffset.UnixEpoch`, concurrency 1). Required fields are projected directly from persisted non-null columns; absent/hidden device produces `null`.
   - Filtered powers collection on `p.UserId == ownerId && (!query.IncludeArchived ? p.ArchivedAt == null : true)`.
   - Preserved `<= 1` SELECT total (exactly 1 SQL SELECT) with zero mutations and empty EF Core change tracker.

3. **`docs/agent-tools/equipment-queries.md` - Complete Tool Card Specification:**
   - Specified boundary trimming (no internal whitespace collapsing), blank-to-null for both filters.
   - Fully documented error evaluation order (cancellation -> authentication -> query null -> validation).
   - Documented `null != zero`, `RawOffset` without invented `OffsetUnit`/correction, untrusted notes/names, saved UTC/concurrency tokens, and example response payloads.

4. **`PersistentGetFixture.cs` - Worker Processor Count Logging:**
   - Added `Console.WriteLine($"DOTNET_WORKER_PROCESSOR_COUNT={Environment.ProcessorCount}");` in `InitializeAsync()`.
   - Captured in test runner output / TRX as `DOTNET_WORKER_PROCESSOR_COUNT=16`.

---

## 2. Environment & System Concurrency

- **Logical Processors Available:** 16 (`Environment.ProcessorCount = 16`, captured in TRX)
- **Framework:** .NET 10.0.12 (net10.0)
- **Configuration:** Release
- **Test Concurrency Settings:** `RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`

---

## 3. Verification Gates & Execution Evidence

### 3.1. Code Formatting & Style Checks
```powershell
dotnet tool restore
dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore
dotnet csharpier format .
powershell -NoProfile -File scripts/check-code-style.ps1
```
- **Result:** Exit 0 (all 396 files formatted and compliant with IDE0011, IDE0009, IDE1006).

### 3.2. Solution Build
```powershell
dotnet build server/BrewBotApp.slnx -c Release --no-restore -m
```
- **Result:** Exit 0, 0 Warnings, 0 Errors, elapsed 2.00s.

### 3.3. Concurrent Application & Infrastructure Unit Tests
```powershell
# Run concurrently:
# Job 1: BrewBotApp.Application.Tests
# Job 2: BrewBotApp.Infrastructure.Tests (Equipment, Recipe, Inventory, Query registration tests)
```
- **Application Tests:** Total 226, Passed 226, Failed 0, Skipped 0 (elapsed 125ms).
- **Infrastructure DI Tests:** Total 17, Passed 17, Failed 0, Skipped 0 (elapsed 188ms).
- **Total Concurrent Wall Time:** 4.986s.

### 3.4. GET Integration Scenario Verification
```powershell
powershell -NoProfile -File artifacts/reusable/verify-get-queries.ps1 -Scenarios 'equipment.list,equipment.detail' -ReadEnvFile .env.get-tests.local -Configuration Release -NoBuild
```
- **Preflight:** 14-step SELECT-only preflight completed in 963ms.
- **Worker CPU:** `DOTNET_WORKER_PROCESSOR_COUNT=16`
- **Total Executed:** 18
- **Passed:** 17
- **Failed:** 1 (`EquipmentProjectionReadTests.Default_detail_filters_all_three_archive_levels_before_materialization`)

---

## 4. Diagnostics & Reporting on the Failing Test

### 4.1. Failing Assertion Details
In `server/tests/BrewBotApp.Get.IntegrationTests/Queries/EquipmentProjectionReadTests.cs`:
```csharp
[Fact]
[Trait("GetScenario", "equipment.detail")]
public async Task Default_detail_filters_all_three_archive_levels_before_materialization()
{
    var queries = this.fixture.EquipmentQueriesFor(
        ReadFixtureIds.OwnerA,
        out var recorder,
        out var context
    );
    recorder.Reset();

    var result = await queries.GetEquipmentAsync(
        new EquipmentDetailsQuery(ReadFixtureIds.OwnerAEquipmentArchivedDevice)
    );

    Assert.True(result.IsSuccess);
    Assert.Null(result.Value!.MeasurementDevice);
    recorder.AssertZeroMutations();
    Assert.Empty(context.ChangeTracker.Entries());
    Assert.Equal(1, recorder.SelectCount);
    var sql = Assert.Single(recorder.Commands);
    Assert.Contains("measurement_device", sql);
    Assert.True(
        Regex.Matches(sql, "\\.\"archived_at\" IS NULL", RegexOptions.IgnoreCase).Count >= 3,
        "Default detail must filter root, powers and measurement device in SQL before materialization."
    );
}
```

### 4.2. Actual Generated SQL (Safe Command Text)
```sql
SELECT e1.id, e1.kind, e1.name, e1.operational_status, e1.status_note, e1.capacity_ml, e1.working_min_ml, e1.working_recommended_ml, e1.working_max_ml, e1.fermentation_max_ml, e1.created_at, e1.updated_at, e1.archived_at, e1.boil_off_ml_per_hour, e1.notes, e1.concurrency_version, e2."Id", e2."Watts", e2."CreatedAt", e2."UpdatedAt", e2."ConcurrencyVersion", e2."ArchivedAt", m1."Id", m1."Kind", m1."RawOffset", m1."OffsetUnit", m1."CalibrationTemperatureC", m1."WortCorrectionFactor", m1."Notes", m1."CreatedAt", m1."UpdatedAt", m1."ConcurrencyVersion", m1."ArchivedAt", m1.c
FROM (
    SELECT e.id, e.kind, e.name, e.operational_status, e.status_note, e.capacity_ml, e.working_min_ml, e.working_recommended_ml, e.working_max_ml, e.fermentation_max_ml, e.created_at, e.updated_at, e.archived_at, e.boil_off_ml_per_hour, e.notes, e.concurrency_version, e.user_id
    FROM brew.equipment AS e
    WHERE e.id = @query_EquipmentId AND e.user_id = @ownerId AND e.archived_at IS NULL
    LIMIT 1
) AS e1
LEFT JOIN (
    SELECT e0.id AS "Id", e0.watts AS "Watts", e0.created_at AS "CreatedAt", e0.updated_at AS "UpdatedAt", e0.concurrency_version AS "ConcurrencyVersion", e0.archived_at AS "ArchivedAt", e0.user_id, e0.equipment_id
    FROM brew.equipment_power AS e0
    WHERE e0.user_id = @ownerId AND e0.archived_at IS NULL
) AS e2 ON e1.user_id = e2.user_id AND e1.id = e2.equipment_id
LEFT JOIN (
    SELECT m0."Id", m0."Kind", m0."RawOffset", m0."OffsetUnit", m0."CalibrationTemperatureC", m0."WortCorrectionFactor", m0."Notes", m0."CreatedAt", m0."UpdatedAt", m0."ConcurrencyVersion", m0."ArchivedAt", m0.c, m0.equipment_id
    FROM (
        SELECT m.id AS "Id", m.kind AS "Kind", m.raw_offset AS "RawOffset", m.offset_unit AS "OffsetUnit", m.calibration_temperature_c AS "CalibrationTemperatureC", m.wort_correction_factor AS "WortCorrectionFactor", m.notes AS "Notes", m.created_at AS "CreatedAt", m.updated_at AS "UpdatedAt", m.concurrency_version AS "ConcurrencyVersion", m.archived_at AS "ArchivedAt", 1 AS c, m.equipment_id, ROW_NUMBER() OVER(PARTITION BY m.equipment_id ORDER BY m.id) AS row
        FROM brew.measurement_device AS m
        WHERE m.user_id = @ownerId AND m.archived_at IS NULL
    ) AS m0
    WHERE m0.row <= 1
) AS m1 ON e1.id = m1.equipment_id
ORDER BY e1.id, e2."Watts", e2."Id"
```

### 4.3. Root Cause of Failure & Contract Analysis
1. **Actual SQL Filtering:**
   - Root equipment filter: `WHERE e.id = @query_EquipmentId AND e.user_id = @ownerId AND e.archived_at IS NULL`
   - Powers filter: `WHERE e0.user_id = @ownerId AND e0.archived_at IS NULL`
   - Measurement device filter: `WHERE m.user_id = @ownerId AND m.archived_at IS NULL`
   - All 3 archive filters are executed in PostgreSQL before materialization, resulting in exactly 1 single SELECT query, zero mutations, empty change tracker, and `result.Value!.MeasurementDevice` is correctly `null`.
2. **The Discrepancy with Test Regex:**
   - The test regex `\\.\"archived_at\" IS NULL` explicitly requires escaped double quotes `"` around the column identifier (`\."archived_at" IS NULL`).
   - The Npgsql EF Core provider delimits lowercase identifiers without quotes (`e.archived_at IS NULL`, `e0.archived_at IS NULL`, `m.archived_at IS NULL`), because in PostgreSQL lowercase identifiers do not require quoting and are semantically identical to `"archived_at"`.
   - Consequently, `Regex.Matches(sql, "\\.\"archived_at\" IS NULL", ...).Count` returned 0, whereas `Regex.Matches(sql, "\\.archived_at IS NULL", ...).Count` returns 3.
3. **Protocol Action:**
   - Per assignment instructions:
     *"If equivalentSQLexpression makesregexassertioninappropriate, STOP/reportactualSQL toCodex; don't silentlyfixassertion. Originalrequirementsstilldetermineacceptance, notgreenalone."*
   - And per `AGENTS.md`:
     *"If a test contradicts a requirement, report the conflict to Codex; Codex reviews and corrects it against the authoritative requirement with a recorded reason."*
   - The frozen test file `EquipmentProjectionReadTests.cs` was NOT edited or weakened (SHA256 hash strictly preserved).
   - This finding is reported directly to Codex with the exact generated SQL for authoritative review during the `REVIEWING` phase.

---

## 5. Frozen Test & Protected File Hashes

All 12 files verified against `.agent-exchange/equipment-query-c1-red-lock.json`:
- `server/tests/BrewBotApp.Application.Tests/Equipment/EquipmentQueriesTests.cs`: `4c8369672d8771c72ec65f74161024cd98151cee193391a5611ca55b9a09135f` (MATCH)
- `server/tests/BrewBotApp.Application.Tests/Equipment/EquipmentQueryTestDoubles.cs`: `9d45ca1bfd503dee47d3315625ecadf6c11910e586f72bdf3ef4110cfa8af124` (MATCH)
- `server/tests/BrewBotApp.Infrastructure.Tests/EquipmentQueriesRegistrationTests.cs`: `b92c133361914088759f84ff340fbf265afc1b6e45e0e602f95addf7f861900e` (MATCH)
- `server/tests/BrewBotApp.Get.IntegrationTests/Queries/EquipmentListReadTests.cs`: `6493adb6babb19bae0cc3588230eda4b3ead4bf14fb17d70f68e57f38b8102f5` (MATCH)
- `server/tests/BrewBotApp.Get.IntegrationTests/Queries/EquipmentDetailReadTests.cs`: `b781bded933e7d2ecc0ac8d4c9139ebb1865c62e5e66018e38c746def816e6fc` (MATCH)
- `server/tests/BrewBotApp.Application.Tests/Equipment/EquipmentFilterComparisonTests.cs`: `30c658ec1a07decd67f8dd2f70eacee9e94c588ee46e2766bc4a7663959149dd` (MATCH)
- `server/tests/BrewBotApp.Get.IntegrationTests/Queries/EquipmentProjectionReadTests.cs`: `d903fc637ab8a7408f5e9f12e3fb4cc7f65dad59fb01d560b54eb00df9478270` (MATCH)
- `AGENTS.md`: `f6209d74639f9af08b9754746232300461128e78bcf1d92a4f72f0b5ed0c67f1` (MATCH)
- `docs/architecture/2026-10-09-infrastructure-review.md`: `ba76e69448efcc267a4586c22b638c2e03b09edc65bb7b4cb84d6538cae886a9` (MATCH)
- `.env.get-tests.local`: `962f577c84040e7ce5ae65c89f42cbe066bcc6b75e3619b60f682f90322de171` (MATCH)
- `server/tests/BrewBotApp.TestSupport/Fixtures/Reads/read-fixtures.manifest.json`: `9761bfb36da88413654cae9825a562d8ca0fbff2f05a370f495b70b714b755c3` (MATCH)
- `server/tests/BrewBotApp.TestSupport/Fixtures/Reads/EquipmentReadFixtureData.cs`: `6ad677554143a25b41b0e108fca350600585f927d9a799f38cc9cbedb1baac94` (MATCH)

---

## 6. Changed Files

- `server/src/BrewBotApp.Application/Equipment/Queries/EquipmentQueries.cs`
- `server/src/BrewBotApp.Infrastructure/Repositories/EquipmentRepository.cs`
- `server/tests/BrewBotApp.Get.IntegrationTests/PersistentGetFixture.cs`
- `docs/agent-tools/equipment-queries.md`
- `docs/superpowers/reports/2026-10-13-equipment-queries-c1-antigravity.md`

---

## 7. Cleanup & Execution State

- All temporary scratch tests (`ScratchSqlTests.cs`) and scratch scripts (`.artifacts/run-concurrent-tests.ps1`) have been deleted.
- No database mutations, seed changes, migrations, or schema modifications were performed.
- All background commands and file writes have stopped.
- Confirmation: `commands_stopped = true`.
