using System.Text.RegularExpressions;
using BrewBotApp.TestSupport.Fixtures.Reads;
using BrewBotApp.TestSupport.Postgres.Reads;
using Npgsql;
using NpgsqlTypes;

namespace BrewBotApp.Infrastructure.Tests.Postgres;

public sealed class BrewSessionDetailFixtureBatchTests
{
    private static readonly (string Table, int Count, string Columns)[] insertGroups =
    [
        (
            "domain_operation",
            6,
            "id=Uuid user_id=Uuid kind=Text idempotency_key=Text request_hash=Char status=Varchar "
                + "source_message_id=Uuid target_plan_id=Uuid target_session_id=Uuid candidate_recipe_version_id=Uuid "
                + "candidate_measurement_revision_id=Uuid candidate_usage_revision_id=Uuid expires_at=TimestampTz "
                + "committed_at=TimestampTz confirmed_preview_hash=Char confirmed_at=TimestampTz "
                + "confirmation_source_message_id=Uuid confirmation_callback_digest=Bytea error_code=Text "
                + "created_at=TimestampTz updated_at=TimestampTz concurrency_version=Bigint"
        ),
        (
            "brew_session_step",
            3,
            "id=Uuid user_id=Uuid brew_session_id=Uuid brew_plan_id=Uuid plan_step_id=Uuid parent_step_id=Uuid "
                + "kind=Varchar name_snapshot=Text position=Integer status=Varchar estimated_start_at=TimestampTz "
                + "estimated_end_at=TimestampTz actual_start_at=TimestampTz actual_end_at=TimestampTz "
                + "confirmed_at=TimestampTz notes=Text created_at=TimestampTz updated_at=TimestampTz concurrency_version=Bigint plan_revision_id=Uuid"
        ),
        (
            "brew_ingredient_usage",
            5,
            "id=Uuid user_id=Uuid brew_session_id=Uuid brew_plan_id=Uuid plan_ingredient_id=Uuid inventory_item_id=Uuid "
                + "canonical_ingredient_id=Uuid stock_mode=Varchar current_revision_id=Uuid created_at=TimestampTz "
                + "updated_at=TimestampTz concurrency_version=Bigint plan_revision_id=Uuid"
        ),
        (
            "brew_usage_revision",
            6,
            "id=Uuid user_id=Uuid usage_id=Uuid brew_session_id=Uuid revision_number=Integer operation_id=Uuid "
                + "original_name=Text canonical_at_use_id=Uuid amount=Numeric unit=Varchar ingredient_kind=Varchar "
                + "manufacturer_name=Text country_of_origin=Text form=Text crop_year=Integer alpha_acid_percent=Numeric "
                + "color_ebc=Numeric extract_percent=Numeric extract_basis=Varchar moisture_percent=Numeric "
                + "concentration_percent=Numeric concentration_basis=Varchar density_g_per_ml=Numeric grain_state=Varchar "
                + "valuation_id=Uuid occurred_at=TimestampTz is_void=Boolean notes=Text created_at=TimestampTz"
        ),
    ];

    [Fact]
    public void A_batch_is_disconnected_without_error_barriers()
    {
        IBrewSessionDetailFixtureBatchFactory factory = new BrewSessionDetailFixtureBatchFactory();
        using var batch = factory.CreateBatch();

        Assert.Null(batch.Connection);
        Assert.Null(batch.Transaction);
        Assert.False(batch.EnableErrorBarriers);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void Inserts_have_exact_field_order_values_and_types(int groupIndex)
    {
        using var batch = new BrewSessionDetailFixtureBatchFactory().CreateBatch();
        Assert.Equal(24, batch.BatchCommands.Count);
        var group = insertGroups[groupIndex];
        var rows = groupIndex switch
        {
            0 => BrewSessionDetailFixtureData.CreateOperations().Cast<object>().ToArray(),
            1 => BrewSessionDetailFixtureData.CreateSteps().Cast<object>().ToArray(),
            2 => BrewSessionDetailFixtureData.CreateUsages().Cast<object>().ToArray(),
            3 => BrewSessionDetailFixtureData.CreateRevisions().Cast<object>().ToArray(),
            _ => throw new ArgumentOutOfRangeException(nameof(groupIndex)),
        };
        var start = insertGroups.Take(groupIndex).Sum(x => x.Count);
        var fields = group.Columns.Split(' ').Select(word => word.Split('=')).ToArray();
        var expectedColumns = fields.Select(field => field[0]).ToArray();

        Assert.Equal(group.Count, rows.Length);
        for (var index = 0; index < group.Count; index++)
        {
            var command = batch.BatchCommands[start + index];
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
                    groupIndex == 2 && field == "current_revision_id"
                        ? DBNull.Value
                        : GetValue(rows[index], field) ?? DBNull.Value;
                AssertParameter(command.Parameters[column], field, expectedType, expectedValue);
            }
        }
    }

    [Fact]
    public void Updates_only_assign_the_four_exact_owned_pointers_after_revisions_exist()
    {
        using var batch = new BrewSessionDetailFixtureBatchFactory().CreateBatch();
        Assert.Equal(24, batch.BatchCommands.Count);
        var updates = batch.BatchCommands.Cast<NpgsqlBatchCommand>().Skip(20).ToArray();
        var usages = BrewSessionDetailFixtureData.CreateUsages();
        int[] selected = [2, 3, 5, 6];
        const string expectedSql =
            "UPDATE brew.brew_ingredient_usage SET current_revision_id = @current_revision_id "
            + "WHERE id = @id AND user_id = @user_id AND brew_session_id = @brew_session_id AND brew_plan_id = @brew_plan_id "
            + "AND plan_revision_id = @plan_revision_id AND current_revision_id IS NULL";

        for (var index = 0; index < selected.Length; index++)
        {
            var usage = usages[index];
            var command = updates[index];
            Assert.False(command.AppendErrorBarrier ?? false);
            Assert.Equal(
                expectedSql,
                Regex.Replace(command.CommandText.Trim().TrimEnd(';'), @"\s+", " "),
                ignoreCase: true
            );
            Assert.Equal(6, command.Parameters.Count);
            var expectedRevision = Guid.Parse(
                $"00000030-0000-0000-0000-{selected[index]:000000000000}"
            );
            AssertParameter(
                command.Parameters["current_revision_id"],
                "current_revision_id",
                NpgsqlDbType.Uuid,
                expectedRevision
            );
            AssertParameter(command.Parameters["id"], "id", NpgsqlDbType.Uuid, usage.Id);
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
                usage.BrewSessionId
            );
            AssertParameter(
                command.Parameters["brew_plan_id"],
                "brew_plan_id",
                NpgsqlDbType.Uuid,
                usage.BrewPlanId
            );
            AssertParameter(
                command.Parameters["plan_revision_id"],
                "plan_revision_id",
                NpgsqlDbType.Uuid,
                usage.PlanRevisionId
            );
        }
    }

    [Fact]
    public void Callers_cannot_mutate_later_batches()
    {
        var factory = new BrewSessionDetailFixtureBatchFactory();
        using var first = factory.CreateBatch();
        using var second = factory.CreateBatch();
        Assert.NotSame(first, second);
        Assert.Equal(24, first.BatchCommands.Count);
        Assert.Equal(24, second.BatchCommands.Count);
        for (var index = 0; index < 24; index++)
        {
            Assert.NotSame(first.BatchCommands[index], second.BatchCommands[index]);
            Assert.NotSame(
                first.BatchCommands[index].Parameters[0],
                second.BatchCommands[index].Parameters[0]
            );
        }
        var saved = second.BatchCommands[23].Parameters["current_revision_id"].Value;
        first.BatchCommands[23].Parameters["current_revision_id"].Value = Guid.Empty;
        using var third = factory.CreateBatch();
        Assert.Equal(saved, third.BatchCommands[23].Parameters["current_revision_id"].Value);
    }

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
