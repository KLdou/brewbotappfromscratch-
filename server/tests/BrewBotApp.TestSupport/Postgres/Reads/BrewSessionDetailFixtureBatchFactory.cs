using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using BrewBotApp.Infrastructure.Persistence.Models.Identity;
using BrewBotApp.TestSupport.Fixtures.Reads;
using Npgsql;
using NpgsqlTypes;

namespace BrewBotApp.TestSupport.Postgres.Reads;

public sealed class BrewSessionDetailFixtureBatchFactory
    : IBrewSessionDetailFixtureBatchFactory,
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

    private static readonly ColumnBinding<BrewSessionStepRow>[] stepColumns =
    [
        new("id", NpgsqlDbType.Uuid, row => row.Id),
        new("user_id", NpgsqlDbType.Uuid, row => row.UserId),
        new("brew_session_id", NpgsqlDbType.Uuid, row => row.BrewSessionId),
        new("brew_plan_id", NpgsqlDbType.Uuid, row => row.BrewPlanId),
        new("plan_step_id", NpgsqlDbType.Uuid, row => row.PlanStepId),
        new("parent_step_id", NpgsqlDbType.Uuid, row => row.ParentStepId),
        new("kind", NpgsqlDbType.Varchar, row => row.Kind),
        new("name_snapshot", NpgsqlDbType.Text, row => row.NameSnapshot),
        new("position", NpgsqlDbType.Integer, row => row.Position),
        new("status", NpgsqlDbType.Varchar, row => row.Status),
        new("estimated_start_at", NpgsqlDbType.TimestampTz, row => row.EstimatedStartAt),
        new("estimated_end_at", NpgsqlDbType.TimestampTz, row => row.EstimatedEndAt),
        new("actual_start_at", NpgsqlDbType.TimestampTz, row => row.ActualStartAt),
        new("actual_end_at", NpgsqlDbType.TimestampTz, row => row.ActualEndAt),
        new("confirmed_at", NpgsqlDbType.TimestampTz, row => row.ConfirmedAt),
        new("notes", NpgsqlDbType.Text, row => row.Notes),
        new("created_at", NpgsqlDbType.TimestampTz, row => row.CreatedAt),
        new("updated_at", NpgsqlDbType.TimestampTz, row => row.UpdatedAt),
        new("concurrency_version", NpgsqlDbType.Bigint, row => row.ConcurrencyVersion),
        new("plan_revision_id", NpgsqlDbType.Uuid, row => row.PlanRevisionId),
    ];

    private static readonly ColumnBinding<BrewIngredientUsageRow>[] usageColumns =
    [
        new("id", NpgsqlDbType.Uuid, row => row.Id),
        new("user_id", NpgsqlDbType.Uuid, row => row.UserId),
        new("brew_session_id", NpgsqlDbType.Uuid, row => row.BrewSessionId),
        new("brew_plan_id", NpgsqlDbType.Uuid, row => row.BrewPlanId),
        new("plan_ingredient_id", NpgsqlDbType.Uuid, row => row.PlanIngredientId),
        new("inventory_item_id", NpgsqlDbType.Uuid, row => row.InventoryItemId),
        new("canonical_ingredient_id", NpgsqlDbType.Uuid, row => row.CanonicalIngredientId),
        new("stock_mode", NpgsqlDbType.Varchar, row => row.StockMode),
        // Immediate FK to brew_usage_revision requires inserting headers with NULL first.
        new("current_revision_id", NpgsqlDbType.Uuid, _ => null),
        new("created_at", NpgsqlDbType.TimestampTz, row => row.CreatedAt),
        new("updated_at", NpgsqlDbType.TimestampTz, row => row.UpdatedAt),
        new("concurrency_version", NpgsqlDbType.Bigint, row => row.ConcurrencyVersion),
        new("plan_revision_id", NpgsqlDbType.Uuid, row => row.PlanRevisionId),
    ];

    private static readonly ColumnBinding<BrewUsageRevisionRow>[] revisionColumns =
    [
        new("id", NpgsqlDbType.Uuid, row => row.Id),
        new("user_id", NpgsqlDbType.Uuid, row => row.UserId),
        new("usage_id", NpgsqlDbType.Uuid, row => row.UsageId),
        new("brew_session_id", NpgsqlDbType.Uuid, row => row.BrewSessionId),
        new("revision_number", NpgsqlDbType.Integer, row => row.RevisionNumber),
        new("operation_id", NpgsqlDbType.Uuid, row => row.OperationId),
        new("original_name", NpgsqlDbType.Text, row => row.OriginalName),
        new("canonical_at_use_id", NpgsqlDbType.Uuid, row => row.CanonicalAtUseId),
        new("amount", NpgsqlDbType.Numeric, row => row.Amount),
        new("unit", NpgsqlDbType.Varchar, row => row.Unit),
        new("ingredient_kind", NpgsqlDbType.Varchar, row => row.IngredientKind),
        new("manufacturer_name", NpgsqlDbType.Text, row => row.ManufacturerName),
        new("country_of_origin", NpgsqlDbType.Text, row => row.CountryOfOrigin),
        new("form", NpgsqlDbType.Text, row => row.Form),
        new("crop_year", NpgsqlDbType.Integer, row => row.CropYear),
        new("alpha_acid_percent", NpgsqlDbType.Numeric, row => row.AlphaAcidPercent),
        new("color_ebc", NpgsqlDbType.Numeric, row => row.ColorEbc),
        new("extract_percent", NpgsqlDbType.Numeric, row => row.ExtractPercent),
        new("extract_basis", NpgsqlDbType.Varchar, row => row.ExtractBasis),
        new("moisture_percent", NpgsqlDbType.Numeric, row => row.MoisturePercent),
        new("concentration_percent", NpgsqlDbType.Numeric, row => row.ConcentrationPercent),
        new("concentration_basis", NpgsqlDbType.Varchar, row => row.ConcentrationBasis),
        new("density_g_per_ml", NpgsqlDbType.Numeric, row => row.DensityGPerMl),
        new("grain_state", NpgsqlDbType.Varchar, row => row.GrainState),
        new("valuation_id", NpgsqlDbType.Uuid, row => row.ValuationId),
        new("occurred_at", NpgsqlDbType.TimestampTz, row => row.OccurredAt),
        new("is_void", NpgsqlDbType.Boolean, row => row.IsVoid),
        new("notes", NpgsqlDbType.Text, row => row.Notes),
        new("created_at", NpgsqlDbType.TimestampTz, row => row.CreatedAt),
    ];

    private const string updateCurrentRevisionSql = """
        UPDATE brew.brew_ingredient_usage
        SET current_revision_id = @current_revision_id
        WHERE id = @id
          AND user_id = @user_id
          AND brew_session_id = @brew_session_id
          AND brew_plan_id = @brew_plan_id
          AND plan_revision_id = @plan_revision_id
          AND current_revision_id IS NULL
        """;

    public NpgsqlBatch CreateBatch()
    {
        var batch = new NpgsqlBatch();
        var operations = BrewSessionDetailFixtureData.CreateOperations();
        var steps = BrewSessionDetailFixtureData.CreateSteps();
        var usages = BrewSessionDetailFixtureData.CreateUsages();
        var revisions = BrewSessionDetailFixtureData.CreateRevisions();

        AddInserts(
            batch,
            "domain_operation",
            domainOperationColumns,
            operations,
            static row => row.Id
        );
        AddInserts(batch, "brew_session_step", stepColumns, steps, static row => row.Id);
        AddInserts(batch, "brew_ingredient_usage", usageColumns, usages, static row => row.Id);
        AddInserts(batch, "brew_usage_revision", revisionColumns, revisions, static row => row.Id);

        foreach (var usage in usages.OrderBy(row => row.Id.ToString("D"), StringComparer.Ordinal))
        {
            if (usage.CurrentRevisionId is not { } currentRevisionId)
            {
                continue;
            }

            var command = new NpgsqlBatchCommand(updateCurrentRevisionSql);
            AddUuidParameter(command, "current_revision_id", currentRevisionId);
            AddUuidParameter(command, "id", usage.Id);
            AddUuidParameter(command, "user_id", usage.UserId);
            AddUuidParameter(command, "brew_session_id", usage.BrewSessionId);
            AddUuidParameter(command, "brew_plan_id", usage.BrewPlanId);
            AddUuidParameter(command, "plan_revision_id", usage.PlanRevisionId);
            batch.BatchCommands.Add(command);
        }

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
