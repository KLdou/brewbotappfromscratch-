using BrewBotApp.TestSupport.Fixtures.Reads;
using Npgsql;
using NpgsqlTypes;

namespace BrewBotApp.TestSupport.Postgres.Reads;

public sealed class BrewPlanFixtureBatchFactory : IBrewPlanFixtureBatchFactory
{
    public NpgsqlBatch CreateBatch()
    {
        var batch = new NpgsqlBatch();
        foreach (var plan in BrewPlanReadFixtureData.CreateBrewPlans())
        {
            AddPlan(batch, plan);
        }

        foreach (var revision in BrewPlanReadFixtureData.CreateBrewPlanRevisions())
        {
            AddRevision(batch, revision);
        }

        foreach (
            var plan in BrewPlanReadFixtureData
                .CreateBrewPlans()
                .Where(plan => plan.FrozenRevisionId.HasValue)
        )
        {
            AddFreezeRestoration(batch, plan);
        }

        foreach (var ingredient in BrewPlanReadFixtureData.CreateBrewPlanIngredients())
        {
            AddIngredient(batch, ingredient);
        }

        foreach (var step in BrewPlanReadFixtureData.CreateBrewPlanSteps())
        {
            AddStep(batch, step);
        }

        foreach (var session in BrewPlanReadFixtureData.CreateBrewSessions())
        {
            AddSession(batch, session);
        }

        return batch;
    }

    private static void AddPlan(
        NpgsqlBatch batch,
        BrewBotApp.Infrastructure.Persistence.Models.RecipesPlans.BrewPlanRow plan
    )
    {
        AddInsert(
            batch,
            "brew_plan",
            ("id", plan.Id, NpgsqlDbType.Uuid),
            ("user_id", plan.UserId, NpgsqlDbType.Uuid),
            ("source_recipe_version_id", plan.SourceRecipeVersionId, NpgsqlDbType.Uuid),
            ("source_recipe_name", plan.SourceRecipeName, NpgsqlDbType.Text),
            ("name", plan.Name, NpgsqlDbType.Text),
            ("status", plan.Status, NpgsqlDbType.Text),
            ("scheduled_on", plan.ScheduledOn, NpgsqlDbType.Date),
            ("scheduled_at", plan.ScheduledAt, NpgsqlDbType.TimestampTz),
            ("schedule_time_zone", plan.ScheduleTimeZone, NpgsqlDbType.Text),
            ("schedule_precision", plan.SchedulePrecision, NpgsqlDbType.Text),
            ("frozen_at", null, NpgsqlDbType.TimestampTz),
            ("current_calculation_id", plan.CurrentCalculationId, NpgsqlDbType.Uuid),
            ("notes", plan.Notes, NpgsqlDbType.Text),
            ("created_at", plan.CreatedAt, NpgsqlDbType.TimestampTz),
            ("updated_at", plan.UpdatedAt, NpgsqlDbType.TimestampTz),
            ("concurrency_version", plan.ConcurrencyVersion, NpgsqlDbType.Bigint),
            ("archived_at", plan.ArchivedAt, NpgsqlDbType.TimestampTz),
            ("current_revision_id", plan.CurrentRevisionId, NpgsqlDbType.Uuid),
            ("frozen_revision_id", null, NpgsqlDbType.Uuid)
        );
    }

    private static void AddRevision(
        NpgsqlBatch batch,
        BrewBotApp.Infrastructure.Persistence.Models.RecipesPlans.BrewPlanRevisionRow revision
    )
    {
        AddInsert(
            batch,
            "brew_plan_revision",
            ("id", revision.Id, NpgsqlDbType.Uuid),
            ("user_id", revision.UserId, NpgsqlDbType.Uuid),
            ("brew_plan_id", revision.BrewPlanId, NpgsqlDbType.Uuid),
            ("source_recipe_version_id", revision.SourceRecipeVersionId, NpgsqlDbType.Uuid),
            ("revision_number", revision.RevisionNumber, NpgsqlDbType.Integer),
            ("name_snapshot", revision.NameSnapshot, NpgsqlDbType.Text),
            ("target_volume_ml", revision.TargetVolumeMl, NpgsqlDbType.Numeric),
            ("target_volume_basis", revision.TargetVolumeBasis, NpgsqlDbType.Text),
            ("target_og_brix", revision.TargetOgBrix, NpgsqlDbType.Numeric),
            ("target_fg_brix", revision.TargetFgBrix, NpgsqlDbType.Numeric),
            ("target_abv_percent", revision.TargetAbvPercent, NpgsqlDbType.Numeric),
            ("target_ibu", revision.TargetIbu, NpgsqlDbType.Numeric),
            ("target_color_ebc", revision.TargetColorEbc, NpgsqlDbType.Numeric),
            ("efficiency_percent", revision.EfficiencyPercent, NpgsqlDbType.Numeric),
            ("efficiency_basis", revision.EfficiencyBasis, NpgsqlDbType.Text),
            ("beer_style_id", revision.BeerStyleId, NpgsqlDbType.Uuid),
            ("calculation_policy_id", revision.CalculationPolicyId, NpgsqlDbType.Uuid),
            ("operation_id", revision.OperationId, NpgsqlDbType.Uuid),
            ("created_at", revision.CreatedAt, NpgsqlDbType.TimestampTz)
        );
    }

    private static void AddFreezeRestoration(
        NpgsqlBatch batch,
        BrewBotApp.Infrastructure.Persistence.Models.RecipesPlans.BrewPlanRow plan
    )
    {
        var command = new NpgsqlBatchCommand(
            "UPDATE brew.brew_plan SET frozen_at = @frozen_at, frozen_revision_id = @frozen_revision_id "
                + "WHERE id = @id AND user_id = @user_id AND current_revision_id = @frozen_revision_id"
        );
        AddParameter(command, "frozen_at", plan.FrozenAt, NpgsqlDbType.TimestampTz);
        AddParameter(command, "frozen_revision_id", plan.FrozenRevisionId, NpgsqlDbType.Uuid);
        AddParameter(command, "id", plan.Id, NpgsqlDbType.Uuid);
        AddParameter(command, "user_id", plan.UserId, NpgsqlDbType.Uuid);
        batch.BatchCommands.Add(command);
    }

    private static void AddIngredient(
        NpgsqlBatch batch,
        BrewBotApp.Infrastructure.Persistence.Models.RecipesPlans.BrewPlanIngredientRow ingredient
    )
    {
        AddInsert(
            batch,
            "brew_plan_ingredient",
            ("id", ingredient.Id, NpgsqlDbType.Uuid),
            ("user_id", ingredient.UserId, NpgsqlDbType.Uuid),
            ("brew_plan_id", ingredient.BrewPlanId, NpgsqlDbType.Uuid),
            ("source_recipe_version_id", ingredient.SourceRecipeVersionId, NpgsqlDbType.Uuid),
            ("source_ingredient_id", ingredient.SourceIngredientId, NpgsqlDbType.Uuid),
            ("canonical_ingredient_id", ingredient.CanonicalIngredientId, NpgsqlDbType.Uuid),
            ("unmapped_package_id", ingredient.UnmappedPackageId, NpgsqlDbType.Uuid),
            ("original_name", ingredient.OriginalName, NpgsqlDbType.Text),
            ("amount", ingredient.Amount, NpgsqlDbType.Numeric),
            ("unit", ingredient.Unit, NpgsqlDbType.Text),
            ("ingredient_kind", ingredient.IngredientKind, NpgsqlDbType.Text),
            ("manufacturer_name", ingredient.ManufacturerName, NpgsqlDbType.Text),
            ("country_of_origin", ingredient.CountryOfOrigin, NpgsqlDbType.Text),
            ("form", ingredient.Form, NpgsqlDbType.Text),
            ("crop_year", ingredient.CropYear, NpgsqlDbType.Integer),
            ("alpha_acid_percent", ingredient.AlphaAcidPercent, NpgsqlDbType.Numeric),
            ("color_ebc", ingredient.ColorEbc, NpgsqlDbType.Numeric),
            ("extract_percent", ingredient.ExtractPercent, NpgsqlDbType.Numeric),
            ("extract_basis", ingredient.ExtractBasis, NpgsqlDbType.Text),
            ("moisture_percent", ingredient.MoisturePercent, NpgsqlDbType.Numeric),
            ("concentration_percent", ingredient.ConcentrationPercent, NpgsqlDbType.Numeric),
            ("concentration_basis", ingredient.ConcentrationBasis, NpgsqlDbType.Text),
            ("density_g_per_ml", ingredient.DensityGPerMl, NpgsqlDbType.Numeric),
            ("grain_state", ingredient.GrainState, NpgsqlDbType.Text),
            ("ingredient_reference_id", ingredient.IngredientReferenceId, NpgsqlDbType.Uuid),
            ("property_basis", ingredient.PropertyBasis, NpgsqlDbType.Text),
            ("stock_mode", ingredient.StockMode, NpgsqlDbType.Text),
            ("position", ingredient.Position, NpgsqlDbType.Integer),
            ("stage", ingredient.Stage, NpgsqlDbType.Text),
            ("created_at", ingredient.CreatedAt, NpgsqlDbType.TimestampTz),
            ("plan_revision_id", ingredient.PlanRevisionId, NpgsqlDbType.Uuid)
        );
    }

    private static void AddStep(
        NpgsqlBatch batch,
        BrewBotApp.Infrastructure.Persistence.Models.RecipesPlans.BrewPlanStepRow step
    )
    {
        AddInsert(
            batch,
            "brew_plan_step",
            ("id", step.Id, NpgsqlDbType.Uuid),
            ("user_id", step.UserId, NpgsqlDbType.Uuid),
            ("brew_plan_id", step.BrewPlanId, NpgsqlDbType.Uuid),
            ("source_recipe_version_id", step.SourceRecipeVersionId, NpgsqlDbType.Uuid),
            ("source_step_id", step.SourceStepId, NpgsqlDbType.Uuid),
            ("parent_step_id", step.ParentStepId, NpgsqlDbType.Uuid),
            ("ingredient_id", step.IngredientId, NpgsqlDbType.Uuid),
            ("kind", step.Kind, NpgsqlDbType.Text),
            ("position", step.Position, NpgsqlDbType.Integer),
            ("name", step.Name, NpgsqlDbType.Text),
            ("description", step.Description, NpgsqlDbType.Text),
            ("duration_seconds", step.DurationSeconds, NpgsqlDbType.Integer),
            ("relative_offset_seconds", step.RelativeOffsetSeconds, NpgsqlDbType.Integer),
            ("temperature_min_c", step.TemperatureMinC, NpgsqlDbType.Numeric),
            ("temperature_max_c", step.TemperatureMaxC, NpgsqlDbType.Numeric),
            ("ph_min", step.PhMin, NpgsqlDbType.Numeric),
            ("ph_max", step.PhMax, NpgsqlDbType.Numeric),
            ("expected_measurement", step.ExpectedMeasurement, NpgsqlDbType.Text),
            ("created_at", step.CreatedAt, NpgsqlDbType.TimestampTz),
            ("plan_revision_id", step.PlanRevisionId, NpgsqlDbType.Uuid)
        );
    }

    private static void AddSession(
        NpgsqlBatch batch,
        BrewBotApp.Infrastructure.Persistence.Models.Brewing.BrewSessionRow session
    )
    {
        AddInsert(
            batch,
            "brew_session",
            ("id", session.Id, NpgsqlDbType.Uuid),
            ("user_id", session.UserId, NpgsqlDbType.Uuid),
            ("brew_plan_id", session.BrewPlanId, NpgsqlDbType.Uuid),
            ("name", session.Name, NpgsqlDbType.Text),
            ("status", session.Status, NpgsqlDbType.Text),
            ("started_at", session.StartedAt, NpgsqlDbType.TimestampTz),
            ("completed_at", session.CompletedAt, NpgsqlDbType.TimestampTz),
            ("cancelled_at", session.CancelledAt, NpgsqlDbType.TimestampTz),
            ("reminders_enabled", session.RemindersEnabled, NpgsqlDbType.Boolean),
            ("current_calculation_id", session.CurrentCalculationId, NpgsqlDbType.Uuid),
            ("internal_notes", session.InternalNotes, NpgsqlDbType.Text),
            ("public_notes", session.PublicNotes, NpgsqlDbType.Text),
            ("created_at", session.CreatedAt, NpgsqlDbType.TimestampTz),
            ("updated_at", session.UpdatedAt, NpgsqlDbType.TimestampTz),
            ("concurrency_version", session.ConcurrencyVersion, NpgsqlDbType.Bigint),
            ("archived_at", session.ArchivedAt, NpgsqlDbType.TimestampTz),
            ("plan_revision_id", session.PlanRevisionId, NpgsqlDbType.Uuid)
        );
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
    )
    {
        command.Parameters.Add(
            new NpgsqlParameter
            {
                ParameterName = name,
                NpgsqlDbType = type,
                Value = value ?? DBNull.Value,
            }
        );
    }
}
