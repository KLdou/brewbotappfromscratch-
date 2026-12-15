using System.Text.RegularExpressions;
using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Migrations;
using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using BrewBotApp.Infrastructure.Persistence.Models.RecipesPlans;
using BrewBotApp.TestSupport.Postgres.Reads;
using Microsoft.EntityFrameworkCore;

namespace BrewBotApp.Infrastructure.Tests.Postgres;

public sealed class BrewPlanFixtureProjectionTests
{
    [Theory]
    [InlineData("plans", typeof(BrewPlanRow), "brew_plan", 19)]
    [InlineData("revisions", typeof(BrewPlanRevisionRow), "brew_plan_revision", 19)]
    [InlineData("ingredients", typeof(BrewPlanIngredientRow), "brew_plan_ingredient", 31)]
    [InlineData("steps", typeof(BrewPlanStepRow), "brew_plan_step", 20)]
    [InlineData("sessions", typeof(BrewSessionRow), "brew_session", 17)]
    public void Real_provider_projection_selects_every_scalar_without_navigation_or_tracking(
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
        var v1Model = new InitialFullSchema().TargetModel;
        var properties = v1Model
            .FindEntityType(rowType)!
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
                $"Column {column} is out of InitialFullSchema order in {kind} SELECT"
            );
            previousIndex = match.Index;
        }
        if (kind == "sessions")
        {
            Assert.DoesNotContain("boil_step_id", select, StringComparison.Ordinal);
        }
        Assert.Contains(table, sql, StringComparison.Ordinal);
        Assert.DoesNotContain("JOIN", sql, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("SELECT *", sql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("AsNoTracking", query.Expression.ToString(), StringComparison.Ordinal);
        Assert.Empty(context.ChangeTracker.Entries());
    }

    [Theory]
    [InlineData("plans")]
    [InlineData("revisions")]
    [InlineData("ingredients")]
    [InlineData("steps")]
    [InlineData("sessions")]
    public void Null_context_has_an_explicit_argument_error(string kind)
    {
        Assert.Throws<ArgumentNullException>(() => Query(kind, null!));
    }

    private static IQueryable Query(string kind, BrewBotDbContext context) =>
        kind switch
        {
            "plans" => BrewPlanFixtureQueries.Plans(context),
            "revisions" => BrewPlanFixtureQueries.Revisions(context),
            "ingredients" => BrewPlanFixtureQueries.Ingredients(context),
            "steps" => BrewPlanFixtureQueries.Steps(context),
            "sessions" => BrewPlanFixtureQueries.Sessions(context),
            _ => throw new ArgumentOutOfRangeException(nameof(kind)),
        };
}
