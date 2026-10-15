using System.Security.Cryptography;
using System.Text;
using BrewBotApp.Infrastructure.Persistence.Models.RecipesPlans;
using BrewBotApp.TestSupport.Postgres.Reads;

namespace BrewBotApp.TestSupport.Fixtures.Reads;

/// <summary>
/// Composes the accepted BrewPlan candidate with saved equipment and water resource facts.
/// </summary>
public static class BrewPlanResourcesFixtureProfileData
{
    public static IReadOnlyList<BrewPlanIngredientRow> CreateBrewPlanIngredients() =>
        [
            .. BrewPlanFixtureProfileData.CreateBrewPlanIngredients(),
            .. BrewPlanResourcesFixtureData.CreateIngredients(),
        ];

    public static IReadOnlyList<ReadTableManifest> ComputeTableManifests()
    {
        var unchangedTables = BrewPlanFixtureProfileData
            .ComputeTableManifests()
            .Where(table => table.TableName != "brew_plan_ingredient");
        var resourceTables = BrewPlanResourcesFixtureData
            .ComputeAdditionalTableManifests()
            .Where(table => table.TableName != "brew_plan_ingredient");
        var ingredients = ComputeManifest(
            "brew_plan_ingredient",
            CreateBrewPlanIngredients(),
            BrewPlanReadFixtureData.EncodeBrewPlanIngredient
        );

        return unchangedTables
            .Concat(resourceTables)
            .Append(ingredients)
            .OrderBy(table => table.TableName, StringComparer.Ordinal)
            .ToArray();
    }

    private static ReadTableManifest ComputeManifest<T>(
        string tableName,
        IEnumerable<T> rows,
        Func<T, string> encode
    )
    {
        var encodedRows = rows.Select(encode).OrderBy(row => row, StringComparer.Ordinal).ToArray();
        var content = string.Join("\n", encodedRows);
        var hash = Convert
            .ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(content)))
            .ToLowerInvariant();

        return new ReadTableManifest(tableName, encodedRows.Length, hash);
    }
}
