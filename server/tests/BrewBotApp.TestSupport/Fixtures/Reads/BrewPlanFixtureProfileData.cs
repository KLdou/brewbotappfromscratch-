using System.Security.Cryptography;
using System.Text;
using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using BrewBotApp.Infrastructure.Persistence.Models.RecipesPlans;
using BrewBotApp.TestSupport.Postgres.Reads;

namespace BrewBotApp.TestSupport.Fixtures.Reads;

/// <summary>
/// Composes the accepted BrewPlan fixture facts into a candidate table set without registering it
/// as an active read-database profile.
/// </summary>
public static class BrewPlanFixtureProfileData
{
    private static readonly string[] changedTableNames =
    [
        "brew_plan",
        "brew_plan_revision",
        "brew_plan_ingredient",
    ];

    public static IReadOnlyList<BrewPlanRow> CreateBrewPlans() =>
        [.. ReadFixtureData.CreateBrewPlans(), .. BrewPlanReadFixtureData.CreateBrewPlans()];

    public static IReadOnlyList<BrewPlanRevisionRow> CreateBrewPlanRevisions() =>
        [
            .. ReadFixtureData.CreateBrewPlanRevisions(),
            .. BrewPlanReadFixtureData.CreateBrewPlanRevisions(),
        ];

    public static IReadOnlyList<BrewPlanIngredientRow> CreateBrewPlanIngredients() =>
        [
            .. ReadFixtureData.CreateBrewPlanIngredients(),
            .. BrewPlanReadFixtureData.CreateBrewPlanIngredients(),
        ];

    public static IReadOnlyList<BrewPlanStepRow> CreateBrewPlanSteps() =>
        [.. BrewPlanReadFixtureData.CreateBrewPlanSteps()];

    public static IReadOnlyList<BrewSessionRow> CreateBrewSessions() =>
        [.. BrewPlanReadFixtureData.CreateBrewSessions()];

    public static IReadOnlyList<ReadTableManifest> ComputeTableManifests()
    {
        var unchangedTables = ReadFixtureData
            .ComputeTableManifests()
            .Where(table => !changedTableNames.Contains(table.TableName, StringComparer.Ordinal));
        var candidateTables = new[]
        {
            ComputeManifest("brew_plan", CreateBrewPlans(), BrewPlanReadFixtureData.EncodeBrewPlan),
            ComputeManifest(
                "brew_plan_revision",
                CreateBrewPlanRevisions(),
                BrewPlanReadFixtureData.EncodeBrewPlanRevision
            ),
            ComputeManifest(
                "brew_plan_ingredient",
                CreateBrewPlanIngredients(),
                BrewPlanReadFixtureData.EncodeBrewPlanIngredient
            ),
            ComputeManifest(
                "brew_plan_step",
                CreateBrewPlanSteps(),
                BrewPlanReadFixtureData.EncodeBrewPlanStep
            ),
            ComputeManifest(
                "brew_session",
                CreateBrewSessions(),
                BrewPlanReadFixtureData.EncodeBrewSession
            ),
        };

        return unchangedTables
            .Concat(candidateTables)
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
