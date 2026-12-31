using System.Reflection;
using System.Text.Json;
using BrewBotApp.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace BrewBotApp.RoundTrip.IntegrationTests;

public sealed class CoverageTests
{
    private static readonly IReadOnlyDictionary<string, int> moduleTableCounts = new Dictionary<
        string,
        int
    >(StringComparer.Ordinal)
    {
        ["Identity"] = 10,
        ["Dictionary"] = 6,
        ["EquipmentWater"] = 5,
        ["RecipesPlans"] = 11,
        ["Inventory"] = 7,
        ["Brewing"] = 15,
        ["Communication"] = 11,
        ["Stores"] = 6,
        ["KnowledgeSharing"] = 7,
    };

    [Fact]
    public void Coverage_manifest_names_each_ef_table_and_a_real_module_test_once()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "persistence-coverage.json");
        using var document = JsonDocument.Parse(File.ReadAllText(path));
        var entries = document
            .RootElement.GetProperty("tables")
            .EnumerateArray()
            .Select(element => new
            {
                Name = element.GetProperty("name").GetString()!,
                Module = element.GetProperty("module").GetString()!,
                Test = element.GetProperty("test").GetString()!,
            })
            .ToArray();

        var options = new DbContextOptionsBuilder<BrewBotDbContext>()
            .UseNpgsql("Host=localhost;Database=model_only;Username=model_only")
            .Options;
        using var context = new BrewBotDbContext(options);
        var modelTables = context
            .Model.GetEntityTypes()
            .Select(entity => entity.GetTableName())
            .Where(name => name is not null)
            .Select(name => name!)
            .Order(StringComparer.Ordinal)
            .ToArray();
        var manifestTables = entries
            .Select(entry => entry.Name)
            .Order(StringComparer.Ordinal)
            .ToArray();

        Assert.Equal(modelTables, manifestTables);
        Assert.Equal(78, entries.Length);
        Assert.Equal(
            entries.Length,
            entries.Select(entry => entry.Name).Distinct(StringComparer.Ordinal).Count()
        );
        Assert.Equal(
            moduleTableCounts.Keys.Order(StringComparer.Ordinal),
            entries
                .Select(entry => entry.Module)
                .Distinct(StringComparer.Ordinal)
                .Order(StringComparer.Ordinal)
        );
        foreach (var module in moduleTableCounts)
        {
            Assert.Equal(module.Value, entries.Count(entry => entry.Module == module.Key));
        }

        var testMethods = GetType()
            .Assembly.GetTypes()
            .SelectMany(type =>
                type.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static)
            )
            .Where(method =>
                method.GetCustomAttributes<FactAttribute>().Any()
                || method.GetCustomAttributes<TheoryAttribute>().Any()
            )
            .Select(method => $"{method.DeclaringType!.Name}.{method.Name}")
            .ToHashSet(StringComparer.Ordinal);
        Assert.All(entries, entry => Assert.Contains(entry.Test, testMethods));
    }
}
