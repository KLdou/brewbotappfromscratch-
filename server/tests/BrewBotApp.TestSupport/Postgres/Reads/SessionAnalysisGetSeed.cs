using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using BrewBotApp.Infrastructure.Persistence.Models.Dictionary;
using BrewBotApp.Infrastructure.Persistence.Models.Identity;
using BrewBotApp.Infrastructure.Persistence.Models.KnowledgeSharing;
using BrewBotApp.TestSupport.Fixtures.Reads;
using Npgsql;
using NpgsqlTypes;

namespace BrewBotApp.TestSupport.Postgres.Reads;

public sealed class SessionAnalysisGetSeed
{
    private static readonly string[] targetMigrations =
    [
        "20261007192548_InitialFullSchema",
        "20261215090725_ActualResultInputs",
    ];

    public IReadOnlyList<string> GetExpectedMigrations() => targetMigrations;

    public void VerifyAssemblyMigrations(IEnumerable<string> assemblyMigrations)
    {
        ArgumentNullException.ThrowIfNull(assemblyMigrations);
        var actual = assemblyMigrations.OrderBy(value => value, StringComparer.Ordinal).ToArray();
        var expected = targetMigrations.OrderBy(value => value, StringComparer.Ordinal).ToArray();
        if (
            !ReadProvisioningMigrationTarget.IsAllowedAssemblyChainForExpectedMigrations(
                actual,
                expected
            )
        )
        {
            throw new InvalidOperationException(
                "Assembly migrations do not match session-analysis-v1 target migrations."
            );
        }
    }

    public NpgsqlBatch CreateSessionAnalysisBatch()
    {
        var batch = new NpgsqlBatch { EnableErrorBarriers = false };

        var docs = SessionAnalysisFixtureData.CreateKnowledgeDocuments();
        var docVersions = SessionAnalysisFixtureData.CreateKnowledgeDocumentVersions();
        var refs = SessionAnalysisFixtureData.CreateIngredientReferences();
        var ops = SessionAnalysisFixtureData.CreateOperations();
        var usages = SessionAnalysisFixtureData.CreateUsages();
        var usageRevs = SessionAnalysisFixtureData.CreateUsageRevisions();
        var events = SessionAnalysisFixtureData.CreateBrewEvents();

        try
        {
            foreach (var doc in docs.OrderBy(r => r.Id.ToString("D"), StringComparer.Ordinal))
            {
                AddKnowledgeDocumentInitial(batch, doc);
            }

            foreach (
                var ver in docVersions.OrderBy(r => r.Id.ToString("D"), StringComparer.Ordinal)
            )
            {
                AddKnowledgeDocumentVersion(batch, ver);
            }

            foreach (
                var doc in docs.Where(d => d.CurrentVersionId.HasValue)
                    .OrderBy(r => r.Id.ToString("D"), StringComparer.Ordinal)
            )
            {
                AddKnowledgeDocumentCurrentVersionRestore(batch, doc);
            }

            foreach (var r in refs.OrderBy(r => r.Id.ToString("D"), StringComparer.Ordinal))
            {
                AddIngredientReference(batch, r);
            }

            foreach (var op in ops.OrderBy(r => r.Id.ToString("D"), StringComparer.Ordinal))
            {
                AddOperation(batch, op);
            }

            foreach (var u in usages.OrderBy(r => r.Id.ToString("D"), StringComparer.Ordinal))
            {
                AddUsageInitial(batch, u);
            }

            foreach (var rev in usageRevs.OrderBy(r => r.Id.ToString("D"), StringComparer.Ordinal))
            {
                AddUsageRevision(batch, rev);
            }

            foreach (
                var u in usages
                    .Where(x => x.CurrentRevisionId.HasValue)
                    .OrderBy(r => r.Id.ToString("D"), StringComparer.Ordinal)
            )
            {
                AddUsageCurrentRevisionRestore(batch, u);
            }

            foreach (var ev in events.OrderBy(r => r.Id.ToString("D"), StringComparer.Ordinal))
            {
                AddBrewEvent(batch, ev);
            }
        }
        finally
        {
            foreach (var ev in events)
            {
                ev.Metadata?.Dispose();
            }
        }

        return batch;
    }

    public async Task SeedAllAsync(
        BrewBotDbContext context,
        NpgsqlConnection adminConnection,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(adminConnection);
        cancellationToken.ThrowIfCancellationRequested();

        await new ActualResultGetSeed().SeedAllAsync(context, adminConnection, cancellationToken);
        await using var batch = this.CreateSessionAnalysisBatch();
        await using var transaction = await adminConnection.BeginTransactionAsync(
            cancellationToken
        );

        batch.Connection = adminConnection;
        batch.Transaction = transaction;
        batch.Timeout = 30;
        await batch.ExecuteNonQueryAsync(cancellationToken);

        var affectedPerCommand = new List<int>(batch.BatchCommands.Count);
        foreach (var command in batch.BatchCommands)
        {
            affectedPerCommand.Add(checked((int)command.RecordsAffected));
        }

        ActualResultGetSeed.ValidateAffectedRows(affectedPerCommand, batch.BatchCommands.Count);

        await using (
            var verifyConstraints = new NpgsqlCommand(
                "SET CONSTRAINTS ALL IMMEDIATE",
                adminConnection,
                transaction
            )
        )
        {
            await verifyConstraints.ExecuteNonQueryAsync(cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
    }

    private static void AddKnowledgeDocumentInitial(NpgsqlBatch batch, KnowledgeDocumentRow row) =>
        AddInsert(
            batch,
            "knowledge_document",
            ("id", row.Id, NpgsqlDbType.Uuid),
            ("key", row.Key, NpgsqlDbType.Text),
            ("title", row.Title, NpgsqlDbType.Text),
            ("kind", row.Kind, NpgsqlDbType.Varchar),
            ("current_version_id", null, NpgsqlDbType.Uuid),
            ("is_active", row.IsActive, NpgsqlDbType.Boolean),
            ("created_at", row.CreatedAt, NpgsqlDbType.TimestampTz),
            ("updated_at", row.UpdatedAt, NpgsqlDbType.TimestampTz),
            ("concurrency_version", row.ConcurrencyVersion, NpgsqlDbType.Bigint)
        );

    private static void AddKnowledgeDocumentVersion(
        NpgsqlBatch batch,
        KnowledgeDocumentVersionRow row
    ) =>
        AddInsert(
            batch,
            "knowledge_document_version",
            ("id", row.Id, NpgsqlDbType.Uuid),
            ("document_id", row.DocumentId, NpgsqlDbType.Uuid),
            ("edition", row.Edition, NpgsqlDbType.Text),
            ("content_hash", row.ContentHash, NpgsqlDbType.Char),
            ("title", row.Title, NpgsqlDbType.Text),
            ("author", row.Author, NpgsqlDbType.Text),
            ("url", row.Url, NpgsqlDbType.Text),
            ("source_locator", row.SourceLocator, NpgsqlDbType.Text),
            ("git_revision", row.GitRevision, NpgsqlDbType.Text),
            ("content_text", row.ContentText, NpgsqlDbType.Text),
            ("verified_at", row.VerifiedAt, NpgsqlDbType.TimestampTz),
            ("created_at", row.CreatedAt, NpgsqlDbType.TimestampTz)
        );

    private static void AddKnowledgeDocumentCurrentVersionRestore(
        NpgsqlBatch batch,
        KnowledgeDocumentRow row
    )
    {
        var command = new NpgsqlBatchCommand(
            "UPDATE brew.knowledge_document SET current_version_id = @current_version_id WHERE id = @id AND current_version_id IS NULL"
        );
        AddParameter(command, "current_version_id", row.CurrentVersionId, NpgsqlDbType.Uuid);
        AddParameter(command, "id", row.Id, NpgsqlDbType.Uuid);
        batch.BatchCommands.Add(command);
    }

    private static void AddIngredientReference(NpgsqlBatch batch, IngredientReferenceRow row) =>
        AddInsert(
            batch,
            "ingredient_reference",
            ("id", row.Id, NpgsqlDbType.Uuid),
            ("canonical_ingredient_id", row.CanonicalIngredientId, NpgsqlDbType.Uuid),
            ("revision_number", row.RevisionNumber, NpgsqlDbType.Integer),
            ("ingredient_kind", row.IngredientKind, NpgsqlDbType.Varchar),
            ("manufacturer_name", row.ManufacturerName, NpgsqlDbType.Text),
            ("country_of_origin", row.CountryOfOrigin, NpgsqlDbType.Text),
            ("form", row.Form, NpgsqlDbType.Text),
            ("crop_year", row.CropYear, NpgsqlDbType.Integer),
            ("alpha_acid_percent", row.AlphaAcidPercent, NpgsqlDbType.Numeric),
            ("color_ebc", row.ColorEbc, NpgsqlDbType.Numeric),
            ("extract_percent", row.ExtractPercent, NpgsqlDbType.Numeric),
            ("extract_basis", row.ExtractBasis, NpgsqlDbType.Varchar),
            ("moisture_percent", row.MoisturePercent, NpgsqlDbType.Numeric),
            ("concentration_percent", row.ConcentrationPercent, NpgsqlDbType.Numeric),
            ("concentration_basis", row.ConcentrationBasis, NpgsqlDbType.Varchar),
            ("density_g_per_ml", row.DensityGPerMl, NpgsqlDbType.Numeric),
            ("grain_state", row.GrainState, NpgsqlDbType.Varchar),
            ("source_document_version_id", row.SourceDocumentVersionId, NpgsqlDbType.Uuid),
            ("source_locator", row.SourceLocator, NpgsqlDbType.Text),
            ("effective_from", row.EffectiveFrom, NpgsqlDbType.TimestampTz),
            ("created_at", row.CreatedAt, NpgsqlDbType.TimestampTz)
        );

    private static void AddOperation(NpgsqlBatch batch, DomainOperationRow row) =>
        AddInsert(
            batch,
            "domain_operation",
            ("id", row.Id, NpgsqlDbType.Uuid),
            ("user_id", row.UserId, NpgsqlDbType.Uuid),
            ("kind", row.Kind, NpgsqlDbType.Text),
            ("idempotency_key", row.IdempotencyKey, NpgsqlDbType.Text),
            ("request_hash", row.RequestHash, NpgsqlDbType.Char),
            ("status", row.Status, NpgsqlDbType.Varchar),
            ("target_plan_id", row.TargetPlanId, NpgsqlDbType.Uuid),
            ("target_session_id", row.TargetSessionId, NpgsqlDbType.Uuid),
            ("committed_at", row.CommittedAt, NpgsqlDbType.TimestampTz),
            ("created_at", row.CreatedAt, NpgsqlDbType.TimestampTz),
            ("updated_at", row.UpdatedAt, NpgsqlDbType.TimestampTz),
            ("concurrency_version", row.ConcurrencyVersion, NpgsqlDbType.Bigint)
        );

    private static void AddUsageInitial(NpgsqlBatch batch, BrewIngredientUsageRow row) =>
        AddInsert(
            batch,
            "brew_ingredient_usage",
            ("id", row.Id, NpgsqlDbType.Uuid),
            ("user_id", row.UserId, NpgsqlDbType.Uuid),
            ("brew_session_id", row.BrewSessionId, NpgsqlDbType.Uuid),
            ("brew_plan_id", row.BrewPlanId, NpgsqlDbType.Uuid),
            ("plan_ingredient_id", row.PlanIngredientId, NpgsqlDbType.Uuid),
            ("inventory_item_id", row.InventoryItemId, NpgsqlDbType.Uuid),
            ("canonical_ingredient_id", row.CanonicalIngredientId, NpgsqlDbType.Uuid),
            ("stock_mode", row.StockMode, NpgsqlDbType.Varchar),
            ("current_revision_id", null, NpgsqlDbType.Uuid),
            ("created_at", row.CreatedAt, NpgsqlDbType.TimestampTz),
            ("updated_at", row.UpdatedAt, NpgsqlDbType.TimestampTz),
            ("concurrency_version", row.ConcurrencyVersion, NpgsqlDbType.Bigint),
            ("plan_revision_id", row.PlanRevisionId, NpgsqlDbType.Uuid)
        );

    private static void AddUsageRevision(NpgsqlBatch batch, BrewUsageRevisionRow row) =>
        AddInsert(
            batch,
            "brew_usage_revision",
            ("id", row.Id, NpgsqlDbType.Uuid),
            ("user_id", row.UserId, NpgsqlDbType.Uuid),
            ("usage_id", row.UsageId, NpgsqlDbType.Uuid),
            ("brew_session_id", row.BrewSessionId, NpgsqlDbType.Uuid),
            ("revision_number", row.RevisionNumber, NpgsqlDbType.Integer),
            ("operation_id", row.OperationId, NpgsqlDbType.Uuid),
            ("original_name", row.OriginalName, NpgsqlDbType.Text),
            ("canonical_at_use_id", row.CanonicalAtUseId, NpgsqlDbType.Uuid),
            ("amount", row.Amount, NpgsqlDbType.Numeric),
            ("unit", row.Unit, NpgsqlDbType.Varchar),
            ("ingredient_kind", row.IngredientKind, NpgsqlDbType.Varchar),
            ("manufacturer_name", row.ManufacturerName, NpgsqlDbType.Text),
            ("country_of_origin", row.CountryOfOrigin, NpgsqlDbType.Text),
            ("form", row.Form, NpgsqlDbType.Text),
            ("crop_year", row.CropYear, NpgsqlDbType.Integer),
            ("alpha_acid_percent", row.AlphaAcidPercent, NpgsqlDbType.Numeric),
            ("color_ebc", row.ColorEbc, NpgsqlDbType.Numeric),
            ("extract_percent", row.ExtractPercent, NpgsqlDbType.Numeric),
            ("extract_basis", row.ExtractBasis, NpgsqlDbType.Varchar),
            ("moisture_percent", row.MoisturePercent, NpgsqlDbType.Numeric),
            ("concentration_percent", row.ConcentrationPercent, NpgsqlDbType.Numeric),
            ("concentration_basis", row.ConcentrationBasis, NpgsqlDbType.Varchar),
            ("density_g_per_ml", row.DensityGPerMl, NpgsqlDbType.Numeric),
            ("grain_state", row.GrainState, NpgsqlDbType.Varchar),
            ("valuation_id", row.ValuationId, NpgsqlDbType.Uuid),
            ("occurred_at", row.OccurredAt, NpgsqlDbType.TimestampTz),
            ("is_void", row.IsVoid, NpgsqlDbType.Boolean),
            ("notes", row.Notes, NpgsqlDbType.Text),
            ("created_at", row.CreatedAt, NpgsqlDbType.TimestampTz)
        );

    private static void AddUsageCurrentRevisionRestore(
        NpgsqlBatch batch,
        BrewIngredientUsageRow row
    )
    {
        var command = new NpgsqlBatchCommand(
            "UPDATE brew.brew_ingredient_usage SET current_revision_id = @current_revision_id WHERE id = @id AND user_id = @user_id AND brew_session_id = @brew_session_id AND current_revision_id IS NULL"
        );
        AddParameter(command, "current_revision_id", row.CurrentRevisionId, NpgsqlDbType.Uuid);
        AddParameter(command, "id", row.Id, NpgsqlDbType.Uuid);
        AddParameter(command, "user_id", row.UserId, NpgsqlDbType.Uuid);
        AddParameter(command, "brew_session_id", row.BrewSessionId, NpgsqlDbType.Uuid);
        batch.BatchCommands.Add(command);
    }

    private static void AddBrewEvent(NpgsqlBatch batch, BrewEventRow row) =>
        AddInsert(
            batch,
            "brew_event",
            ("id", row.Id, NpgsqlDbType.Uuid),
            ("user_id", row.UserId, NpgsqlDbType.Uuid),
            ("brew_session_id", row.BrewSessionId, NpgsqlDbType.Uuid),
            ("operation_id", row.OperationId, NpgsqlDbType.Uuid),
            ("kind", row.Kind, NpgsqlDbType.Text),
            ("occurred_at", row.OccurredAt, NpgsqlDbType.TimestampTz),
            ("description", row.Description, NpgsqlDbType.Text),
            ("step_id", row.StepId, NpgsqlDbType.Uuid),
            ("usage_id", row.UsageId, NpgsqlDbType.Uuid),
            ("measurement_id", row.MeasurementId, NpgsqlDbType.Uuid),
            (
                "metadata",
                row.Metadata is null
                    ? null
                    : SessionAnalysisFixtureEncoder.SerializeCanonicalJson(row.Metadata),
                NpgsqlDbType.Jsonb
            ),
            ("created_at", row.CreatedAt, NpgsqlDbType.TimestampTz)
        );

    private static void AddInsert(
        NpgsqlBatch batch,
        string table,
        params (string Column, object? Value, NpgsqlDbType Type)[] fields
    )
    {
        var columns = string.Join(", ", fields.Select(field => field.Column));
        var parameters = string.Join(", ", fields.Select(field => "@" + field.Column));
        var command = new NpgsqlBatchCommand(
            $"INSERT INTO brew.{table} ({columns}) VALUES ({parameters})"
        );
        foreach (var field in fields)
        {
            AddParameter(command, field.Column, field.Value, field.Type);
        }

        batch.BatchCommands.Add(command);
    }

    private static void AddParameter(
        NpgsqlBatchCommand command,
        string name,
        object? value,
        NpgsqlDbType type
    ) =>
        command.Parameters.Add(
            new NpgsqlParameter
            {
                ParameterName = name,
                NpgsqlDbType = type,
                Value = value ?? DBNull.Value,
            }
        );
}
