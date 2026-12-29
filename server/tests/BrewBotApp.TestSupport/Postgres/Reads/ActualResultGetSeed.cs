using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using BrewBotApp.Infrastructure.Persistence.Models.Identity;
using BrewBotApp.Infrastructure.Persistence.Models.RecipesPlans;
using BrewBotApp.TestSupport.Fixtures.Reads;
using Npgsql;
using NpgsqlTypes;

namespace BrewBotApp.TestSupport.Postgres.Reads;

public sealed class ActualResultGetSeed : IActualResultGetSeed
{
    public IReadOnlyList<string> GetExpectedMigrations() =>
        ActualResultGetSnapshot.TargetMigrations;

    public void VerifyAssemblyMigrations(IEnumerable<string> assemblyMigrations)
    {
        ArgumentNullException.ThrowIfNull(assemblyMigrations);
        var actual = assemblyMigrations.OrderBy(value => value, StringComparer.Ordinal).ToArray();
        var expected = ActualResultGetSnapshot
            .TargetMigrations.OrderBy(value => value, StringComparer.Ordinal)
            .ToArray();

        if (
            !ReadProvisioningMigrationTarget.IsAllowedAssemblyChainForExpectedMigrations(
                actual,
                expected
            )
        )
        {
            throw new ActualResultGetOperationException(
                ActualResultGetCommands.PrepareCommand,
                "verify-migrations",
                "AssemblyMigrationMismatch"
            );
        }
    }

    public IReadOnlyList<NpgsqlBatch> CreateExtensionBatches() =>
        [
            new BrewPlanFixtureBatchFactory().CreateBatch(),
            new BrewPlanResourcesFixtureBatchFactory().CreateBatch(),
            new BrewSessionDetailFixtureBatchFactory().CreateBatch(),
            new BrewMeasurementFixtureBatchFactory().CreateBatch(),
            new InventoryHistoryFixtureBatchFactory().CreateBatch(),
            this.CreateOwnerCBatch(),
        ];

    public NpgsqlBatch CreateOwnerCBatch()
    {
        var batch = new NpgsqlBatch { EnableErrorBarriers = false };

        var users = ActualResultFixtureData.CreateUsers();
        var operations = ActualResultFixtureData.CreateOperations();
        var recipes = ActualResultFixtureData.CreateRecipes();
        var recipeVersions = ActualResultFixtureData.CreateRecipeVersions();
        var plans = ActualResultFixtureData.CreateBrewPlans();
        var planRevisions = ActualResultFixtureData.CreateBrewPlanRevisions();
        var planSteps = ActualResultFixtureData.CreateBrewPlanSteps();
        var sessions = ActualResultFixtureData.CreateBrewSessions();
        var sessionSteps = ActualResultFixtureData.CreateBrewSessionSteps();
        var usages = ActualResultFixtureData.CreateUsages();
        var usageRevisions = ActualResultFixtureData.CreateUsageRevisions();
        var measurements = ActualResultFixtureData.CreateMeasurements();
        var measurementRevisions = ActualResultFixtureData.CreateMeasurementRevisions();
        var corrections = ActualResultFixtureData.CreateMeasurementCorrections();
        var selections = ActualResultFixtureData.CreateMeasurementSelections();
        var calculations = ActualResultFixtureData.CreateCalculations();
        var calcMeasurementInputs = ActualResultFixtureData.CreateCalculationMeasurementInputs();
        var calcUsageInputs = ActualResultFixtureData.CreateCalculationUsageInputs();

        if (
            calculations.Count != ActualResultGetSnapshot.ExpectedOwnerCCalculations
            || calcMeasurementInputs.Count
                != ActualResultGetSnapshot.ExpectedOwnerCMeasurementInputs
            || calcUsageInputs.Count != ActualResultGetSnapshot.ExpectedOwnerCUsageInputs
        )
        {
            throw new ActualResultGetOperationException(
                ActualResultGetCommands.PrepareCommand,
                "seed-owner-c",
                "UnexpectedOwnerCFixtureCounts"
            );
        }

        foreach (var user in users.OrderBy(r => r.Id.ToString("D"), StringComparer.Ordinal))
        {
            AddUser(batch, user);
        }

        foreach (var op in operations.OrderBy(r => r.Id.ToString("D"), StringComparer.Ordinal))
        {
            AddOperation(batch, op);
        }

        foreach (var recipe in recipes.OrderBy(r => r.Id.ToString("D"), StringComparer.Ordinal))
        {
            AddRecipeInitial(batch, recipe);
        }

        foreach (
            var version in recipeVersions.OrderBy(r => r.Id.ToString("D"), StringComparer.Ordinal)
        )
        {
            AddRecipeVersion(batch, version);
        }

        foreach (
            var recipe in recipes
                .Where(r => r.CurrentVersionId.HasValue || r.State != "Proposed")
                .OrderBy(r => r.Id.ToString("D"), StringComparer.Ordinal)
        )
        {
            AddRecipeRestore(batch, recipe);
        }

        foreach (var plan in plans.OrderBy(r => r.Id.ToString("D"), StringComparer.Ordinal))
        {
            AddPlanInitial(batch, plan);
        }

        foreach (
            var revision in planRevisions.OrderBy(r => r.Id.ToString("D"), StringComparer.Ordinal)
        )
        {
            AddPlanRevision(batch, revision);
        }

        foreach (
            var plan in plans
                .Where(p => p.FrozenRevisionId.HasValue)
                .OrderBy(r => r.Id.ToString("D"), StringComparer.Ordinal)
        )
        {
            AddPlanFreezeRestore(batch, plan);
        }

        foreach (var step in planSteps.OrderBy(r => r.Id.ToString("D"), StringComparer.Ordinal))
        {
            AddPlanStep(batch, step);
        }

        foreach (var session in sessions.OrderBy(r => r.Id.ToString("D"), StringComparer.Ordinal))
        {
            AddSessionInitial(batch, session);
        }

        foreach (var step in sessionSteps.OrderBy(r => r.Id.ToString("D"), StringComparer.Ordinal))
        {
            AddSessionStep(batch, step);
        }

        foreach (
            var session in sessions
                .Where(s => s.BoilStepId.HasValue)
                .OrderBy(r => r.Id.ToString("D"), StringComparer.Ordinal)
        )
        {
            AddSessionBoilStepRestore(batch, session);
        }

        foreach (var usage in usages.OrderBy(r => r.Id.ToString("D"), StringComparer.Ordinal))
        {
            AddUsageInitial(batch, usage);
        }

        foreach (
            var revision in usageRevisions.OrderBy(r => r.Id.ToString("D"), StringComparer.Ordinal)
        )
        {
            AddUsageRevision(batch, revision);
        }

        foreach (
            var usage in usages
                .Where(u => u.CurrentRevisionId.HasValue)
                .OrderBy(r => r.Id.ToString("D"), StringComparer.Ordinal)
        )
        {
            AddUsageCurrentRevisionRestore(batch, usage);
        }

        foreach (
            var measurement in measurements.OrderBy(r => r.Id.ToString("D"), StringComparer.Ordinal)
        )
        {
            AddMeasurementInitial(batch, measurement);
        }

        foreach (
            var revision in measurementRevisions.OrderBy(
                r => r.Id.ToString("D"),
                StringComparer.Ordinal
            )
        )
        {
            AddMeasurementRevision(batch, revision);
        }

        foreach (
            var measurement in measurements
                .Where(m => m.CurrentRevisionId.HasValue)
                .OrderBy(r => r.Id.ToString("D"), StringComparer.Ordinal)
        )
        {
            AddMeasurementCurrentRevisionRestore(batch, measurement);
        }

        foreach (
            var correction in corrections.OrderBy(r => r.Id.ToString("D"), StringComparer.Ordinal)
        )
        {
            AddMeasurementCorrection(batch, correction);
        }

        foreach (
            var selection in selections.OrderBy(r => r.Id.ToString("D"), StringComparer.Ordinal)
        )
        {
            AddMeasurementSelection(batch, selection);
        }

        foreach (
            var calculation in calculations.OrderBy(r => r.Id.ToString("D"), StringComparer.Ordinal)
        )
        {
            AddCalculation(batch, calculation);
        }

        foreach (
            var input in calcMeasurementInputs.OrderBy(
                r => r.Id.ToString("D"),
                StringComparer.Ordinal
            )
        )
        {
            AddCalculationMeasurementInput(batch, input);
        }

        foreach (
            var input in calcUsageInputs.OrderBy(r => r.Id.ToString("D"), StringComparer.Ordinal)
        )
        {
            AddCalculationUsageInput(batch, input);
        }

        foreach (
            var session in sessions
                .Where(s => s.CurrentCalculationId.HasValue)
                .OrderBy(r => r.Id.ToString("D"), StringComparer.Ordinal)
        )
        {
            AddSessionCurrentCalculationRestore(batch, session);
        }

        return batch;
    }

    public async Task SeedExtensionsAsync(
        NpgsqlConnection adminConnection,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentNullException.ThrowIfNull(adminConnection);

        var batches = this.CreateExtensionBatches();
        try
        {
            await using var transaction = await adminConnection.BeginTransactionAsync(
                cancellationToken
            );

            foreach (var batch in batches)
            {
                batch.Connection = adminConnection;
                batch.Transaction = transaction;
                batch.Timeout = 30;
                await batch.ExecuteNonQueryAsync(cancellationToken);
                var affectedPerCommand = new List<int>(batch.BatchCommands.Count);
                foreach (var command in batch.BatchCommands)
                {
                    affectedPerCommand.Add(checked((int)command.RecordsAffected));
                }
                ValidateAffectedRows(affectedPerCommand, batch.BatchCommands.Count);
            }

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
        finally
        {
            foreach (var batch in batches)
            {
                await batch.DisposeAsync();
            }
        }
    }

    public static void ValidateAffectedRows(
        IEnumerable<int> affectedPerCommand,
        int expectedCommandCount
    )
    {
        ArgumentNullException.ThrowIfNull(affectedPerCommand);
        var values = affectedPerCommand.ToArray();
        if (values.Length != expectedCommandCount || values.Any(value => value != 1))
        {
            throw new ActualResultGetOperationException(
                ActualResultGetCommands.PrepareCommand,
                "seed-extensions",
                "UnexpectedAffectedRowCount"
            );
        }
    }

    public async Task SeedAllAsync(
        BrewBotDbContext context,
        NpgsqlConnection adminConnection,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(adminConnection);

        await ReadFixtureData.SeedAsync(context, cancellationToken);
        await this.SeedExtensionsAsync(adminConnection, cancellationToken);
    }

    private static void AddUser(NpgsqlBatch batch, AppUserRow row) =>
        AddInsert(
            batch,
            "app_user",
            ("id", row.Id, NpgsqlDbType.Uuid),
            ("display_name", row.DisplayName, NpgsqlDbType.Text),
            ("is_admin", row.IsAdmin, NpgsqlDbType.Boolean),
            ("created_at", row.CreatedAt, NpgsqlDbType.TimestampTz),
            ("updated_at", row.UpdatedAt, NpgsqlDbType.TimestampTz),
            ("concurrency_version", row.ConcurrencyVersion, NpgsqlDbType.Bigint),
            ("archived_at", row.ArchivedAt, NpgsqlDbType.TimestampTz)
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
            ("committed_at", row.CommittedAt, NpgsqlDbType.TimestampTz),
            ("created_at", row.CreatedAt, NpgsqlDbType.TimestampTz),
            ("updated_at", row.UpdatedAt, NpgsqlDbType.TimestampTz),
            ("concurrency_version", row.ConcurrencyVersion, NpgsqlDbType.Bigint)
        );

    private static void AddRecipeInitial(NpgsqlBatch batch, RecipeRow row) =>
        AddInsert(
            batch,
            "recipe",
            ("id", row.Id, NpgsqlDbType.Uuid),
            ("user_id", row.UserId, NpgsqlDbType.Uuid),
            ("name", row.Name, NpgsqlDbType.Text),
            ("state", "Proposed", NpgsqlDbType.Varchar),
            ("visibility", row.Visibility, NpgsqlDbType.Varchar),
            ("current_version_id", null, NpgsqlDbType.Uuid),
            ("created_at", row.CreatedAt, NpgsqlDbType.TimestampTz),
            ("updated_at", row.UpdatedAt, NpgsqlDbType.TimestampTz),
            ("concurrency_version", row.ConcurrencyVersion, NpgsqlDbType.Bigint)
        );

    private static void AddRecipeVersion(NpgsqlBatch batch, RecipeVersionRow row) =>
        AddInsert(
            batch,
            "recipe_version",
            ("id", row.Id, NpgsqlDbType.Uuid),
            ("user_id", row.UserId, NpgsqlDbType.Uuid),
            ("recipe_id", row.RecipeId, NpgsqlDbType.Uuid),
            ("revision_number", row.RevisionNumber, NpgsqlDbType.Integer),
            ("name_snapshot", row.NameSnapshot, NpgsqlDbType.Text),
            ("source_kind", row.SourceKind, NpgsqlDbType.Text),
            ("proposal_operation_id", row.ProposalOperationId, NpgsqlDbType.Uuid),
            ("accepted_at", row.AcceptedAt, NpgsqlDbType.TimestampTz),
            ("created_at", row.CreatedAt, NpgsqlDbType.TimestampTz)
        );

    private static void AddRecipeRestore(NpgsqlBatch batch, RecipeRow row)
    {
        var command = new NpgsqlBatchCommand(
            "UPDATE brew.recipe SET current_version_id = @current_version_id, state = @state WHERE id = @id AND user_id = @user_id AND current_version_id IS NULL"
        );
        AddParameter(command, "current_version_id", row.CurrentVersionId, NpgsqlDbType.Uuid);
        AddParameter(command, "state", row.State, NpgsqlDbType.Varchar);
        AddParameter(command, "id", row.Id, NpgsqlDbType.Uuid);
        AddParameter(command, "user_id", row.UserId, NpgsqlDbType.Uuid);
        batch.BatchCommands.Add(command);
    }

    private static void AddPlanInitial(NpgsqlBatch batch, BrewPlanRow row) =>
        AddInsert(
            batch,
            "brew_plan",
            ("id", row.Id, NpgsqlDbType.Uuid),
            ("user_id", row.UserId, NpgsqlDbType.Uuid),
            ("source_recipe_version_id", row.SourceRecipeVersionId, NpgsqlDbType.Uuid),
            ("source_recipe_name", row.SourceRecipeName, NpgsqlDbType.Text),
            ("name", row.Name, NpgsqlDbType.Text),
            ("status", row.Status, NpgsqlDbType.Varchar),
            ("schedule_precision", row.SchedulePrecision, NpgsqlDbType.Varchar),
            ("frozen_at", null, NpgsqlDbType.TimestampTz),
            ("current_calculation_id", null, NpgsqlDbType.Uuid),
            ("created_at", row.CreatedAt, NpgsqlDbType.TimestampTz),
            ("updated_at", row.UpdatedAt, NpgsqlDbType.TimestampTz),
            ("concurrency_version", row.ConcurrencyVersion, NpgsqlDbType.Bigint),
            ("archived_at", row.ArchivedAt, NpgsqlDbType.TimestampTz),
            ("current_revision_id", row.CurrentRevisionId, NpgsqlDbType.Uuid),
            ("frozen_revision_id", null, NpgsqlDbType.Uuid)
        );

    private static void AddPlanRevision(NpgsqlBatch batch, BrewPlanRevisionRow row) =>
        AddInsert(
            batch,
            "brew_plan_revision",
            ("id", row.Id, NpgsqlDbType.Uuid),
            ("user_id", row.UserId, NpgsqlDbType.Uuid),
            ("brew_plan_id", row.BrewPlanId, NpgsqlDbType.Uuid),
            ("source_recipe_version_id", row.SourceRecipeVersionId, NpgsqlDbType.Uuid),
            ("revision_number", row.RevisionNumber, NpgsqlDbType.Integer),
            ("name_snapshot", row.NameSnapshot, NpgsqlDbType.Text),
            ("operation_id", row.OperationId, NpgsqlDbType.Uuid),
            ("created_at", row.CreatedAt, NpgsqlDbType.TimestampTz)
        );

    private static void AddPlanFreezeRestore(NpgsqlBatch batch, BrewPlanRow row)
    {
        var command = new NpgsqlBatchCommand(
            "UPDATE brew.brew_plan SET frozen_at = @frozen_at, frozen_revision_id = @frozen_revision_id WHERE id = @id AND user_id = @user_id AND current_revision_id = @frozen_revision_id"
        );
        AddParameter(command, "frozen_at", row.FrozenAt, NpgsqlDbType.TimestampTz);
        AddParameter(command, "frozen_revision_id", row.FrozenRevisionId, NpgsqlDbType.Uuid);
        AddParameter(command, "id", row.Id, NpgsqlDbType.Uuid);
        AddParameter(command, "user_id", row.UserId, NpgsqlDbType.Uuid);
        batch.BatchCommands.Add(command);
    }

    private static void AddPlanStep(NpgsqlBatch batch, BrewPlanStepRow row) =>
        AddInsert(
            batch,
            "brew_plan_step",
            ("id", row.Id, NpgsqlDbType.Uuid),
            ("user_id", row.UserId, NpgsqlDbType.Uuid),
            ("brew_plan_id", row.BrewPlanId, NpgsqlDbType.Uuid),
            ("source_recipe_version_id", row.SourceRecipeVersionId, NpgsqlDbType.Uuid),
            ("kind", row.Kind, NpgsqlDbType.Varchar),
            ("position", row.Position, NpgsqlDbType.Integer),
            ("name", row.Name, NpgsqlDbType.Text),
            ("duration_seconds", row.DurationSeconds, NpgsqlDbType.Integer),
            ("created_at", row.CreatedAt, NpgsqlDbType.TimestampTz),
            ("plan_revision_id", row.PlanRevisionId, NpgsqlDbType.Uuid)
        );

    private static void AddSessionInitial(NpgsqlBatch batch, BrewSessionRow row) =>
        AddInsert(
            batch,
            "brew_session",
            ("id", row.Id, NpgsqlDbType.Uuid),
            ("user_id", row.UserId, NpgsqlDbType.Uuid),
            ("brew_plan_id", row.BrewPlanId, NpgsqlDbType.Uuid),
            ("name", row.Name, NpgsqlDbType.Text),
            ("status", row.Status, NpgsqlDbType.Varchar),
            ("started_at", row.StartedAt, NpgsqlDbType.TimestampTz),
            ("completed_at", row.CompletedAt, NpgsqlDbType.TimestampTz),
            ("cancelled_at", row.CancelledAt, NpgsqlDbType.TimestampTz),
            ("reminders_enabled", row.RemindersEnabled, NpgsqlDbType.Boolean),
            ("current_calculation_id", null, NpgsqlDbType.Uuid),
            ("boil_step_id", null, NpgsqlDbType.Uuid),
            ("created_at", row.CreatedAt, NpgsqlDbType.TimestampTz),
            ("updated_at", row.UpdatedAt, NpgsqlDbType.TimestampTz),
            ("concurrency_version", row.ConcurrencyVersion, NpgsqlDbType.Bigint),
            ("archived_at", row.ArchivedAt, NpgsqlDbType.TimestampTz),
            ("plan_revision_id", row.PlanRevisionId, NpgsqlDbType.Uuid)
        );

    private static void AddSessionStep(NpgsqlBatch batch, BrewSessionStepRow row) =>
        AddInsert(
            batch,
            "brew_session_step",
            ("id", row.Id, NpgsqlDbType.Uuid),
            ("user_id", row.UserId, NpgsqlDbType.Uuid),
            ("brew_session_id", row.BrewSessionId, NpgsqlDbType.Uuid),
            ("brew_plan_id", row.BrewPlanId, NpgsqlDbType.Uuid),
            ("plan_step_id", row.PlanStepId, NpgsqlDbType.Uuid),
            ("kind", row.Kind, NpgsqlDbType.Varchar),
            ("name_snapshot", row.NameSnapshot, NpgsqlDbType.Text),
            ("position", row.Position, NpgsqlDbType.Integer),
            ("status", row.Status, NpgsqlDbType.Varchar),
            ("estimated_start_at", row.EstimatedStartAt, NpgsqlDbType.TimestampTz),
            ("estimated_end_at", row.EstimatedEndAt, NpgsqlDbType.TimestampTz),
            ("actual_start_at", row.ActualStartAt, NpgsqlDbType.TimestampTz),
            ("actual_end_at", row.ActualEndAt, NpgsqlDbType.TimestampTz),
            ("created_at", row.CreatedAt, NpgsqlDbType.TimestampTz),
            ("updated_at", row.UpdatedAt, NpgsqlDbType.TimestampTz),
            ("concurrency_version", row.ConcurrencyVersion, NpgsqlDbType.Bigint),
            ("plan_revision_id", row.PlanRevisionId, NpgsqlDbType.Uuid)
        );

    private static void AddSessionBoilStepRestore(NpgsqlBatch batch, BrewSessionRow row)
    {
        var command = new NpgsqlBatchCommand(
            "UPDATE brew.brew_session SET boil_step_id = @boil_step_id WHERE id = @id AND user_id = @user_id AND boil_step_id IS NULL"
        );
        AddParameter(command, "boil_step_id", row.BoilStepId, NpgsqlDbType.Uuid);
        AddParameter(command, "id", row.Id, NpgsqlDbType.Uuid);
        AddParameter(command, "user_id", row.UserId, NpgsqlDbType.Uuid);
        batch.BatchCommands.Add(command);
    }

    private static void AddUsageInitial(NpgsqlBatch batch, BrewIngredientUsageRow row) =>
        AddInsert(
            batch,
            "brew_ingredient_usage",
            ("id", row.Id, NpgsqlDbType.Uuid),
            ("user_id", row.UserId, NpgsqlDbType.Uuid),
            ("brew_session_id", row.BrewSessionId, NpgsqlDbType.Uuid),
            ("brew_plan_id", row.BrewPlanId, NpgsqlDbType.Uuid),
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
            ("form", row.Form, NpgsqlDbType.Text),
            ("alpha_acid_percent", row.AlphaAcidPercent, NpgsqlDbType.Numeric),
            ("occurred_at", row.OccurredAt, NpgsqlDbType.TimestampTz),
            ("is_void", row.IsVoid, NpgsqlDbType.Boolean),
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

    private static void AddMeasurementInitial(NpgsqlBatch batch, BrewMeasurementRow row) =>
        AddInsert(
            batch,
            "brew_measurement",
            ("id", row.Id, NpgsqlDbType.Uuid),
            ("user_id", row.UserId, NpgsqlDbType.Uuid),
            ("brew_session_id", row.BrewSessionId, NpgsqlDbType.Uuid),
            ("kind", row.Kind, NpgsqlDbType.Varchar),
            ("current_revision_id", null, NpgsqlDbType.Uuid),
            ("created_at", row.CreatedAt, NpgsqlDbType.TimestampTz),
            ("updated_at", row.UpdatedAt, NpgsqlDbType.TimestampTz),
            ("concurrency_version", row.ConcurrencyVersion, NpgsqlDbType.Bigint)
        );

    internal static void AddMeasurementRevision(NpgsqlBatch batch, MeasurementRevisionRow row) =>
        AddInsert(
            batch,
            "measurement_revision",
            ("id", row.Id, NpgsqlDbType.Uuid),
            ("user_id", row.UserId, NpgsqlDbType.Uuid),
            ("measurement_id", row.MeasurementId, NpgsqlDbType.Uuid),
            ("brew_session_id", row.BrewSessionId, NpgsqlDbType.Uuid),
            ("revision_number", row.RevisionNumber, NpgsqlDbType.Integer),
            ("operation_id", row.OperationId, NpgsqlDbType.Uuid),
            ("raw_value", row.RawValue, NpgsqlDbType.Numeric),
            ("raw_unit", row.RawUnit, NpgsqlDbType.Text),
            ("stage", row.Stage, NpgsqlDbType.Varchar),
            ("method", row.Method, NpgsqlDbType.Varchar),
            ("temperature_c", row.TemperatureC, NpgsqlDbType.Numeric),
            ("calibration_temperature_c", row.CalibrationTemperatureC, NpgsqlDbType.Numeric),
            ("observed_on", row.ObservedOn, NpgsqlDbType.Date),
            ("observed_at", row.ObservedAt, NpgsqlDbType.TimestampTz),
            ("observed_time_zone", row.ObservedTimeZone, NpgsqlDbType.Text),
            ("time_precision", row.TimePrecision, NpgsqlDbType.Varchar),
            ("fermentation_context", row.FermentationContext, NpgsqlDbType.Varchar),
            ("is_void", row.IsVoid, NpgsqlDbType.Boolean),
            ("created_at", row.CreatedAt, NpgsqlDbType.TimestampTz)
        );

    private static void AddMeasurementCurrentRevisionRestore(
        NpgsqlBatch batch,
        BrewMeasurementRow row
    )
    {
        var command = new NpgsqlBatchCommand(
            "UPDATE brew.brew_measurement SET current_revision_id = @current_revision_id WHERE id = @id AND user_id = @user_id AND brew_session_id = @brew_session_id AND current_revision_id IS NULL"
        );
        AddParameter(command, "current_revision_id", row.CurrentRevisionId, NpgsqlDbType.Uuid);
        AddParameter(command, "id", row.Id, NpgsqlDbType.Uuid);
        AddParameter(command, "user_id", row.UserId, NpgsqlDbType.Uuid);
        AddParameter(command, "brew_session_id", row.BrewSessionId, NpgsqlDbType.Uuid);
        batch.BatchCommands.Add(command);
    }

    private static void AddMeasurementCorrection(NpgsqlBatch batch, MeasurementCorrectionRow row) =>
        AddInsert(
            batch,
            "measurement_correction",
            ("id", row.Id, NpgsqlDbType.Uuid),
            ("user_id", row.UserId, NpgsqlDbType.Uuid),
            ("measurement_revision_id", row.MeasurementRevisionId, NpgsqlDbType.Uuid),
            ("brew_session_id", row.BrewSessionId, NpgsqlDbType.Uuid),
            ("formula_key", row.FormulaKey, NpgsqlDbType.Text),
            ("formula_version", row.FormulaVersion, NpgsqlDbType.Text),
            ("corrected_value", row.CorrectedValue, NpgsqlDbType.Numeric),
            ("corrected_unit", row.CorrectedUnit, NpgsqlDbType.Text),
            ("state", row.State, NpgsqlDbType.Varchar),
            ("unavailable_reason", row.UnavailableReason, NpgsqlDbType.Text),
            ("created_at", row.CreatedAt, NpgsqlDbType.TimestampTz)
        );

    private static void AddMeasurementSelection(
        NpgsqlBatch batch,
        BrewMeasurementSelectionRow row
    ) =>
        AddInsert(
            batch,
            "brew_measurement_selection",
            ("id", row.Id, NpgsqlDbType.Uuid),
            ("user_id", row.UserId, NpgsqlDbType.Uuid),
            ("brew_session_id", row.BrewSessionId, NpgsqlDbType.Uuid),
            ("role", row.Role, NpgsqlDbType.Varchar),
            ("measurement_id", row.MeasurementId, NpgsqlDbType.Uuid),
            ("operation_id", row.OperationId, NpgsqlDbType.Uuid),
            ("created_at", row.CreatedAt, NpgsqlDbType.TimestampTz),
            ("updated_at", row.UpdatedAt, NpgsqlDbType.TimestampTz),
            ("concurrency_version", row.ConcurrencyVersion, NpgsqlDbType.Bigint)
        );

    private static void AddCalculation(NpgsqlBatch batch, BrewCalculationRow row) =>
        AddInsert(
            batch,
            "brew_calculation",
            ("id", row.Id, NpgsqlDbType.Uuid),
            ("user_id", row.UserId, NpgsqlDbType.Uuid),
            ("brew_plan_id", row.BrewPlanId, NpgsqlDbType.Uuid),
            ("brew_session_id", row.BrewSessionId, NpgsqlDbType.Uuid),
            ("scope", row.Scope, NpgsqlDbType.Varchar),
            ("plan_version", row.PlanVersion, NpgsqlDbType.Bigint),
            ("session_version", row.SessionVersion, NpgsqlDbType.Bigint),
            ("calculation_policy_id", row.CalculationPolicyId, NpgsqlDbType.Uuid),
            ("engine_version", row.EngineVersion, NpgsqlDbType.Text),
            ("ibu_method", row.IbuMethod, NpgsqlDbType.Text),
            ("ibu_formula_version", row.IbuFormulaVersion, NpgsqlDbType.Text),
            ("abv_method", row.AbvMethod, NpgsqlDbType.Text),
            ("abv_formula_version", row.AbvFormulaVersion, NpgsqlDbType.Text),
            ("effective_efficiency_percent", row.EffectiveEfficiencyPercent, NpgsqlDbType.Numeric),
            ("effective_efficiency_basis", row.EffectiveEfficiencyBasis, NpgsqlDbType.Varchar),
            ("efficiency_source", row.EfficiencySource, NpgsqlDbType.Varchar),
            ("pre_boil_ml", row.PreBoilMl, NpgsqlDbType.Numeric),
            ("post_boil_ml", row.PostBoilMl, NpgsqlDbType.Numeric),
            ("into_fermenter_ml", row.IntoFermenterMl, NpgsqlDbType.Numeric),
            ("packaged_ml", row.PackagedMl, NpgsqlDbType.Numeric),
            ("predicted_into_fermenter_ml", row.PredictedIntoFermenterMl, NpgsqlDbType.Numeric),
            ("ibu", row.Ibu, NpgsqlDbType.Numeric),
            ("color_ebc", row.ColorEbc, NpgsqlDbType.Numeric),
            ("og_brix", row.OgBrix, NpgsqlDbType.Numeric),
            ("fg_brix", row.FgBrix, NpgsqlDbType.Numeric),
            ("abv_percent", row.AbvPercent, NpgsqlDbType.Numeric),
            ("missing_input_codes", row.MissingInputCodes, NpgsqlDbType.Array | NpgsqlDbType.Text),
            ("created_at", row.CreatedAt, NpgsqlDbType.TimestampTz),
            ("plan_revision_id", row.PlanRevisionId, NpgsqlDbType.Uuid),
            ("boil_step_id", row.BoilStepId, NpgsqlDbType.Uuid),
            ("boil_step_version", row.BoilStepVersion, NpgsqlDbType.Bigint),
            ("boil_step_status", row.BoilStepStatus, NpgsqlDbType.Varchar),
            ("boil_started_at", row.BoilStartedAt, NpgsqlDbType.TimestampTz),
            ("boil_ended_at", row.BoilEndedAt, NpgsqlDbType.TimestampTz)
        );

    private static void AddCalculationMeasurementInput(
        NpgsqlBatch batch,
        CalculationMeasurementInputRow row
    ) =>
        AddInsert(
            batch,
            "calculation_measurement_input",
            ("id", row.Id, NpgsqlDbType.Uuid),
            ("user_id", row.UserId, NpgsqlDbType.Uuid),
            ("calculation_id", row.CalculationId, NpgsqlDbType.Uuid),
            ("brew_session_id", row.BrewSessionId, NpgsqlDbType.Uuid),
            ("measurement_revision_id", row.MeasurementRevisionId, NpgsqlDbType.Uuid),
            ("correction_id", row.CorrectionId, NpgsqlDbType.Uuid),
            ("created_at", row.CreatedAt, NpgsqlDbType.TimestampTz),
            ("role", row.Role, NpgsqlDbType.Varchar)
        );

    private static void AddCalculationUsageInput(NpgsqlBatch batch, CalculationUsageInputRow row) =>
        AddInsert(
            batch,
            "calculation_usage_input",
            ("id", row.Id, NpgsqlDbType.Uuid),
            ("user_id", row.UserId, NpgsqlDbType.Uuid),
            ("calculation_id", row.CalculationId, NpgsqlDbType.Uuid),
            ("brew_session_id", row.BrewSessionId, NpgsqlDbType.Uuid),
            ("usage_revision_id", row.UsageRevisionId, NpgsqlDbType.Uuid),
            ("created_at", row.CreatedAt, NpgsqlDbType.TimestampTz),
            ("canonical_at_calculation_id", row.CanonicalAtCalculationId, NpgsqlDbType.Uuid),
            ("ingredient_reference_id", row.IngredientReferenceId, NpgsqlDbType.Uuid),
            (
                "effective_extract_as_is_percent",
                row.EffectiveExtractAsIsPercent,
                NpgsqlDbType.Numeric
            ),
            (
                "effective_extract_as_is_percent_source",
                row.EffectiveExtractAsIsPercentSource,
                NpgsqlDbType.Varchar
            ),
            ("effective_alpha_acid_percent", row.EffectiveAlphaAcidPercent, NpgsqlDbType.Numeric),
            (
                "effective_alpha_acid_percent_source",
                row.EffectiveAlphaAcidPercentSource,
                NpgsqlDbType.Varchar
            ),
            ("effective_color_ebc", row.EffectiveColorEbc, NpgsqlDbType.Numeric),
            ("effective_color_ebc_source", row.EffectiveColorEbcSource, NpgsqlDbType.Varchar)
        );

    private static void AddSessionCurrentCalculationRestore(NpgsqlBatch batch, BrewSessionRow row)
    {
        var command = new NpgsqlBatchCommand(
            "UPDATE brew.brew_session SET current_calculation_id = @current_calculation_id WHERE id = @id AND user_id = @user_id AND current_calculation_id IS NULL"
        );
        AddParameter(
            command,
            "current_calculation_id",
            row.CurrentCalculationId,
            NpgsqlDbType.Uuid
        );
        AddParameter(command, "id", row.Id, NpgsqlDbType.Uuid);
        AddParameter(command, "user_id", row.UserId, NpgsqlDbType.Uuid);
        batch.BatchCommands.Add(command);
    }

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
