using System.Linq.Expressions;
using System.Text.RegularExpressions;
using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.EquipmentWater;
using BrewBotApp.Infrastructure.Persistence.Models.RecipesPlans;
using BrewBotApp.TestSupport.Postgres.Reads;
using Microsoft.EntityFrameworkCore;

namespace BrewBotApp.Infrastructure.Tests.Postgres;

public sealed class BrewPlanResourcesFixtureProjectionTests
{
    [Theory]
    [InlineData("equipment", typeof(BrewPlanEquipmentRow), "brew_plan_equipment", 16)]
    [InlineData("profiles", typeof(WaterProfileRow), "water_profile", 16)]
    [InlineData("water", typeof(BrewPlanWaterRow), "brew_plan_water", 37)]
    [InlineData("additions", typeof(BrewPlanWaterAdditionRow), "brew_plan_water_addition", 7)]
    public void Real_provider_projects_every_scalar_from_one_untracked_table(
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
        var selected = sql[..from];
        var properties = context.Model.FindEntityType(rowType)!.GetProperties().ToArray();
        Assert.Equal(scalarCount, properties.Length);
        foreach (var property in properties)
        {
            Assert.True(
                Regex.IsMatch(
                    selected,
                    @"(?<![A-Za-z0-9_])"
                        + Regex.Escape(property.GetColumnName()!)
                        + @"(?![A-Za-z0-9_])"
                ),
                $"Missing {table}.{property.GetColumnName()} in SELECT"
            );
        }
        Assert.Contains("brew." + table, sql, StringComparison.Ordinal);
        Assert.Single(Regex.Matches(sql, @"\bSELECT\b", RegexOptions.IgnoreCase).Cast<Match>());
        foreach (var forbidden in new[] { "JOIN", "WHERE", "LIMIT", "OFFSET", "SELECT *" })
        {
            Assert.DoesNotContain(forbidden, sql, StringComparison.OrdinalIgnoreCase);
        }
        Assert.Contains("AsNoTracking", query.Expression.ToString(), StringComparison.Ordinal);
        Assert.Empty(context.ChangeTracker.Entries());

        var select = Assert.IsAssignableFrom<MethodCallExpression>(query.Expression);
        Assert.Equal("Select", select.Method.Name);
        var quote = Assert.IsAssignableFrom<UnaryExpression>(select.Arguments[1]);
        var lambda = Assert.IsAssignableFrom<LambdaExpression>(quote.Operand);
        var initializer = Assert.IsAssignableFrom<MemberInitExpression>(lambda.Body);
        Assert.Equal(rowType, initializer.Type);
        Assert.Equal(
            properties.Select(property => property.Name).Order(StringComparer.Ordinal),
            initializer
                .Bindings.Select(binding => binding.Member.Name)
                .Order(StringComparer.Ordinal)
        );
        foreach (var binding in initializer.Bindings)
        {
            var assignment = Assert.IsAssignableFrom<MemberAssignment>(binding);
            var source = Assert.IsAssignableFrom<MemberExpression>(assignment.Expression);
            Assert.Equal(binding.Member.Name, source.Member.Name);
            Assert.Same(Assert.Single(lambda.Parameters), source.Expression);
        }
    }

    [Theory]
    [InlineData("equipment")]
    [InlineData("profiles")]
    [InlineData("water")]
    [InlineData("additions")]
    public void Null_context_has_an_explicit_argument_error(string kind) =>
        Assert.Throws<ArgumentNullException>(() => Query(kind, null!));

    private static IQueryable Query(string kind, BrewBotDbContext context) =>
        kind switch
        {
            "equipment" => BrewPlanResourcesFixtureQueries.Equipment(context),
            "profiles" => BrewPlanResourcesFixtureQueries.WaterProfiles(context),
            "water" => BrewPlanResourcesFixtureQueries.WaterGroups(context),
            "additions" => BrewPlanResourcesFixtureQueries.WaterAdditions(context),
            _ => throw new ArgumentOutOfRangeException(nameof(kind)),
        };
}
