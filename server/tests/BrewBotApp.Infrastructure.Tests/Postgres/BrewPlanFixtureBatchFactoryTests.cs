using System.Text.RegularExpressions;
using BrewBotApp.TestSupport.Fixtures.Reads;
using BrewBotApp.TestSupport.Postgres.Reads;
using Npgsql;
using NpgsqlTypes;

namespace BrewBotApp.Infrastructure.Tests.Postgres;

public sealed class BrewPlanFixtureBatchFactoryTests
{
    [Fact]
    public void Each_call_returns_a_fresh_disconnected_batch()
    {
        IBrewPlanFixtureBatchFactory factory = new BrewPlanFixtureBatchFactory();
        using var first = factory.CreateBatch();
        using var second = factory.CreateBatch();
        Assert.NotSame(first, second);
        Assert.Null(first.Connection);
        Assert.Null(first.Transaction);
        Assert.Null(second.Connection);
        Assert.Null(second.Transaction);
        Assert.False(first.EnableErrorBarriers);
    }

    [Fact]
    public void Batch_contains_only_the_43_additional_rows_and_five_freeze_restorations()
    {
        using var batch = new BrewPlanFixtureBatchFactory().CreateBatch();
        Assert.Equal(48, batch.BatchCommands.Count);
        var inserts = batch
            .BatchCommands.Cast<NpgsqlBatchCommand>()
            .Where(c => Normalize(c.CommandText).StartsWith("insert into "))
            .ToArray();
        Assert.Equal(43, inserts.Length);
        Assert.Equal(43, inserts.Select(c => (Guid)c.Parameters["id"].Value!).Distinct().Count());
        Assert.Equal(
            5,
            batch
                .BatchCommands.Cast<NpgsqlBatchCommand>()
                .Count(c => Normalize(c.CommandText).StartsWith("update "))
        );
    }

    [Theory]
    [InlineData("brew_plan", 0)]
    [InlineData("brew_plan_revision", 8)]
    [InlineData("brew_plan_ingredient", 23)]
    [InlineData("brew_plan_step", 33)]
    [InlineData("brew_session", 43)]
    public void Inserts_bind_every_saved_scalar_with_its_exact_type_and_value(
        string table,
        int offset
    )
    {
        using var batch = new BrewPlanFixtureBatchFactory().CreateBatch();
        var (rows, mappings) = Expected(table);
        Assert.True(
            batch.BatchCommands.Count >= offset + rows.Length,
            "Expected fixture INSERT commands are absent."
        );
        for (var index = 0; index < rows.Length; index++)
        {
            var command = batch.BatchCommands[offset + index];
            var match = Regex.Match(
                Normalize(command.CommandText),
                @"^insert into brew\." + table + @"\s*\(([^)]+)\)\s*values\s*\(([^)]+)\)$"
            );
            Assert.True(
                match.Success,
                "Expected one explicit parameterized INSERT: " + command.CommandText
            );
            var columns = Split(match.Groups[1].Value);
            var values = Split(match.Groups[2].Value);
            Assert.Equal(mappings.Select(m => m.Column).Order(), columns.Order());
            Assert.Equal(columns.Select(c => "@" + c), values);
            Assert.Equal(mappings.Length, command.Parameters.Count);
            foreach (var (propertyName, column) in mappings)
            {
                var property = rows[index].GetType().GetProperty(propertyName)!;
                var expected = property.GetValue(rows[index]);
                if (table == "brew_plan" && column is "frozen_at" or "frozen_revision_id")
                {
                    expected = null;
                }
                var parameter = command.Parameters[column];
                Assert.Equal(column, parameter.ParameterName);
                Assert.Equal(ExpectedType(property.PropertyType), parameter.NpgsqlDbType);
                Assert.Equal(expected ?? DBNull.Value, parameter.Value);
            }
        }
    }

    [Fact]
    public void Freeze_links_are_restored_after_revisions_without_advancing_saved_versions_or_timestamps()
    {
        using var batch = new BrewPlanFixtureBatchFactory().CreateBatch();
        var frozen = BrewPlanReadFixtureData
            .CreateBrewPlans()
            .Where(p => p.FrozenRevisionId.HasValue)
            .ToArray();
        Assert.Equal(5, frozen.Length);
        Assert.True(batch.BatchCommands.Count >= 23, "Freeze restoration commands are absent.");
        for (var i = 0; i < frozen.Length; i++)
        {
            var command = batch.BatchCommands[18 + i];
            var sql = Regex.Replace(Normalize(command.CommandText), @"\s*([=,])\s*", "$1");
            Assert.Matches(
                @"^update brew\.brew_plan set frozen_at=@frozen_at,frozen_revision_id=@frozen_revision_id where id=@id and user_id=@user_id and current_revision_id=@frozen_revision_id$",
                sql
            );
            Assert.Equal(4, command.Parameters.Count);
            AssertParameter(command, "id", frozen[i].Id, NpgsqlDbType.Uuid);
            AssertParameter(command, "user_id", frozen[i].UserId, NpgsqlDbType.Uuid);
            AssertParameter(
                command,
                "frozen_revision_id",
                frozen[i].FrozenRevisionId!.Value,
                NpgsqlDbType.Uuid
            );
            AssertParameter(
                command,
                "frozen_at",
                frozen[i].FrozenAt!.Value,
                NpgsqlDbType.TimestampTz
            );
            Assert.Equal(frozen[i].CurrentRevisionId, frozen[i].FrozenRevisionId);
        }
    }

    [Fact]
    public void Steps_follow_their_parent_and_sessions_follow_their_frozen_plan()
    {
        using var batch = new BrewPlanFixtureBatchFactory().CreateBatch();
        Assert.Equal(48, batch.BatchCommands.Count);
        var parentsSeen = new HashSet<Guid>();
        foreach (var command in batch.BatchCommands.Cast<NpgsqlBatchCommand>().Skip(33).Take(10))
        {
            if (command.Parameters["parent_step_id"].Value is Guid parent)
            {
                Assert.Contains(parent, parentsSeen);
            }
            Assert.True(parentsSeen.Add((Guid)command.Parameters["id"].Value!));
        }
        var restored = batch
            .BatchCommands.Cast<NpgsqlBatchCommand>()
            .Skip(18)
            .Take(5)
            .ToDictionary(
                c => ((Guid)c.Parameters["id"].Value!, (Guid)c.Parameters["user_id"].Value!),
                c => (Guid)c.Parameters["frozen_revision_id"].Value!
            );
        foreach (var command in batch.BatchCommands.Cast<NpgsqlBatchCommand>().Skip(43))
        {
            var key = (
                (Guid)command.Parameters["brew_plan_id"].Value!,
                (Guid)command.Parameters["user_id"].Value!
            );
            Assert.Equal(restored[key], command.Parameters["plan_revision_id"].Value);
        }
    }

    [Fact]
    public void Mutating_a_returned_batch_does_not_contaminate_a_later_call()
    {
        var factory = new BrewPlanFixtureBatchFactory();
        using var first = factory.CreateBatch();
        Assert.Equal(48, first.BatchCommands.Count);
        first.BatchCommands[0].Parameters["name"].Value = "tampered";
        first.BatchCommands.Clear();
        using var second = factory.CreateBatch();
        Assert.Equal(48, second.BatchCommands.Count);
        Assert.Equal(
            BrewPlanReadFixtureData.CreateBrewPlans()[0].Name,
            second.BatchCommands[0].Parameters["name"].Value
        );
    }

    private static void AssertParameter(
        NpgsqlBatchCommand command,
        string name,
        object expected,
        NpgsqlDbType type
    )
    {
        Assert.Equal(expected, command.Parameters[name].Value);
        Assert.Equal(type, command.Parameters[name].NpgsqlDbType);
    }

    private static string Normalize(string sql) =>
        Regex.Replace(sql.Trim().TrimEnd(';').Replace("\"", "").ToLowerInvariant(), @"\s+", " ");

    private static string[] Split(string value) => value.Split(',').Select(s => s.Trim()).ToArray();

    private static NpgsqlDbType ExpectedType(Type type)
    {
        type = Nullable.GetUnderlyingType(type) ?? type;
        if (type == typeof(Guid))
        {
            return NpgsqlDbType.Uuid;
        }
        if (type == typeof(string))
        {
            return NpgsqlDbType.Text;
        }
        if (type == typeof(decimal))
        {
            return NpgsqlDbType.Numeric;
        }
        if (type == typeof(DateOnly))
        {
            return NpgsqlDbType.Date;
        }
        if (type == typeof(DateTimeOffset))
        {
            return NpgsqlDbType.TimestampTz;
        }
        if (type == typeof(long))
        {
            return NpgsqlDbType.Bigint;
        }
        if (type == typeof(int))
        {
            return NpgsqlDbType.Integer;
        }
        if (type == typeof(bool))
        {
            return NpgsqlDbType.Boolean;
        }
        throw new InvalidOperationException("Unexpected scalar type " + type);
    }

    // Independent transcription of the reviewed physical scalar contract; not read from the factory.
    private static (object[] Rows, (string Property, string Column)[] Mappings) Expected(
        string table
    )
    {
        var common = "Id:id UserId:user_id";
        var (rows, mapping) = table switch
        {
            "brew_plan" => (
                BrewPlanReadFixtureData.CreateBrewPlans().Cast<object>().ToArray(),
                common
                    + " SourceRecipeVersionId:source_recipe_version_id SourceRecipeName:source_recipe_name Name:name Status:status ScheduledOn:scheduled_on ScheduledAt:scheduled_at ScheduleTimeZone:schedule_time_zone SchedulePrecision:schedule_precision FrozenAt:frozen_at CurrentCalculationId:current_calculation_id Notes:notes CreatedAt:created_at UpdatedAt:updated_at ConcurrencyVersion:concurrency_version ArchivedAt:archived_at CurrentRevisionId:current_revision_id FrozenRevisionId:frozen_revision_id"
            ),
            "brew_plan_revision" => (
                BrewPlanReadFixtureData.CreateBrewPlanRevisions().Cast<object>().ToArray(),
                common
                    + " BrewPlanId:brew_plan_id SourceRecipeVersionId:source_recipe_version_id RevisionNumber:revision_number NameSnapshot:name_snapshot TargetVolumeMl:target_volume_ml TargetVolumeBasis:target_volume_basis TargetOgBrix:target_og_brix TargetFgBrix:target_fg_brix TargetAbvPercent:target_abv_percent TargetIbu:target_ibu TargetColorEbc:target_color_ebc EfficiencyPercent:efficiency_percent EfficiencyBasis:efficiency_basis BeerStyleId:beer_style_id CalculationPolicyId:calculation_policy_id OperationId:operation_id CreatedAt:created_at"
            ),
            "brew_plan_ingredient" => (
                BrewPlanReadFixtureData.CreateBrewPlanIngredients().Cast<object>().ToArray(),
                common
                    + " BrewPlanId:brew_plan_id SourceRecipeVersionId:source_recipe_version_id SourceIngredientId:source_ingredient_id CanonicalIngredientId:canonical_ingredient_id UnmappedPackageId:unmapped_package_id OriginalName:original_name Amount:amount Unit:unit IngredientKind:ingredient_kind ManufacturerName:manufacturer_name CountryOfOrigin:country_of_origin Form:form CropYear:crop_year AlphaAcidPercent:alpha_acid_percent ColorEbc:color_ebc ExtractPercent:extract_percent ExtractBasis:extract_basis MoisturePercent:moisture_percent ConcentrationPercent:concentration_percent ConcentrationBasis:concentration_basis DensityGPerMl:density_g_per_ml GrainState:grain_state IngredientReferenceId:ingredient_reference_id PropertyBasis:property_basis StockMode:stock_mode Position:position Stage:stage CreatedAt:created_at PlanRevisionId:plan_revision_id"
            ),
            "brew_plan_step" => (
                BrewPlanReadFixtureData.CreateBrewPlanSteps().Cast<object>().ToArray(),
                common
                    + " BrewPlanId:brew_plan_id SourceRecipeVersionId:source_recipe_version_id SourceStepId:source_step_id ParentStepId:parent_step_id IngredientId:ingredient_id Kind:kind Position:position Name:name Description:description DurationSeconds:duration_seconds RelativeOffsetSeconds:relative_offset_seconds TemperatureMinC:temperature_min_c TemperatureMaxC:temperature_max_c PhMin:ph_min PhMax:ph_max ExpectedMeasurement:expected_measurement CreatedAt:created_at PlanRevisionId:plan_revision_id"
            ),
            "brew_session" => (
                BrewPlanReadFixtureData.CreateBrewSessions().Cast<object>().ToArray(),
                common
                    + " BrewPlanId:brew_plan_id Name:name Status:status StartedAt:started_at CompletedAt:completed_at CancelledAt:cancelled_at RemindersEnabled:reminders_enabled CurrentCalculationId:current_calculation_id InternalNotes:internal_notes PublicNotes:public_notes CreatedAt:created_at UpdatedAt:updated_at ConcurrencyVersion:concurrency_version ArchivedAt:archived_at PlanRevisionId:plan_revision_id"
            ),
            _ => throw new ArgumentOutOfRangeException(nameof(table)),
        };
        return (
            rows,
            mapping
                .Split(' ')
                .Select(pair => pair.Split(':'))
                .Select(pair => (pair[0], pair[1]))
                .ToArray()
        );
    }
}
