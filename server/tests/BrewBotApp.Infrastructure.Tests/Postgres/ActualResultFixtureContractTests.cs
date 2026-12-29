using System.Globalization;
using System.Reflection;
using System.Text.RegularExpressions;
using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using BrewBotApp.TestSupport.Fixtures.Reads;
using BrewBotApp.TestSupport.Postgres.Reads;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;

namespace BrewBotApp.Infrastructure.Tests.Postgres;

public sealed class ActualResultFixtureContractTests
{
    private static readonly string[] expectedSessionProperties =
    [
        nameof(BrewSessionRow.Id),
        nameof(BrewSessionRow.UserId),
        nameof(BrewSessionRow.BrewPlanId),
        nameof(BrewSessionRow.Name),
        nameof(BrewSessionRow.Status),
        nameof(BrewSessionRow.StartedAt),
        nameof(BrewSessionRow.CompletedAt),
        nameof(BrewSessionRow.CancelledAt),
        nameof(BrewSessionRow.RemindersEnabled),
        nameof(BrewSessionRow.CurrentCalculationId),
        nameof(BrewSessionRow.InternalNotes),
        nameof(BrewSessionRow.PublicNotes),
        nameof(BrewSessionRow.CreatedAt),
        nameof(BrewSessionRow.UpdatedAt),
        nameof(BrewSessionRow.ConcurrencyVersion),
        nameof(BrewSessionRow.ArchivedAt),
        nameof(BrewSessionRow.PlanRevisionId),
        nameof(BrewSessionRow.BoilStepId),
    ];

    public static IEnumerable<object[]> ScalarProperties() =>
        expectedSessionProperties.Select(name => new object[] { name });

    public static IEnumerable<object[]> NullableProperties()
    {
        var nullability = new NullabilityInfoContext();
        foreach (var name in expectedSessionProperties)
        {
            var property = typeof(BrewSessionRow).GetProperty(name)!;
            if (
                Nullable.GetUnderlyingType(property.PropertyType) is not null
                || nullability.Create(property).ReadState == NullabilityState.Nullable
            )
            {
                yield return new object[] { name };
            }
        }
    }

    [Fact]
    public void Actual_result_session_projection_selects_all_18_scalars_with_boil_step_id_last_without_join_or_tracking()
    {
        using var context = new BrewBotDbContext(
            new DbContextOptionsBuilder<BrewBotDbContext>()
                .UseNpgsql("Host=synthetic;Database=synthetic;Username=synthetic")
                .Options
        );

        var query = ActualResultSessionFixtureQueries.Sessions(context);
        var sql = query.ToQueryString();
        var from = sql.IndexOf("FROM", StringComparison.Ordinal);
        Assert.True(from > 0);
        var select = sql[..from];

        var entity = context
            .GetService<IDesignTimeModel>()
            .Model.FindEntityType(typeof(BrewSessionRow))!;
        var properties = entity
            .GetProperties()
            .OrderBy(property => property.GetColumnOrder() ?? int.MaxValue)
            .ToArray();
        Assert.Equal(21, properties.Length);
        var expectedThirdMigrationProperties = new[]
        {
            "MashInStepId",
            "MashOutStepId",
            "GravityCheckStepId",
        };
        Assert.Equal(
            expectedSessionProperties.Concat(expectedThirdMigrationProperties).ToArray(),
            properties.Select(property => property.Name).ToArray()
        );

        var previousIndex = -1;
        foreach (var property in properties.Take(expectedSessionProperties.Length))
        {
            var column = property.GetColumnName()!;
            var match = Regex.Match(
                select,
                @"(?<![A-Za-z0-9_])" + Regex.Escape(column) + @"(?![A-Za-z0-9_])"
            );
            Assert.True(match.Success, $"Missing scalar {column} in ActualResult session SELECT");
            Assert.True(
                match.Index > previousIndex,
                $"Column {column} is out of schema order in ActualResult session SELECT"
            );
            previousIndex = match.Index;
        }

        foreach (var property in properties.Skip(expectedSessionProperties.Length))
        {
            var column = property.GetColumnName()!;
            Assert.DoesNotMatch(
                @"(?<![A-Za-z0-9_])" + Regex.Escape(column) + @"(?![A-Za-z0-9_])",
                sql
            );
        }

        Assert.Contains("brew_session", sql, StringComparison.Ordinal);
        Assert.DoesNotContain("JOIN", sql, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("SELECT *", sql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("AsNoTracking", query.Expression.ToString(), StringComparison.Ordinal);
        Assert.Empty(context.ChangeTracker.Entries());
    }

    [Fact]
    public void Actual_result_session_query_rejects_null_context()
    {
        Assert.Throws<ArgumentNullException>(() =>
            ActualResultSessionFixtureQueries.Sessions(null!)
        );
    }

    [Fact]
    public void Actual_result_session_encoder_matches_independent_18_field_schema_order_encoding()
    {
        var row = CreatePopulatedSession();
        Assert.Equal(
            IndependentEncode(row),
            ActualResultSessionFixtureEncoder.EncodeBrewSession(row)
        );
    }

    [Fact]
    public void Changing_only_boil_step_id_changes_actual_result_session_encoding()
    {
        var first = CreatePopulatedSession();
        var second = CreatePopulatedSession();
        second.BoilStepId = Guid.Parse("cccccccc-cccc-cccc-cccc-000000000099");

        Assert.NotEqual(
            ActualResultSessionFixtureEncoder.EncodeBrewSession(first),
            ActualResultSessionFixtureEncoder.EncodeBrewSession(second)
        );
    }

    [Fact]
    public void Null_and_non_null_boil_step_id_produce_distinct_actual_result_session_encodings()
    {
        var withBoilStep = CreatePopulatedSession();
        var withoutBoilStep = CreatePopulatedSession();
        withoutBoilStep.BoilStepId = null;

        Assert.NotEqual(
            ActualResultSessionFixtureEncoder.EncodeBrewSession(withBoilStep),
            ActualResultSessionFixtureEncoder.EncodeBrewSession(withoutBoilStep)
        );
        Assert.Equal(
            IndependentEncode(withoutBoilStep),
            ActualResultSessionFixtureEncoder.EncodeBrewSession(withoutBoilStep)
        );
    }

    [Theory]
    [MemberData(nameof(ScalarProperties))]
    public void Changing_each_of_the_18_session_fields_changes_actual_result_encoding(string name)
    {
        var row = CreatePopulatedSession();
        var before = ActualResultSessionFixtureEncoder.EncodeBrewSession(row);
        var property = typeof(BrewSessionRow).GetProperty(name)!;
        property.SetValue(row, Value(property.PropertyType, changed: true));
        Assert.NotEqual(before, ActualResultSessionFixtureEncoder.EncodeBrewSession(row));
    }

    [Theory]
    [MemberData(nameof(NullableProperties))]
    public void Setting_each_nullable_session_field_to_null_changes_actual_result_encoding(
        string name
    )
    {
        var row = CreatePopulatedSession();
        var before = ActualResultSessionFixtureEncoder.EncodeBrewSession(row);
        typeof(BrewSessionRow).GetProperty(name)!.SetValue(row, null);
        Assert.NotEqual(before, ActualResultSessionFixtureEncoder.EncodeBrewSession(row));
    }

    [Fact]
    public void Actual_result_session_encoder_rejects_null_row()
    {
        Assert.Throws<ArgumentNullException>(() =>
            ActualResultSessionFixtureEncoder.EncodeBrewSession(null!)
        );
    }

    private static BrewSessionRow CreatePopulatedSession()
    {
        var row = new BrewSessionRow();
        var ordinal = 1;
        foreach (var name in expectedSessionProperties)
        {
            var property = typeof(BrewSessionRow).GetProperty(name)!;
            property.SetValue(row, Value(property.PropertyType, changed: false, ordinal++));
        }

        return row;
    }

    private static object Value(Type type, bool changed, int ordinal = 0)
    {
        var baseTime = DateTimeOffset.Parse("2026-12-15T10:00:00Z", CultureInfo.InvariantCulture);
        type = Nullable.GetUnderlyingType(type) ?? type;
        if (type == typeof(string))
        {
            return changed
                ? "changed:\u001evalue"
                : "saved:\u001evalue:" + ordinal.ToString(CultureInfo.InvariantCulture);
        }

        if (type == typeof(Guid))
        {
            return Guid.Parse(
                changed
                    ? "bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb"
                    : "aaaaaaaa-aaaa-aaaa-aaaa-"
                        + ordinal.ToString("D12", CultureInfo.InvariantCulture)
            );
        }

        if (type == typeof(long))
        {
            return changed ? 1000L : ordinal + 2L;
        }

        if (type == typeof(bool))
        {
            return !changed;
        }

        if (type == typeof(DateTimeOffset))
        {
            return changed ? baseTime.AddDays(100) : baseTime.AddMinutes(ordinal);
        }

        throw new ArgumentException(type.Name);
    }

    private static string IndependentEncode(BrewSessionRow row) =>
        DeterministicRowEncoder.EncodeRow(
            expectedSessionProperties
                .Select(name => typeof(BrewSessionRow).GetProperty(name)!.GetValue(row))
                .ToArray()
        );
}
