using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using BrewBotApp.Infrastructure.Persistence.Models.Identity;
using BrewBotApp.TestSupport.Fixtures.Reads;
using Npgsql;
using NpgsqlTypes;

namespace BrewBotApp.TestSupport.Postgres.Reads;

public sealed class BrewMeasurementFixtureBatchFactory
    : IBrewMeasurementFixtureBatchFactory,
        IBrewPlanFixtureBatchFactory
{
    private readonly record struct ColumnBinding<TRow>(
        string Name,
        NpgsqlDbType DbType,
        Func<TRow, object?> GetValue
    );

    private static readonly ColumnBinding<DomainOperationRow>[] domainOperationColumns =
    [
        new("id", NpgsqlDbType.Uuid, row => row.Id),
        new("user_id", NpgsqlDbType.Uuid, row => row.UserId),
        new("kind", NpgsqlDbType.Text, row => row.Kind),
        new("idempotency_key", NpgsqlDbType.Text, row => row.IdempotencyKey),
        new("request_hash", NpgsqlDbType.Char, row => row.RequestHash),
        new("status", NpgsqlDbType.Varchar, row => row.Status),
        new("source_message_id", NpgsqlDbType.Uuid, row => row.SourceMessageId),
        new("target_plan_id", NpgsqlDbType.Uuid, row => row.TargetPlanId),
        new("target_session_id", NpgsqlDbType.Uuid, row => row.TargetSessionId),
        new("candidate_recipe_version_id", NpgsqlDbType.Uuid, row => row.CandidateRecipeVersionId),
        new(
            "candidate_measurement_revision_id",
            NpgsqlDbType.Uuid,
            row => row.CandidateMeasurementRevisionId
        ),
        new("candidate_usage_revision_id", NpgsqlDbType.Uuid, row => row.CandidateUsageRevisionId),
        new("expires_at", NpgsqlDbType.TimestampTz, row => row.ExpiresAt),
        new("committed_at", NpgsqlDbType.TimestampTz, row => row.CommittedAt),
        new("confirmed_preview_hash", NpgsqlDbType.Char, row => row.ConfirmedPreviewHash),
        new("confirmed_at", NpgsqlDbType.TimestampTz, row => row.ConfirmedAt),
        new(
            "confirmation_source_message_id",
            NpgsqlDbType.Uuid,
            row => row.ConfirmationSourceMessageId
        ),
        new(
            "confirmation_callback_digest",
            NpgsqlDbType.Bytea,
            row => row.ConfirmationCallbackDigest
        ),
        new("error_code", NpgsqlDbType.Text, row => row.ErrorCode),
        new("created_at", NpgsqlDbType.TimestampTz, row => row.CreatedAt),
        new("updated_at", NpgsqlDbType.TimestampTz, row => row.UpdatedAt),
        new("concurrency_version", NpgsqlDbType.Bigint, row => row.ConcurrencyVersion),
    ];

    private static readonly ColumnBinding<BrewMeasurementRow>[] measurementColumns =
    [
        new("id", NpgsqlDbType.Uuid, row => row.Id),
        new("user_id", NpgsqlDbType.Uuid, row => row.UserId),
        new("brew_session_id", NpgsqlDbType.Uuid, row => row.BrewSessionId),
        new("kind", NpgsqlDbType.Varchar, row => row.Kind),
        // Immediate circular FK to measurement_revision requires inserting headers with NULL first.
        new("current_revision_id", NpgsqlDbType.Uuid, _ => null),
        new("created_at", NpgsqlDbType.TimestampTz, row => row.CreatedAt),
        new("updated_at", NpgsqlDbType.TimestampTz, row => row.UpdatedAt),
        new("concurrency_version", NpgsqlDbType.Bigint, row => row.ConcurrencyVersion),
    ];

    private static readonly ColumnBinding<MeasurementRevisionRow>[] revisionColumns =
    [
        new("id", NpgsqlDbType.Uuid, row => row.Id),
        new("user_id", NpgsqlDbType.Uuid, row => row.UserId),
        new("measurement_id", NpgsqlDbType.Uuid, row => row.MeasurementId),
        new("brew_session_id", NpgsqlDbType.Uuid, row => row.BrewSessionId),
        new("revision_number", NpgsqlDbType.Integer, row => row.RevisionNumber),
        new("operation_id", NpgsqlDbType.Uuid, row => row.OperationId),
        new("raw_value", NpgsqlDbType.Numeric, row => row.RawValue),
        new("raw_unit", NpgsqlDbType.Text, row => row.RawUnit),
        new("stage", NpgsqlDbType.Varchar, row => row.Stage),
        new("step_id", NpgsqlDbType.Uuid, row => row.StepId),
        new("method", NpgsqlDbType.Varchar, row => row.Method),
        new("device_id", NpgsqlDbType.Uuid, row => row.DeviceId),
        new("device_name_snapshot", NpgsqlDbType.Text, row => row.DeviceNameSnapshot),
        new("temperature_c", NpgsqlDbType.Numeric, row => row.TemperatureC),
        new("observed_on", NpgsqlDbType.Date, row => row.ObservedOn),
        new("observed_at", NpgsqlDbType.TimestampTz, row => row.ObservedAt),
        new("observed_time_zone", NpgsqlDbType.Text, row => row.ObservedTimeZone),
        new("time_precision", NpgsqlDbType.Varchar, row => row.TimePrecision),
        new("fermentation_context", NpgsqlDbType.Varchar, row => row.FermentationContext),
        new("instrument_offset", NpgsqlDbType.Numeric, row => row.InstrumentOffset),
        new("instrument_offset_unit", NpgsqlDbType.Text, row => row.InstrumentOffsetUnit),
        new("calibration_temperature_c", NpgsqlDbType.Numeric, row => row.CalibrationTemperatureC),
        new("wort_correction_factor", NpgsqlDbType.Numeric, row => row.WortCorrectionFactor),
        new("is_void", NpgsqlDbType.Boolean, row => row.IsVoid),
        new("notes", NpgsqlDbType.Text, row => row.Notes),
        new("created_at", NpgsqlDbType.TimestampTz, row => row.CreatedAt),
    ];

    private static readonly ColumnBinding<MeasurementCorrectionRow>[] correctionColumns =
    [
        new("id", NpgsqlDbType.Uuid, row => row.Id),
        new("user_id", NpgsqlDbType.Uuid, row => row.UserId),
        new("measurement_revision_id", NpgsqlDbType.Uuid, row => row.MeasurementRevisionId),
        new("brew_session_id", NpgsqlDbType.Uuid, row => row.BrewSessionId),
        new(
            "original_extract_revision_id",
            NpgsqlDbType.Uuid,
            row => row.OriginalExtractRevisionId
        ),
        new("formula_key", NpgsqlDbType.Text, row => row.FormulaKey),
        new("formula_version", NpgsqlDbType.Text, row => row.FormulaVersion),
        new("corrected_value", NpgsqlDbType.Numeric, row => row.CorrectedValue),
        new("corrected_unit", NpgsqlDbType.Text, row => row.CorrectedUnit),
        new("original_extract_brix", NpgsqlDbType.Numeric, row => row.OriginalExtractBrix),
        new("state", NpgsqlDbType.Varchar, row => row.State),
        new("unavailable_reason", NpgsqlDbType.Text, row => row.UnavailableReason),
        new("created_at", NpgsqlDbType.TimestampTz, row => row.CreatedAt),
    ];

    private static readonly ColumnBinding<BrewMeasurementSelectionRow>[] selectionColumns =
    [
        new("id", NpgsqlDbType.Uuid, row => row.Id),
        new("user_id", NpgsqlDbType.Uuid, row => row.UserId),
        new("brew_session_id", NpgsqlDbType.Uuid, row => row.BrewSessionId),
        new("role", NpgsqlDbType.Varchar, row => row.Role),
        new("measurement_id", NpgsqlDbType.Uuid, row => row.MeasurementId),
        new("operation_id", NpgsqlDbType.Uuid, row => row.OperationId),
        new("created_at", NpgsqlDbType.TimestampTz, row => row.CreatedAt),
        new("updated_at", NpgsqlDbType.TimestampTz, row => row.UpdatedAt),
        new("concurrency_version", NpgsqlDbType.Bigint, row => row.ConcurrencyVersion),
    ];

    private const string updateCurrentRevisionSql = """
        UPDATE brew.brew_measurement
        SET current_revision_id = @current_revision_id
        WHERE id = @id
          AND user_id = @user_id
          AND brew_session_id = @brew_session_id
          AND current_revision_id IS NULL
        """;

    public NpgsqlBatch CreateBatch()
    {
        var batch = new NpgsqlBatch();
        var operations = BrewMeasurementFixtureData.CreateOperations();
        var measurements = BrewMeasurementFixtureData.CreateMeasurements();
        var revisions = BrewMeasurementFixtureData.CreateRevisions();
        var corrections = BrewMeasurementFixtureData.CreateCorrections();
        var selections = BrewMeasurementFixtureData.CreateSelections();

        AddInserts(
            batch,
            "domain_operation",
            domainOperationColumns,
            operations,
            static row => row.Id
        );
        AddInserts(
            batch,
            "brew_measurement",
            measurementColumns,
            measurements,
            static row => row.Id
        );
        AddInserts(batch, "measurement_revision", revisionColumns, revisions, static row => row.Id);

        foreach (
            var measurement in measurements.OrderBy(
                row => row.Id.ToString("D"),
                StringComparer.Ordinal
            )
        )
        {
            if (measurement.CurrentRevisionId is not { } currentRevisionId)
            {
                continue;
            }

            var command = new NpgsqlBatchCommand(updateCurrentRevisionSql);
            AddUuidParameter(command, "current_revision_id", currentRevisionId);
            AddUuidParameter(command, "id", measurement.Id);
            AddUuidParameter(command, "user_id", measurement.UserId);
            AddUuidParameter(command, "brew_session_id", measurement.BrewSessionId);
            batch.BatchCommands.Add(command);
        }

        AddInserts(
            batch,
            "measurement_correction",
            correctionColumns,
            corrections,
            static row => row.Id
        );
        AddInserts(
            batch,
            "brew_measurement_selection",
            selectionColumns,
            selections,
            static row => row.Id
        );

        return batch;
    }

    private static void AddInserts<TRow>(
        NpgsqlBatch batch,
        string table,
        IReadOnlyList<ColumnBinding<TRow>> columns,
        IReadOnlyList<TRow> rows,
        Func<TRow, Guid> getId
    )
    {
        var columnList = string.Join(", ", columns.Select(column => column.Name));
        var parameterList = string.Join(", ", columns.Select(column => "@" + column.Name));
        var sql = $"INSERT INTO brew.{table} ({columnList}) VALUES ({parameterList})";

        foreach (var row in rows.OrderBy(item => getId(item).ToString("D"), StringComparer.Ordinal))
        {
            var command = new NpgsqlBatchCommand(sql);
            foreach (var column in columns)
            {
                command.Parameters.Add(
                    new NpgsqlParameter
                    {
                        ParameterName = column.Name,
                        NpgsqlDbType = column.DbType,
                        Value = column.GetValue(row) ?? DBNull.Value,
                    }
                );
            }

            batch.BatchCommands.Add(command);
        }
    }

    private static void AddUuidParameter(NpgsqlBatchCommand command, string name, Guid value) =>
        command.Parameters.Add(
            new NpgsqlParameter
            {
                ParameterName = name,
                NpgsqlDbType = NpgsqlDbType.Uuid,
                Value = value,
            }
        );
}
