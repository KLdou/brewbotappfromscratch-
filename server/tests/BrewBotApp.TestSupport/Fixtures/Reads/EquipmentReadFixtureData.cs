using BrewBotApp.Infrastructure.Persistence.Models.EquipmentWater;
using Npgsql;

namespace BrewBotApp.TestSupport.Fixtures.Reads;

public static class EquipmentReadFixtureData
{
    private static readonly DateTimeOffset baseTime = new(2026, 10, 11, 12, 0, 0, TimeSpan.Zero);

    public static IReadOnlyList<EquipmentRow> CreateEquipment() =>
        [
            new()
            {
                Id = ReadFixtureIds.OwnerAEquipmentKettleA,
                UserId = ReadFixtureIds.OwnerA,
                Kind = "Kettle",
                Name = "Fixture Kettle A",
                OperationalStatus = "Serviceable",
                StatusNote = null,
                CapacityMl = 40000m,
                WorkingMinMl = 10000m,
                WorkingRecommendedMl = 25000.5m,
                WorkingMaxMl = 35000m,
                FermentationMaxMl = 30000m,
                BoilOffMlPerHour = 2500.25m,
                Notes = "Primary brew kettle notes",
                Metadata = null,
                CreatedAt = baseTime,
                UpdatedAt = baseTime.AddMinutes(20),
                ConcurrencyVersion = 1,
                ArchivedAt = null,
            },
            new()
            {
                Id = ReadFixtureIds.OwnerAEquipmentKettleUnknown,
                UserId = ReadFixtureIds.OwnerA,
                Kind = "Kettle",
                Name = "Fixture Kettle Unknown",
                OperationalStatus = "Unknown",
                StatusNote = null,
                CapacityMl = null,
                WorkingMinMl = null,
                WorkingRecommendedMl = null,
                WorkingMaxMl = null,
                FermentationMaxMl = null,
                BoilOffMlPerHour = null,
                Notes = null,
                Metadata = null,
                CreatedAt = baseTime,
                UpdatedAt = baseTime.AddMinutes(20),
                ConcurrencyVersion = 1,
                ArchivedAt = null,
            },
            new()
            {
                Id = ReadFixtureIds.OwnerAEquipmentFermenter,
                UserId = ReadFixtureIds.OwnerA,
                Kind = "Fermenter",
                Name = "Fixture Fermenter",
                OperationalStatus = "Faulty",
                StatusNote = "Temperature controller communication fault",
                CapacityMl = null,
                WorkingMinMl = null,
                WorkingRecommendedMl = null,
                WorkingMaxMl = null,
                FermentationMaxMl = null,
                BoilOffMlPerHour = 0m,
                Notes = null,
                Metadata = null,
                CreatedAt = baseTime,
                UpdatedAt = baseTime.AddMinutes(10),
                ConcurrencyVersion = 1,
                ArchivedAt = null,
            },
            new()
            {
                Id = ReadFixtureIds.OwnerAEquipmentMill,
                UserId = ReadFixtureIds.OwnerA,
                Kind = "Mill",
                Name = "Fixture Mill",
                OperationalStatus = "Maintenance",
                StatusNote = "Scheduled roller gap calibration",
                CapacityMl = null,
                WorkingMinMl = null,
                WorkingRecommendedMl = null,
                WorkingMaxMl = null,
                FermentationMaxMl = null,
                BoilOffMlPerHour = null,
                Notes = null,
                Metadata = null,
                CreatedAt = baseTime,
                UpdatedAt = baseTime.AddMinutes(9),
                ConcurrencyVersion = 1,
                ArchivedAt = null,
            },
            new()
            {
                Id = ReadFixtureIds.OwnerAEquipmentChiller,
                UserId = ReadFixtureIds.OwnerA,
                Kind = "Chiller",
                Name = "Fixture Chiller",
                OperationalStatus = "Unknown",
                StatusNote = null,
                CapacityMl = null,
                WorkingMinMl = null,
                WorkingRecommendedMl = null,
                WorkingMaxMl = null,
                FermentationMaxMl = null,
                BoilOffMlPerHour = null,
                Notes = null,
                Metadata = null,
                CreatedAt = baseTime,
                UpdatedAt = baseTime.AddMinutes(8),
                ConcurrencyVersion = 1,
                ArchivedAt = null,
            },
            new()
            {
                Id = ReadFixtureIds.OwnerAEquipmentController,
                UserId = ReadFixtureIds.OwnerA,
                Kind = "TemperatureController",
                Name = "Fixture Controller",
                OperationalStatus = "Serviceable",
                StatusNote = null,
                CapacityMl = null,
                WorkingMinMl = null,
                WorkingRecommendedMl = null,
                WorkingMaxMl = null,
                FermentationMaxMl = null,
                BoilOffMlPerHour = null,
                Notes = null,
                Metadata = null,
                CreatedAt = baseTime,
                UpdatedAt = baseTime.AddMinutes(7),
                ConcurrencyVersion = 1,
                ArchivedAt = null,
            },
            new()
            {
                Id = ReadFixtureIds.OwnerAEquipmentRefractometer,
                UserId = ReadFixtureIds.OwnerA,
                Kind = "MeasuringDevice",
                Name = "Fixture Refractometer",
                OperationalStatus = "Serviceable",
                StatusNote = null,
                CapacityMl = null,
                WorkingMinMl = null,
                WorkingRecommendedMl = null,
                WorkingMaxMl = null,
                FermentationMaxMl = null,
                BoilOffMlPerHour = null,
                Notes = null,
                Metadata = null,
                CreatedAt = baseTime,
                UpdatedAt = baseTime.AddMinutes(6),
                ConcurrencyVersion = 1,
                ArchivedAt = null,
            },
            new()
            {
                Id = ReadFixtureIds.OwnerAEquipmentArchivedDevice,
                UserId = ReadFixtureIds.OwnerA,
                Kind = "MeasuringDevice",
                Name = "Fixture Archived Device",
                OperationalStatus = "Unknown",
                StatusNote = null,
                CapacityMl = null,
                WorkingMinMl = null,
                WorkingRecommendedMl = null,
                WorkingMaxMl = null,
                FermentationMaxMl = null,
                BoilOffMlPerHour = null,
                Notes = null,
                Metadata = null,
                CreatedAt = baseTime,
                UpdatedAt = baseTime.AddMinutes(5),
                ConcurrencyVersion = 1,
                ArchivedAt = null,
            },
            new()
            {
                Id = ReadFixtureIds.OwnerAEquipmentLiteralOther,
                UserId = ReadFixtureIds.OwnerA,
                Kind = "Other",
                Name = "Fixture %_!\\ literal",
                OperationalStatus = "Unknown",
                StatusNote = null,
                CapacityMl = null,
                WorkingMinMl = null,
                WorkingRecommendedMl = null,
                WorkingMaxMl = null,
                FermentationMaxMl = null,
                BoilOffMlPerHour = null,
                Notes = null,
                Metadata = null,
                CreatedAt = baseTime,
                UpdatedAt = baseTime.AddMinutes(4),
                ConcurrencyVersion = 1,
                ArchivedAt = null,
            },
            new()
            {
                Id = ReadFixtureIds.OwnerAEquipmentArchivedKettle,
                UserId = ReadFixtureIds.OwnerA,
                Kind = "Kettle",
                Name = "Fixture Archived Kettle",
                OperationalStatus = "Serviceable",
                StatusNote = null,
                CapacityMl = null,
                WorkingMinMl = null,
                WorkingRecommendedMl = null,
                WorkingMaxMl = null,
                FermentationMaxMl = null,
                BoilOffMlPerHour = null,
                Notes = null,
                Metadata = null,
                CreatedAt = baseTime,
                UpdatedAt = baseTime.AddMinutes(30),
                ConcurrencyVersion = 1,
                ArchivedAt = baseTime.AddDays(1),
            },
            new()
            {
                Id = ReadFixtureIds.OwnerBEquipmentKettleA,
                UserId = ReadFixtureIds.OwnerB,
                Kind = "Kettle",
                Name = "Fixture Kettle A",
                OperationalStatus = "Serviceable",
                StatusNote = null,
                CapacityMl = null,
                WorkingMinMl = null,
                WorkingRecommendedMl = null,
                WorkingMaxMl = null,
                FermentationMaxMl = null,
                BoilOffMlPerHour = null,
                Notes = null,
                Metadata = null,
                CreatedAt = baseTime,
                UpdatedAt = baseTime.AddMinutes(40),
                ConcurrencyVersion = 1,
                ArchivedAt = null,
            },
            new()
            {
                Id = ReadFixtureIds.OwnerBEquipmentMeter,
                UserId = ReadFixtureIds.OwnerB,
                Kind = "MeasuringDevice",
                Name = "Fixture OwnerB Meter",
                OperationalStatus = "Serviceable",
                StatusNote = null,
                CapacityMl = null,
                WorkingMinMl = null,
                WorkingRecommendedMl = null,
                WorkingMaxMl = null,
                FermentationMaxMl = null,
                BoilOffMlPerHour = null,
                Notes = null,
                Metadata = null,
                CreatedAt = baseTime,
                UpdatedAt = baseTime.AddMinutes(3),
                ConcurrencyVersion = 1,
                ArchivedAt = null,
            },
        ];

    public static IReadOnlyList<EquipmentPowerRow> CreateEquipmentPowers() =>
        [
            new()
            {
                Id = ReadFixtureIds.OwnerAEquipmentPower1,
                UserId = ReadFixtureIds.OwnerA,
                EquipmentId = ReadFixtureIds.OwnerAEquipmentKettleA,
                Watts = 1800,
                CreatedAt = baseTime,
                UpdatedAt = baseTime.AddMinutes(1),
                ConcurrencyVersion = 1,
                ArchivedAt = null,
            },
            new()
            {
                Id = ReadFixtureIds.OwnerAEquipmentPower2,
                UserId = ReadFixtureIds.OwnerA,
                EquipmentId = ReadFixtureIds.OwnerAEquipmentKettleA,
                Watts = 1000,
                CreatedAt = baseTime,
                UpdatedAt = baseTime.AddMinutes(2),
                ConcurrencyVersion = 1,
                ArchivedAt = null,
            },
            new()
            {
                Id = ReadFixtureIds.OwnerAEquipmentPower3,
                UserId = ReadFixtureIds.OwnerA,
                EquipmentId = ReadFixtureIds.OwnerAEquipmentKettleA,
                Watts = 2500,
                CreatedAt = baseTime,
                UpdatedAt = baseTime.AddMinutes(3),
                ConcurrencyVersion = 1,
                ArchivedAt = baseTime.AddDays(1),
            },
            new()
            {
                Id = ReadFixtureIds.OwnerAEquipmentPower4,
                UserId = ReadFixtureIds.OwnerA,
                EquipmentId = ReadFixtureIds.OwnerAEquipmentArchivedKettle,
                Watts = 1500,
                CreatedAt = baseTime,
                UpdatedAt = baseTime.AddMinutes(4),
                ConcurrencyVersion = 1,
                ArchivedAt = null,
            },
            new()
            {
                Id = ReadFixtureIds.OwnerAEquipmentPower5,
                UserId = ReadFixtureIds.OwnerA,
                EquipmentId = ReadFixtureIds.OwnerAEquipmentArchivedKettle,
                Watts = 2000,
                CreatedAt = baseTime,
                UpdatedAt = baseTime.AddMinutes(5),
                ConcurrencyVersion = 1,
                ArchivedAt = baseTime.AddDays(1),
            },
            new()
            {
                Id = ReadFixtureIds.OwnerBEquipmentPower1,
                UserId = ReadFixtureIds.OwnerB,
                EquipmentId = ReadFixtureIds.OwnerBEquipmentKettleA,
                Watts = 9999,
                CreatedAt = baseTime,
                UpdatedAt = baseTime.AddMinutes(6),
                ConcurrencyVersion = 1,
                ArchivedAt = null,
            },
        ];

    public static IReadOnlyList<MeasurementDeviceRow> CreateMeasurementDevices() =>
        [
            new()
            {
                Id = ReadFixtureIds.OwnerAEquipmentDeviceRefractometer,
                UserId = ReadFixtureIds.OwnerA,
                EquipmentId = ReadFixtureIds.OwnerAEquipmentRefractometer,
                Kind = "Refractometer",
                RawOffset = -0.125m,
                OffsetUnit = "Brix",
                CalibrationTemperatureC = 20m,
                WortCorrectionFactor = 1.04m,
                Notes = "Digital precision refractometer",
                CreatedAt = baseTime,
                UpdatedAt = baseTime.AddMinutes(6),
                ConcurrencyVersion = 1,
                ArchivedAt = null,
            },
            new()
            {
                Id = ReadFixtureIds.OwnerAEquipmentDeviceArchived,
                UserId = ReadFixtureIds.OwnerA,
                EquipmentId = ReadFixtureIds.OwnerAEquipmentArchivedDevice,
                Kind = "Hydrometer",
                RawOffset = null,
                OffsetUnit = null,
                CalibrationTemperatureC = null,
                WortCorrectionFactor = null,
                Notes = null,
                CreatedAt = baseTime,
                UpdatedAt = baseTime.AddMinutes(5),
                ConcurrencyVersion = 1,
                ArchivedAt = baseTime.AddDays(1),
            },
            new()
            {
                Id = ReadFixtureIds.OwnerBEquipmentDeviceMeter,
                UserId = ReadFixtureIds.OwnerB,
                EquipmentId = ReadFixtureIds.OwnerBEquipmentMeter,
                Kind = "PhMeter",
                RawOffset = 0m,
                OffsetUnit = null,
                CalibrationTemperatureC = null,
                WortCorrectionFactor = null,
                Notes = null,
                CreatedAt = baseTime,
                UpdatedAt = baseTime.AddMinutes(3),
                ConcurrencyVersion = 1,
                ArchivedAt = null,
            },
        ];

    public static string EncodeEquipment(EquipmentRow e) =>
        DeterministicRowEncoder.EncodeRow(
            e.Id,
            e.UserId,
            e.Kind,
            e.Name,
            e.OperationalStatus,
            e.StatusNote,
            e.CapacityMl,
            e.WorkingMinMl,
            e.WorkingRecommendedMl,
            e.WorkingMaxMl,
            e.FermentationMaxMl,
            e.BoilOffMlPerHour,
            e.Notes,
            e.Metadata == null ? null : e.Metadata.RootElement.GetRawText(),
            e.CreatedAt,
            e.UpdatedAt,
            e.ConcurrencyVersion,
            e.ArchivedAt
        );

    public static string EncodeEquipmentPower(EquipmentPowerRow ep) =>
        DeterministicRowEncoder.EncodeRow(
            ep.Id,
            ep.UserId,
            ep.EquipmentId,
            ep.Watts,
            ep.CreatedAt,
            ep.UpdatedAt,
            ep.ConcurrencyVersion,
            ep.ArchivedAt
        );

    public static string EncodeMeasurementDevice(MeasurementDeviceRow md) =>
        DeterministicRowEncoder.EncodeRow(
            md.Id,
            md.UserId,
            md.EquipmentId,
            md.Kind,
            md.RawOffset,
            md.OffsetUnit,
            md.CalibrationTemperatureC,
            md.WortCorrectionFactor,
            md.Notes,
            md.CreatedAt,
            md.UpdatedAt,
            md.ConcurrencyVersion,
            md.ArchivedAt
        );

    public static async Task<IReadOnlyList<string>> ComputeLiveEquipmentAsync(
        NpgsqlConnection connection,
        CancellationToken cancellationToken = default
    )
    {
        var rows = new List<string>();
        await using var cmd = new NpgsqlCommand(
            "SELECT \"id\", \"user_id\", \"kind\", \"name\", \"operational_status\", \"status_note\", \"capacity_ml\", \"working_min_ml\", \"working_recommended_ml\", \"working_max_ml\", \"fermentation_max_ml\", \"boil_off_ml_per_hour\", \"notes\", \"metadata\", \"created_at\", \"updated_at\", \"concurrency_version\", \"archived_at\" FROM \"brew\".\"equipment\"",
            connection
        );
        await using var reader = await cmd.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            var id = reader.GetGuid(0);
            var userId = reader.GetGuid(1);
            var kind = reader.GetString(2);
            var name = reader.GetString(3);
            var operationalStatus = reader.GetString(4);
            var statusNote = reader.IsDBNull(5) ? null : reader.GetString(5);
            var capacityMl = reader.IsDBNull(6) ? (decimal?)null : reader.GetDecimal(6);
            var workingMinMl = reader.IsDBNull(7) ? (decimal?)null : reader.GetDecimal(7);
            var workingRecommendedMl = reader.IsDBNull(8) ? (decimal?)null : reader.GetDecimal(8);
            var workingMaxMl = reader.IsDBNull(9) ? (decimal?)null : reader.GetDecimal(9);
            var fermentationMaxMl = reader.IsDBNull(10) ? (decimal?)null : reader.GetDecimal(10);
            var boilOffMlPerHour = reader.IsDBNull(11) ? (decimal?)null : reader.GetDecimal(11);
            var notes = reader.IsDBNull(12) ? null : reader.GetString(12);
            var metadata = reader.IsDBNull(13) ? null : reader.GetString(13);
            var createdAt = reader.GetFieldValue<DateTimeOffset>(14);
            var updatedAt = reader.GetFieldValue<DateTimeOffset>(15);
            var concurrencyVersion = reader.GetInt64(16);
            var archivedAt = reader.IsDBNull(17)
                ? (DateTimeOffset?)null
                : reader.GetFieldValue<DateTimeOffset>(17);

            rows.Add(
                DeterministicRowEncoder.EncodeRow(
                    id,
                    userId,
                    kind,
                    name,
                    operationalStatus,
                    statusNote,
                    capacityMl,
                    workingMinMl,
                    workingRecommendedMl,
                    workingMaxMl,
                    fermentationMaxMl,
                    boilOffMlPerHour,
                    notes,
                    metadata,
                    createdAt,
                    updatedAt,
                    concurrencyVersion,
                    archivedAt
                )
            );
        }

        return rows;
    }

    public static async Task<IReadOnlyList<string>> ComputeLiveEquipmentPowersAsync(
        NpgsqlConnection connection,
        CancellationToken cancellationToken = default
    )
    {
        var rows = new List<string>();
        await using var cmd = new NpgsqlCommand(
            "SELECT \"id\", \"user_id\", \"equipment_id\", \"watts\", \"created_at\", \"updated_at\", \"concurrency_version\", \"archived_at\" FROM \"brew\".\"equipment_power\"",
            connection
        );
        await using var reader = await cmd.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            var id = reader.GetGuid(0);
            var userId = reader.GetGuid(1);
            var equipmentId = reader.GetGuid(2);
            var watts = reader.GetInt32(3);
            var createdAt = reader.GetFieldValue<DateTimeOffset>(4);
            var updatedAt = reader.GetFieldValue<DateTimeOffset>(5);
            var concurrencyVersion = reader.GetInt64(6);
            var archivedAt = reader.IsDBNull(7)
                ? (DateTimeOffset?)null
                : reader.GetFieldValue<DateTimeOffset>(7);

            rows.Add(
                DeterministicRowEncoder.EncodeRow(
                    id,
                    userId,
                    equipmentId,
                    watts,
                    createdAt,
                    updatedAt,
                    concurrencyVersion,
                    archivedAt
                )
            );
        }

        return rows;
    }

    public static async Task<IReadOnlyList<string>> ComputeLiveMeasurementDevicesAsync(
        NpgsqlConnection connection,
        CancellationToken cancellationToken = default
    )
    {
        var rows = new List<string>();
        await using var cmd = new NpgsqlCommand(
            "SELECT \"id\", \"user_id\", \"equipment_id\", \"kind\", \"raw_offset\", \"offset_unit\", \"calibration_temperature_c\", \"wort_correction_factor\", \"notes\", \"created_at\", \"updated_at\", \"concurrency_version\", \"archived_at\" FROM \"brew\".\"measurement_device\"",
            connection
        );
        await using var reader = await cmd.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            var id = reader.GetGuid(0);
            var userId = reader.GetGuid(1);
            var equipmentId = reader.GetGuid(2);
            var kind = reader.GetString(3);
            var rawOffset = reader.IsDBNull(4) ? (decimal?)null : reader.GetDecimal(4);
            var offsetUnit = reader.IsDBNull(5) ? null : reader.GetString(5);
            var calibrationTemperatureC = reader.IsDBNull(6)
                ? (decimal?)null
                : reader.GetDecimal(6);
            var wortCorrectionFactor = reader.IsDBNull(7) ? (decimal?)null : reader.GetDecimal(7);
            var notes = reader.IsDBNull(8) ? null : reader.GetString(8);
            var createdAt = reader.GetFieldValue<DateTimeOffset>(9);
            var updatedAt = reader.GetFieldValue<DateTimeOffset>(10);
            var concurrencyVersion = reader.GetInt64(11);
            var archivedAt = reader.IsDBNull(12)
                ? (DateTimeOffset?)null
                : reader.GetFieldValue<DateTimeOffset>(12);

            rows.Add(
                DeterministicRowEncoder.EncodeRow(
                    id,
                    userId,
                    equipmentId,
                    kind,
                    rawOffset,
                    offsetUnit,
                    calibrationTemperatureC,
                    wortCorrectionFactor,
                    notes,
                    createdAt,
                    updatedAt,
                    concurrencyVersion,
                    archivedAt
                )
            );
        }

        return rows;
    }

    public static async Task InsertEquipmentFixturesAsync(
        NpgsqlConnection conn,
        NpgsqlTransaction tx,
        CancellationToken cancellationToken = default
    )
    {
        var equipment = CreateEquipment();
        foreach (var eq in equipment)
        {
            await using var cmd = new NpgsqlCommand(
                """
                INSERT INTO "brew"."equipment" (
                    "id", "user_id", "kind", "name", "operational_status", "status_note",
                    "capacity_ml", "working_min_ml", "working_recommended_ml", "working_max_ml",
                    "fermentation_max_ml", "boil_off_ml_per_hour", "notes", "metadata",
                    "created_at", "updated_at", "concurrency_version", "archived_at"
                ) VALUES (
                    @id, @user_id, @kind, @name, @operational_status, @status_note,
                    @capacity_ml, @working_min_ml, @working_recommended_ml, @working_max_ml,
                    @fermentation_max_ml, @boil_off_ml_per_hour, @notes, @metadata,
                    @created_at, @updated_at, @concurrency_version, @archived_at
                )
                """,
                conn,
                tx
            );
            cmd.Parameters.AddWithValue("id", eq.Id);
            cmd.Parameters.AddWithValue("user_id", eq.UserId);
            cmd.Parameters.AddWithValue("kind", eq.Kind);
            cmd.Parameters.AddWithValue("name", eq.Name);
            cmd.Parameters.AddWithValue("operational_status", eq.OperationalStatus);
            cmd.Parameters.AddWithValue("status_note", (object?)eq.StatusNote ?? DBNull.Value);
            cmd.Parameters.AddWithValue("capacity_ml", (object?)eq.CapacityMl ?? DBNull.Value);
            cmd.Parameters.AddWithValue("working_min_ml", (object?)eq.WorkingMinMl ?? DBNull.Value);
            cmd.Parameters.AddWithValue(
                "working_recommended_ml",
                (object?)eq.WorkingRecommendedMl ?? DBNull.Value
            );
            cmd.Parameters.AddWithValue("working_max_ml", (object?)eq.WorkingMaxMl ?? DBNull.Value);
            cmd.Parameters.AddWithValue(
                "fermentation_max_ml",
                (object?)eq.FermentationMaxMl ?? DBNull.Value
            );
            cmd.Parameters.AddWithValue(
                "boil_off_ml_per_hour",
                (object?)eq.BoilOffMlPerHour ?? DBNull.Value
            );
            cmd.Parameters.AddWithValue("notes", (object?)eq.Notes ?? DBNull.Value);
            cmd.Parameters.AddWithValue("metadata", (object?)eq.Metadata ?? DBNull.Value);
            cmd.Parameters.AddWithValue("created_at", eq.CreatedAt);
            cmd.Parameters.AddWithValue("updated_at", eq.UpdatedAt);
            cmd.Parameters.AddWithValue("concurrency_version", eq.ConcurrencyVersion);
            cmd.Parameters.AddWithValue("archived_at", (object?)eq.ArchivedAt ?? DBNull.Value);
            await cmd.ExecuteNonQueryAsync(cancellationToken);
        }

        var powers = CreateEquipmentPowers();
        foreach (var pwr in powers)
        {
            await using var cmd = new NpgsqlCommand(
                """
                INSERT INTO "brew"."equipment_power" (
                    "id", "user_id", "equipment_id", "watts", "created_at", "updated_at", "concurrency_version", "archived_at"
                ) VALUES (
                    @id, @user_id, @equipment_id, @watts, @created_at, @updated_at, @concurrency_version, @archived_at
                )
                """,
                conn,
                tx
            );
            cmd.Parameters.AddWithValue("id", pwr.Id);
            cmd.Parameters.AddWithValue("user_id", pwr.UserId);
            cmd.Parameters.AddWithValue("equipment_id", pwr.EquipmentId);
            cmd.Parameters.AddWithValue("watts", pwr.Watts);
            cmd.Parameters.AddWithValue("created_at", pwr.CreatedAt);
            cmd.Parameters.AddWithValue("updated_at", pwr.UpdatedAt);
            cmd.Parameters.AddWithValue("concurrency_version", pwr.ConcurrencyVersion);
            cmd.Parameters.AddWithValue("archived_at", (object?)pwr.ArchivedAt ?? DBNull.Value);
            await cmd.ExecuteNonQueryAsync(cancellationToken);
        }

        var devices = CreateMeasurementDevices();
        foreach (var dev in devices)
        {
            await using var cmd = new NpgsqlCommand(
                """
                INSERT INTO "brew"."measurement_device" (
                    "id", "user_id", "equipment_id", "kind", "raw_offset", "offset_unit",
                    "calibration_temperature_c", "wort_correction_factor", "notes",
                    "created_at", "updated_at", "concurrency_version", "archived_at"
                ) VALUES (
                    @id, @user_id, @equipment_id, @kind, @raw_offset, @offset_unit,
                    @calibration_temperature_c, @wort_correction_factor, @notes,
                    @created_at, @updated_at, @concurrency_version, @archived_at
                )
                """,
                conn,
                tx
            );
            cmd.Parameters.AddWithValue("id", dev.Id);
            cmd.Parameters.AddWithValue("user_id", dev.UserId);
            cmd.Parameters.AddWithValue("equipment_id", dev.EquipmentId);
            cmd.Parameters.AddWithValue("kind", dev.Kind);
            cmd.Parameters.AddWithValue("raw_offset", (object?)dev.RawOffset ?? DBNull.Value);
            cmd.Parameters.AddWithValue("offset_unit", (object?)dev.OffsetUnit ?? DBNull.Value);
            cmd.Parameters.AddWithValue(
                "calibration_temperature_c",
                (object?)dev.CalibrationTemperatureC ?? DBNull.Value
            );
            cmd.Parameters.AddWithValue(
                "wort_correction_factor",
                (object?)dev.WortCorrectionFactor ?? DBNull.Value
            );
            cmd.Parameters.AddWithValue("notes", (object?)dev.Notes ?? DBNull.Value);
            cmd.Parameters.AddWithValue("created_at", dev.CreatedAt);
            cmd.Parameters.AddWithValue("updated_at", dev.UpdatedAt);
            cmd.Parameters.AddWithValue("concurrency_version", dev.ConcurrencyVersion);
            cmd.Parameters.AddWithValue("archived_at", (object?)dev.ArchivedAt ?? DBNull.Value);
            await cmd.ExecuteNonQueryAsync(cancellationToken);
        }
    }
}
