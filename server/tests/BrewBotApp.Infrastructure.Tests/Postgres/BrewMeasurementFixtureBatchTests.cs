using System.Text.RegularExpressions;
using BrewBotApp.TestSupport.Fixtures.Reads;
using BrewBotApp.TestSupport.Postgres.Reads;
using Npgsql;
using NpgsqlTypes;

namespace BrewBotApp.Infrastructure.Tests.Postgres;

public sealed class BrewMeasurementFixtureBatchTests
{
    private static readonly (string Table, int Count, string Columns)[] insertGroups =
    [
        (
            "domain_operation",
            14,
            "id=Uuid user_id=Uuid kind=Text idempotency_key=Text request_hash=Char status=Varchar "
                + "source_message_id=Uuid target_plan_id=Uuid target_session_id=Uuid candidate_recipe_version_id=Uuid "
                + "candidate_measurement_revision_id=Uuid candidate_usage_revision_id=Uuid expires_at=TimestampTz "
                + "committed_at=TimestampTz confirmed_preview_hash=Char confirmed_at=TimestampTz "
                + "confirmation_source_message_id=Uuid confirmation_callback_digest=Bytea error_code=Text "
                + "created_at=TimestampTz updated_at=TimestampTz concurrency_version=Bigint"
        ),
        (
            "brew_measurement",
            10,
            "id=Uuid user_id=Uuid brew_session_id=Uuid kind=Varchar current_revision_id=Uuid "
                + "created_at=TimestampTz updated_at=TimestampTz concurrency_version=Bigint"
        ),
        (
            "measurement_revision",
            11,
            "id=Uuid user_id=Uuid measurement_id=Uuid brew_session_id=Uuid revision_number=Integer operation_id=Uuid "
                + "raw_value=Numeric raw_unit=Text stage=Varchar step_id=Uuid method=Varchar device_id=Uuid "
                + "device_name_snapshot=Text temperature_c=Numeric observed_on=Date observed_at=TimestampTz "
                + "observed_time_zone=Text time_precision=Varchar fermentation_context=Varchar instrument_offset=Numeric "
                + "instrument_offset_unit=Text calibration_temperature_c=Numeric wort_correction_factor=Numeric "
                + "is_void=Boolean notes=Text created_at=TimestampTz"
        ),
        (
            "measurement_correction",
            4,
            "id=Uuid user_id=Uuid measurement_revision_id=Uuid brew_session_id=Uuid original_extract_revision_id=Uuid "
                + "formula_key=Text formula_version=Text corrected_value=Numeric corrected_unit=Text "
                + "original_extract_brix=Numeric state=Varchar unavailable_reason=Text created_at=TimestampTz"
        ),
        (
            "brew_measurement_selection",
            3,
            "id=Uuid user_id=Uuid brew_session_id=Uuid role=Varchar measurement_id=Uuid operation_id=Uuid "
                + "created_at=TimestampTz updated_at=TimestampTz concurrency_version=Bigint"
        ),
    ];

    [Fact]
    public void A_batch_is_disconnected_without_error_barriers()
    {
        IBrewMeasurementFixtureBatchFactory factory = new BrewMeasurementFixtureBatchFactory();
        using var batch = factory.CreateBatch();

        Assert.Null(batch.Connection);
        Assert.Null(batch.Transaction);
        Assert.False(batch.EnableErrorBarriers);
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(1, 14)]
    [InlineData(2, 24)]
    [InlineData(3, 44)]
    [InlineData(4, 48)]
    public void Inserts_have_exact_field_order_values_and_types(int groupIndex, int startIndex)
    {
        using var batch = new BrewMeasurementFixtureBatchFactory().CreateBatch();
        Assert.Equal(51, batch.BatchCommands.Count);

        var group = insertGroups[groupIndex];
        var rows = GetSourceRows(groupIndex);
        var fields = group.Columns.Split(' ').Select(word => word.Split('=')).ToArray();
        var expectedColumns = fields.Select(field => field[0]).ToArray();

        Assert.Equal(group.Count, rows.Length);
        for (var index = 0; index < group.Count; index++)
        {
            var command = batch.BatchCommands[startIndex + index];
            Assert.False(command.AppendErrorBarrier ?? false);
            var sql = Regex.Match(
                command.CommandText,
                @"\A\s*INSERT\s+INTO\s+brew\.([a-z_]+)\s*\(([^)]+)\)\s+VALUES\s*\(([^)]+)\)\s*;?\s*\z",
                RegexOptions.IgnoreCase
            );
            Assert.True(sql.Success, "Expected one parameterized INSERT into a fixed brew table");
            Assert.Equal(group.Table, sql.Groups[1].Value);
            Assert.Equal(
                expectedColumns,
                sql.Groups[2].Value.Split(',').Select(name => name.Trim())
            );
            Assert.Equal(
                expectedColumns.Select(name => "@" + name),
                sql.Groups[3].Value.Split(',').Select(name => name.Trim())
            );
            Assert.Equal(fields.Length, command.Parameters.Count);

            for (var column = 0; column < fields.Length; column++)
            {
                var field = fields[column][0];
                var expectedType = Enum.Parse<NpgsqlDbType>(fields[column][1]);
                var expectedValue =
                    groupIndex == 1 && field == "current_revision_id"
                        ? DBNull.Value
                        : GetValue(rows[index], field) ?? DBNull.Value;
                AssertParameter(command.Parameters[column], field, expectedType, expectedValue);
            }
        }
    }

    [Fact]
    public void Representative_non_null_and_null_parameters_preserve_types_and_fk_prerequisites()
    {
        using var batch = new BrewMeasurementFixtureBatchFactory().CreateBatch();
        Assert.Equal(51, batch.BatchCommands.Count);

        // Operations precede revisions and selections.
        var op2 = batch.BatchCommands[1];
        AssertParameter(
            op2.Parameters["target_plan_id"],
            "target_plan_id",
            NpgsqlDbType.Uuid,
            BrewPlanFixtureIds.Plan4
        );
        AssertParameter(
            op2.Parameters["candidate_measurement_revision_id"],
            "candidate_measurement_revision_id",
            NpgsqlDbType.Uuid,
            DBNull.Value
        );
        AssertParameter(
            op2.Parameters["confirmed_preview_hash"],
            "confirmed_preview_hash",
            NpgsqlDbType.Char,
            DBNull.Value
        );
        AssertParameter(
            op2.Parameters["confirmation_callback_digest"],
            "confirmation_callback_digest",
            NpgsqlDbType.Bytea,
            DBNull.Value
        );

        // Measurement headers insert typed NULL for current_revision_id before revisions.
        var m1Insert = batch.BatchCommands[14];
        AssertParameter(m1Insert.Parameters["kind"], "kind", NpgsqlDbType.Varchar, "Density");
        AssertParameter(
            m1Insert.Parameters["current_revision_id"],
            "current_revision_id",
            NpgsqlDbType.Uuid,
            DBNull.Value
        );

        // Revisions preserve DateOnly, DateTimeOffset, high-precision decimal, zero, and typed NULLs.
        var r3Insert = batch.BatchCommands[26];
        AssertParameter(
            r3Insert.Parameters["raw_value"],
            "raw_value",
            NpgsqlDbType.Numeric,
            6.234567891234m
        );
        AssertParameter(
            r3Insert.Parameters["observed_on"],
            "observed_on",
            NpgsqlDbType.Date,
            new DateOnly(2026, 10, 14)
        );
        AssertParameter(
            r3Insert.Parameters["observed_at"],
            "observed_at",
            NpgsqlDbType.TimestampTz,
            new DateTimeOffset(2026, 10, 14, 5, 15, 0, TimeSpan.Zero)
        );
        AssertParameter(r3Insert.Parameters["step_id"], "step_id", NpgsqlDbType.Uuid, DBNull.Value);

        var r11Insert = batch.BatchCommands[34];
        AssertParameter(r11Insert.Parameters["raw_value"], "raw_value", NpgsqlDbType.Numeric, 0m);
        AssertParameter(
            r11Insert.Parameters["step_id"],
            "step_id",
            NpgsqlDbType.Uuid,
            Guid.Parse("0000002e-0000-0000-0000-000000000003")
        );
        AssertParameter(
            r11Insert.Parameters["temperature_c"],
            "temperature_c",
            NpgsqlDbType.Numeric,
            DBNull.Value
        );

        var r9Insert = batch.BatchCommands[32];
        AssertParameter(r9Insert.Parameters["is_void"], "is_void", NpgsqlDbType.Boolean, true);
        AssertParameter(
            r9Insert.Parameters["observed_at"],
            "observed_at",
            NpgsqlDbType.TimestampTz,
            DBNull.Value
        );

        // Corrections come after revisions (C1..C4 at indices 44..47) and preserve calculated vs unavailable.
        var c1Insert = batch.BatchCommands[44];
        AssertParameter(
            c1Insert.Parameters["corrected_value"],
            "corrected_value",
            NpgsqlDbType.Numeric,
            1.012345678912m
        );
        AssertParameter(
            c1Insert.Parameters["original_extract_revision_id"],
            "original_extract_revision_id",
            NpgsqlDbType.Uuid,
            Guid.Parse("00000037-0000-0000-0000-000000000002")
        );
        AssertParameter(
            c1Insert.Parameters["unavailable_reason"],
            "unavailable_reason",
            NpgsqlDbType.Text,
            DBNull.Value
        );

        var c3Insert = batch.BatchCommands[46];
        AssertParameter(
            c3Insert.Parameters["corrected_value"],
            "corrected_value",
            NpgsqlDbType.Numeric,
            DBNull.Value
        );
        AssertParameter(
            c3Insert.Parameters["corrected_unit"],
            "corrected_unit",
            NpgsqlDbType.Text,
            DBNull.Value
        );
        AssertParameter(
            c3Insert.Parameters["unavailable_reason"],
            "unavailable_reason",
            NpgsqlDbType.Text,
            "MissingReferenceTemperature"
        );

        // Selections come last (indices 48..50).
        var sel3Insert = batch.BatchCommands[50];
        AssertParameter(
            sel3Insert.Parameters["role"],
            "role",
            NpgsqlDbType.Varchar,
            "PreBoilVolume"
        );
        AssertParameter(
            sel3Insert.Parameters["concurrency_version"],
            "concurrency_version",
            NpgsqlDbType.Bigint,
            1L
        );

        // Verify every batch-local FK target is emitted strictly before any referencing INSERT or UPDATE.
        var opIndices = Enumerable
            .Range(0, 14)
            .ToDictionary(i => (Guid)batch.BatchCommands[i].Parameters["id"].Value!);
        var measurementIndices = Enumerable
            .Range(14, 10)
            .ToDictionary(i => (Guid)batch.BatchCommands[i].Parameters["id"].Value!);
        var revisionIndices = Enumerable
            .Range(24, 11)
            .ToDictionary(i => (Guid)batch.BatchCommands[i].Parameters["id"].Value!);

        for (var i = 24; i < 35; i++)
        {
            var cmd = batch.BatchCommands[i];
            Assert.True(opIndices[(Guid)cmd.Parameters["operation_id"].Value!] < i);
            Assert.True(measurementIndices[(Guid)cmd.Parameters["measurement_id"].Value!] < i);
        }

        for (var i = 35; i < 44; i++)
        {
            var cmd = batch.BatchCommands[i];
            Assert.True(measurementIndices[(Guid)cmd.Parameters["id"].Value!] < i);
            Assert.True(revisionIndices[(Guid)cmd.Parameters["current_revision_id"].Value!] < i);
        }

        for (var i = 44; i < 48; i++)
        {
            var cmd = batch.BatchCommands[i];
            Assert.True(
                revisionIndices[(Guid)cmd.Parameters["measurement_revision_id"].Value!] < i
            );
            if (cmd.Parameters["original_extract_revision_id"].Value is Guid sourceId)
            {
                Assert.True(revisionIndices[sourceId] < i);
            }
        }

        for (var i = 48; i < 51; i++)
        {
            var cmd = batch.BatchCommands[i];
            Assert.True(opIndices[(Guid)cmd.Parameters["operation_id"].Value!] < i);
            Assert.True(measurementIndices[(Guid)cmd.Parameters["measurement_id"].Value!] < i);
        }
    }

    [Fact]
    public void Updates_only_assign_the_nine_exact_owned_pointers_after_revisions_exist()
    {
        using var batch = new BrewMeasurementFixtureBatchFactory().CreateBatch();
        Assert.Equal(51, batch.BatchCommands.Count);

        var updates = batch.BatchCommands.Cast<NpgsqlBatchCommand>().Skip(35).Take(9).ToArray();
        var measurementsById = BrewMeasurementFixtureData
            .CreateMeasurements()
            .ToDictionary(m => m.Id);
        (int MeasurementNumber, int RevisionNumber)[] expectedPointers =
        [
            (1, 2),
            (2, 3),
            (3, 4),
            (4, 5),
            (5, 6),
            (6, 7),
            (7, 9),
            (9, 10),
            (10, 11),
        ];
        const string expectedSql =
            "UPDATE brew.brew_measurement SET current_revision_id = @current_revision_id "
            + "WHERE id = @id AND user_id = @user_id AND brew_session_id = @brew_session_id AND current_revision_id IS NULL";

        for (var index = 0; index < expectedPointers.Length; index++)
        {
            var (measurementNumber, revisionNumber) = expectedPointers[index];
            var measurementId = Guid.Parse(
                $"00000036-0000-0000-0000-{measurementNumber:000000000000}"
            );
            var expectedRevisionId = Guid.Parse(
                $"00000037-0000-0000-0000-{revisionNumber:000000000000}"
            );
            var measurement = measurementsById[measurementId];
            var command = updates[index];

            Assert.False(command.AppendErrorBarrier ?? false);
            Assert.Equal(
                expectedSql,
                Regex.Replace(command.CommandText.Trim().TrimEnd(';'), @"\s+", " "),
                ignoreCase: true
            );
            Assert.Equal(4, command.Parameters.Count);
            AssertParameter(
                command.Parameters["current_revision_id"],
                "current_revision_id",
                NpgsqlDbType.Uuid,
                expectedRevisionId
            );
            AssertParameter(command.Parameters["id"], "id", NpgsqlDbType.Uuid, measurement.Id);
            AssertParameter(
                command.Parameters["user_id"],
                "user_id",
                NpgsqlDbType.Uuid,
                ReadFixtureIds.OwnerA
            );
            AssertParameter(
                command.Parameters["brew_session_id"],
                "brew_session_id",
                NpgsqlDbType.Uuid,
                measurement.BrewSessionId
            );
        }
    }

    [Fact]
    public void Callers_cannot_mutate_later_batches()
    {
        var factory = new BrewMeasurementFixtureBatchFactory();
        using var first = factory.CreateBatch();
        using var second = factory.CreateBatch();

        Assert.NotSame(first, second);
        Assert.Equal(51, first.BatchCommands.Count);
        Assert.Equal(51, second.BatchCommands.Count);

        for (var index = 0; index < 51; index++)
        {
            Assert.NotSame(first.BatchCommands[index], second.BatchCommands[index]);
            Assert.Equal(
                first.BatchCommands[index].Parameters.Count,
                second.BatchCommands[index].Parameters.Count
            );
            for (var p = 0; p < first.BatchCommands[index].Parameters.Count; p++)
            {
                Assert.NotSame(
                    first.BatchCommands[index].Parameters[p],
                    second.BatchCommands[index].Parameters[p]
                );
            }
        }

        var savedInsertValue = second.BatchCommands[0].Parameters["id"].Value;
        var savedUpdateValue = second.BatchCommands[43].Parameters["current_revision_id"].Value;
        first.BatchCommands[0].Parameters["id"].Value = Guid.Empty;
        first.BatchCommands[43].Parameters["current_revision_id"].Value = Guid.Empty;

        using var third = factory.CreateBatch();
        Assert.Equal(savedInsertValue, third.BatchCommands[0].Parameters["id"].Value);
        Assert.Equal(
            savedUpdateValue,
            third.BatchCommands[43].Parameters["current_revision_id"].Value
        );
    }

    private static object[] GetSourceRows(int groupIndex) =>
        groupIndex switch
        {
            0 => BrewMeasurementFixtureData.CreateOperations().Cast<object>().ToArray(),
            1 => BrewMeasurementFixtureData.CreateMeasurements().Cast<object>().ToArray(),
            2 => BrewMeasurementFixtureData.CreateRevisions().Cast<object>().ToArray(),
            3 => BrewMeasurementFixtureData.CreateCorrections().Cast<object>().ToArray(),
            4 => BrewMeasurementFixtureData.CreateSelections().Cast<object>().ToArray(),
            _ => throw new ArgumentOutOfRangeException(nameof(groupIndex)),
        };

    private static object? GetValue(object row, string column)
    {
        var propertyName = string.Concat(
            column.Split('_').Select(part => char.ToUpperInvariant(part[0]) + part[1..])
        );
        var property = row.GetType().GetProperty(propertyName);
        Assert.NotNull(property);
        return property.GetValue(row);
    }

    private static void AssertParameter(
        NpgsqlParameter parameter,
        string name,
        NpgsqlDbType type,
        object value
    )
    {
        Assert.Equal(name, parameter.ParameterName.TrimStart('@'));
        Assert.Equal(type, parameter.NpgsqlDbType);
        Assert.Equal(value, parameter.Value);
    }
}
