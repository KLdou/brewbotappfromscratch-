using System.Security.Cryptography;
using System.Text;
using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using BrewBotApp.Infrastructure.Persistence.Models.Identity;
using BrewBotApp.TestSupport.Postgres.Reads;

namespace BrewBotApp.TestSupport.Fixtures.Reads;

/// <summary>
/// Composes the accepted BrewPlan resources candidate with BrewSession detail step and usage facts.
/// </summary>
public static class BrewSessionDetailFixtureProfileData
{
    private const int expectedPredecessorTableCount = 22;
    private const string operationTableName = "domain_operation";

    private static readonly string[] candidateTableNames =
    [
        "brew_session_step",
        "brew_ingredient_usage",
        "brew_usage_revision",
    ];

    public static IReadOnlyList<ReadTableManifest> ComputeTableManifests() =>
        Compose(
            BrewPlanResourcesFixtureProfileData.ComputeTableManifests(),
            [
                .. ReadFixtureData.CreateOperations(),
                .. BrewSessionDetailFixtureData.CreateOperations(),
            ],
            BrewSessionDetailFixtureData.CreateSteps(),
            BrewSessionDetailFixtureData.CreateUsages(),
            BrewSessionDetailFixtureData.CreateRevisions()
        );

    public static IReadOnlyList<ReadTableManifest> Compose(
        IReadOnlyList<ReadTableManifest> predecessor,
        IEnumerable<DomainOperationRow> operations,
        IEnumerable<BrewSessionStepRow> steps,
        IEnumerable<BrewIngredientUsageRow> usages,
        IEnumerable<BrewUsageRevisionRow> revisions
    )
    {
        ArgumentNullException.ThrowIfNull(predecessor);
        ArgumentNullException.ThrowIfNull(operations);
        ArgumentNullException.ThrowIfNull(steps);
        ArgumentNullException.ThrowIfNull(usages);
        ArgumentNullException.ThrowIfNull(revisions);

        ValidatePredecessor(predecessor);

        var unchangedTables = predecessor.Where(table =>
            !string.Equals(table.TableName, operationTableName, StringComparison.Ordinal)
        );
        var updatedTables = new[]
        {
            ComputeManifest(
                operationTableName,
                operations,
                BrewSessionDetailFixtureEncoder.EncodeOperation
            ),
            ComputeManifest("brew_session_step", steps, BrewSessionDetailFixtureEncoder.EncodeStep),
            ComputeManifest(
                "brew_ingredient_usage",
                usages,
                BrewSessionDetailFixtureEncoder.EncodeUsage
            ),
            ComputeManifest(
                "brew_usage_revision",
                revisions,
                BrewSessionDetailFixtureEncoder.EncodeRevision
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

        if (!tableNames.Contains(operationTableName))
        {
            throw new ArgumentException(
                $"Predecessor manifest must contain '{operationTableName}'.",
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
