using System.Security.Cryptography;
using System.Text;
using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using BrewBotApp.Infrastructure.Persistence.Models.Identity;
using BrewBotApp.TestSupport.Postgres.Reads;

namespace BrewBotApp.TestSupport.Fixtures.Reads;

/// <summary>
/// Composes the accepted InventoryHistory manifest with actual-result fixture facts and
/// 18-column BrewSession hashing for the ActualResultInputs schema.
/// </summary>
public static class ActualResultFixtureProfileData
{
    private const int expectedPredecessorTableCount = 30;
    private const string sessionTableName = "brew_session";

    private static readonly string[] candidateTableNames =
    [
        "brew_calculation",
        "calculation_measurement_input",
        "calculation_usage_input",
    ];

    private static readonly HashSet<string> updatedOwnerCTableNames = new(StringComparer.Ordinal)
    {
        "app_user",
        "domain_operation",
        "recipe",
        "recipe_version",
        "brew_plan",
        "brew_plan_revision",
        "brew_plan_step",
        "brew_session_step",
        "brew_ingredient_usage",
        "brew_usage_revision",
        "brew_measurement",
        "measurement_revision",
        "measurement_correction",
        "brew_measurement_selection",
    };

    public static IReadOnlyList<ReadTableManifest> ComputeTableManifests()
    {
        var baseTables = InventoryHistoryFixtureProfileData
            .ComputeTableManifests()
            .Where(table => !updatedOwnerCTableNames.Contains(table.TableName));

        var ownerCUpdatedTables = new[]
        {
            ComputeManifest(
                "app_user",
                [.. ReadFixtureData.CreateUsers(), .. ActualResultFixtureData.CreateUsers()],
                EncodeAppUser
            ),
            ComputeManifest(
                "domain_operation",
                [
                    .. ReadFixtureData.CreateOperations(),
                    .. BrewSessionDetailFixtureData.CreateOperations(),
                    .. BrewMeasurementFixtureData.CreateOperations(),
                    .. InventoryHistoryFixtureData.CreateOperations(),
                    .. ActualResultFixtureData.CreateOperations(),
                ],
                BrewSessionDetailFixtureEncoder.EncodeOperation
            ),
            ComputeManifest(
                "recipe",
                [.. ReadFixtureData.CreateRecipes(), .. ActualResultFixtureData.CreateRecipes()],
                RecipeReadFixtureData.EncodeRecipe
            ),
            ComputeManifest(
                "recipe_version",
                [
                    .. ReadFixtureData.CreateRecipeVersions(),
                    .. ActualResultFixtureData.CreateRecipeVersions(),
                ],
                RecipeReadFixtureData.EncodeRecipeVersion
            ),
            ComputeManifest(
                "brew_plan",
                [
                    .. BrewPlanFixtureProfileData.CreateBrewPlans(),
                    .. ActualResultFixtureData.CreateBrewPlans(),
                ],
                BrewPlanReadFixtureData.EncodeBrewPlan
            ),
            ComputeManifest(
                "brew_plan_revision",
                [
                    .. BrewPlanFixtureProfileData.CreateBrewPlanRevisions(),
                    .. ActualResultFixtureData.CreateBrewPlanRevisions(),
                ],
                BrewPlanReadFixtureData.EncodeBrewPlanRevision
            ),
            ComputeManifest(
                "brew_plan_step",
                [
                    .. BrewPlanFixtureProfileData.CreateBrewPlanSteps(),
                    .. ActualResultFixtureData.CreateBrewPlanSteps(),
                ],
                BrewPlanReadFixtureData.EncodeBrewPlanStep
            ),
            ComputeManifest(
                "brew_session_step",
                [
                    .. BrewSessionDetailFixtureData.CreateSteps(),
                    .. ActualResultFixtureData.CreateBrewSessionSteps(),
                ],
                BrewSessionDetailFixtureEncoder.EncodeStep
            ),
            ComputeManifest(
                "brew_ingredient_usage",
                [
                    .. BrewSessionDetailFixtureData.CreateUsages(),
                    .. ActualResultFixtureData.CreateUsages(),
                ],
                BrewSessionDetailFixtureEncoder.EncodeUsage
            ),
            ComputeManifest(
                "brew_usage_revision",
                [
                    .. BrewSessionDetailFixtureData.CreateRevisions(),
                    .. ActualResultFixtureData.CreateUsageRevisions(),
                ],
                BrewSessionDetailFixtureEncoder.EncodeRevision
            ),
            ComputeManifest(
                "brew_measurement",
                [
                    .. BrewMeasurementFixtureData.CreateMeasurements(),
                    .. ActualResultFixtureData.CreateMeasurements(),
                ],
                BrewMeasurementFixtureEncoder.EncodeMeasurement
            ),
            ComputeManifest(
                "measurement_revision",
                [
                    .. BrewMeasurementFixtureData.CreateRevisions(),
                    .. ActualResultFixtureData.CreateMeasurementRevisions(),
                ],
                BrewMeasurementFixtureEncoder.EncodeRevision
            ),
            ComputeManifest(
                "measurement_correction",
                [
                    .. BrewMeasurementFixtureData.CreateCorrections(),
                    .. ActualResultFixtureData.CreateMeasurementCorrections(),
                ],
                BrewMeasurementFixtureEncoder.EncodeCorrection
            ),
            ComputeManifest(
                "brew_measurement_selection",
                [
                    .. BrewMeasurementFixtureData.CreateSelections(),
                    .. ActualResultFixtureData.CreateMeasurementSelections(),
                ],
                BrewMeasurementFixtureEncoder.EncodeSelection
            ),
        };

        var predecessor = baseTables
            .Concat(ownerCUpdatedTables)
            .OrderBy(table => table.TableName, StringComparer.Ordinal)
            .ToArray();

        return Compose(
            predecessor,
            [
                .. BrewPlanFixtureProfileData.CreateBrewSessions(),
                .. ActualResultFixtureData.CreateBrewSessions(),
            ],
            ActualResultFixtureData.CreateCalculations(),
            ActualResultFixtureData.CreateCalculationMeasurementInputs(),
            ActualResultFixtureData.CreateCalculationUsageInputs()
        );
    }

    public static IReadOnlyList<ReadTableManifest> Compose(
        IReadOnlyList<ReadTableManifest> predecessor,
        IEnumerable<BrewSessionRow> sessions,
        IEnumerable<BrewCalculationRow> calculations,
        IEnumerable<CalculationMeasurementInputRow> measurementInputs,
        IEnumerable<CalculationUsageInputRow> usageInputs
    )
    {
        ArgumentNullException.ThrowIfNull(predecessor);
        ArgumentNullException.ThrowIfNull(sessions);
        ArgumentNullException.ThrowIfNull(calculations);
        ArgumentNullException.ThrowIfNull(measurementInputs);
        ArgumentNullException.ThrowIfNull(usageInputs);

        ValidatePredecessor(predecessor);

        var unchangedTables = predecessor.Where(table =>
            !string.Equals(table.TableName, sessionTableName, StringComparison.Ordinal)
        );
        var updatedTables = new[]
        {
            ComputeManifest(
                sessionTableName,
                sessions,
                ActualResultSessionFixtureEncoder.EncodeBrewSession
            ),
            ComputeManifest(
                "brew_calculation",
                calculations,
                ActualResultFixtureEncoder.EncodeCalculation
            ),
            ComputeManifest(
                "calculation_measurement_input",
                measurementInputs,
                ActualResultFixtureEncoder.EncodeMeasurementInput
            ),
            ComputeManifest(
                "calculation_usage_input",
                usageInputs,
                ActualResultFixtureEncoder.EncodeUsageInput
            ),
        };

        return unchangedTables
            .Concat(updatedTables)
            .OrderBy(table => table.TableName, StringComparer.Ordinal)
            .ToArray();
    }

    private static void ValidatePredecessor(IReadOnlyList<ReadTableManifest> predecessor)
    {
        if (predecessor.Count != expectedPredecessorTableCount)
        {
            throw new ArgumentException(
                $"Predecessor manifest must contain exactly {expectedPredecessorTableCount} tables.",
                nameof(predecessor)
            );
        }

        var tableNames = new HashSet<string>(StringComparer.Ordinal);
        foreach (var table in predecessor)
        {
            if (table is null || string.IsNullOrWhiteSpace(table.TableName))
            {
                throw new ArgumentException(
                    "Predecessor manifest entries must have non-empty table names.",
                    nameof(predecessor)
                );
            }

            if (!tableNames.Add(table.TableName))
            {
                throw new ArgumentException(
                    $"Predecessor manifest contains duplicate table '{table.TableName}'.",
                    nameof(predecessor)
                );
            }
        }

        if (!tableNames.Contains(sessionTableName))
        {
            throw new ArgumentException(
                $"Predecessor manifest must contain '{sessionTableName}'.",
                nameof(predecessor)
            );
        }

        foreach (var candidateTable in candidateTableNames)
        {
            if (tableNames.Contains(candidateTable))
            {
                throw new ArgumentException(
                    $"Predecessor manifest must not contain candidate table '{candidateTable}'.",
                    nameof(predecessor)
                );
            }
        }
    }

    private static string EncodeAppUser(AppUserRow user) =>
        DeterministicRowEncoder.EncodeRow(
            user.Id,
            user.DisplayName,
            user.IsAdmin,
            user.CreatedAt,
            user.UpdatedAt,
            user.ConcurrencyVersion
        );

    private static ReadTableManifest ComputeManifest<T>(
        string tableName,
        IEnumerable<T> rows,
        Func<T, string> encode
    )
    {
        var encodedRows = rows.Select(encode).OrderBy(row => row, StringComparer.Ordinal).ToArray();
        var content = string.Join('\n', encodedRows);
        var hash = Convert
            .ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(content)))
            .ToLowerInvariant();

        return new ReadTableManifest(tableName, encodedRows.LongLength, hash);
    }
}
