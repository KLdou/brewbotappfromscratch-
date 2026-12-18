using System.Text.RegularExpressions;
using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using BrewBotApp.Infrastructure.Persistence.Models.Identity;
using BrewBotApp.TestSupport.Postgres.Reads;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;

namespace BrewBotApp.Infrastructure.Tests.Postgres;

public sealed class ActualResultFixtureProjectionTests
{
    [Theory]
    [InlineData("users", typeof(AppUserRow), "app_user", 7)]
    [InlineData("calculations", typeof(BrewCalculationRow), "brew_calculation", 34)]
    [InlineData(
        "measurement-inputs",
        typeof(CalculationMeasurementInputRow),
        "calculation_measurement_input",
        8
    )]
    [InlineData("usage-inputs", typeof(CalculationUsageInputRow), "calculation_usage_input", 14)]
    public void Explicit_projection_selects_all_scalars_in_schema_order_without_join_or_tracking(
        string kind,
        Type rowType,
        string table,
        int scalarCount
    )
    {
        using var context = new BrewBotDbContext(
            new DbContextOptionsBuilder<BrewBotDbContext>()
                .UseNpgsql("Host=synthetic;Database=synthetic;Username=synthetic")
                .Options
        );

        var query = Query(kind, context);
        var sql = query.ToQueryString();
        var from = sql.IndexOf("FROM", StringComparison.Ordinal);
        Assert.True(from > 0);
        var select = sql[..from];

        var properties = context
            .GetService<IDesignTimeModel>()
            .Model.FindEntityType(rowType)!
            .GetProperties()
            .OrderBy(property => property.GetColumnOrder() ?? int.MaxValue)
            .ToArray();
        Assert.Equal(scalarCount, properties.Length);

        var previousIndex = -1;
        foreach (var property in properties)
        {
            var column = property.GetColumnName()!;
            var match = Regex.Match(
                select,
                @"(?<![A-Za-z0-9_])" + Regex.Escape(column) + @"(?![A-Za-z0-9_])"
            );
            Assert.True(match.Success, $"Missing scalar {column} in {kind} SELECT");
            Assert.True(
                match.Index > previousIndex,
                $"Column {column} is out of schema order in {kind} SELECT"
            );
            previousIndex = match.Index;
        }

        Assert.Contains(table, sql, StringComparison.Ordinal);
        Assert.DoesNotContain("JOIN", sql, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("SELECT *", sql, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("WHERE", sql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("AsNoTracking", query.Expression.ToString(), StringComparison.Ordinal);
        Assert.Empty(context.ChangeTracker.Entries());
    }

    [Theory]
    [InlineData("users")]
    [InlineData("calculations")]
    [InlineData("measurement-inputs")]
    [InlineData("usage-inputs")]
    public void Null_context_is_rejected(string kind)
    {
        Assert.Throws<ArgumentNullException>(() => Query(kind, null!));
    }

    private static IQueryable Query(string kind, BrewBotDbContext context) =>
        kind switch
        {
            "users" => ActualResultFixtureQueries.Users(context),
            "calculations" => ActualResultFixtureQueries.Calculations(context),
            "measurement-inputs" => ActualResultFixtureQueries.MeasurementInputs(context),
            "usage-inputs" => ActualResultFixtureQueries.UsageInputs(context),
            _ => throw new ArgumentOutOfRangeException(nameof(kind)),
        };
}
