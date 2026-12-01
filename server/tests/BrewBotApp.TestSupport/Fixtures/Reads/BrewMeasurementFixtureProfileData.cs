using System.Security.Cryptography;
using System.Text;
using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using BrewBotApp.Infrastructure.Persistence.Models.Identity;
using BrewBotApp.TestSupport.Postgres.Reads;

namespace BrewBotApp.TestSupport.Fixtures.Reads;

/// <summary>
/// Composes the accepted BrewSession detail manifest with measurement fixture facts.
/// </summary>
public static class BrewMeasurementFixtureProfileData
{
    private const int expectedPredecessorTableCount = 25;
    private const string operationTableName = "domain_operation";

    private static readonly string[] candidateTableNames =
    [
        "brew_measurement",
        "measurement_revision",
        "measurement_correction",
        "brew_measurement_selection",
    ];

    public static IReadOnlyList<ReadTableManifest> ComputeTableManifests() =>
        Compose(
            BrewSessionDetailFixtureProfileData.ComputeTableManifests(),
            [
                .. ReadFixtureData.CreateOperations(),
                .. BrewSessionDetailFixtureData.CreateOperations(),
                .. BrewMeasurementFixtureData.CreateOperations(),
            ],
            BrewMeasurementFixtureData.CreateMeasurements(),
            BrewMeasurementFixtureData.CreateRevisions(),
            BrewMeasurementFixtureData.CreateCorrections(),
            BrewMeasurementFixtureData.CreateSelections()
        );

    public static IReadOnlyList<ReadTableManifest> Compose(
        IReadOnlyList<ReadTableManifest> predecessor,
        IEnumerable<DomainOperationRow> operations,
        IEnumerable<BrewMeasurementRow> measurements,
        IEnumerable<MeasurementRevisionRow> revisions,
        IEnumerable<MeasurementCorrectionRow> corrections,
        IEnumerable<BrewMeasurementSelectionRow> selections
    )
    {
        ArgumentNullException.ThrowIfNull(predecessor);
        ArgumentNullException.ThrowIfNull(operations);
        ArgumentNullException.ThrowIfNull(measurements);
        ArgumentNullException.ThrowIfNull(revisions);
        ArgumentNullException.ThrowIfNull(corrections);
        ArgumentNullException.ThrowIfNull(selections);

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
            ComputeManifest(
                "brew_measurement",
                measurements,
                BrewMeasurementFixtureEncoder.EncodeMeasurement
            ),
            ComputeManifest(
                "measurement_revision",
                revisions,
                BrewMeasurementFixtureEncoder.EncodeRevision
            ),
            ComputeManifest(
                "measurement_correction",
                corrections,
                BrewMeasurementFixtureEncoder.EncodeCorrection
            ),
            ComputeManifest(
                "brew_measurement_selection",
                selections,
                BrewMeasurementFixtureEncoder.EncodeSelection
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
