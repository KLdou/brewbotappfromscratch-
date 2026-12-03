using System.Security.Cryptography;
using System.Text;
using BrewBotApp.Infrastructure.Persistence.Models.Identity;
using BrewBotApp.Infrastructure.Persistence.Models.Inventory;
using BrewBotApp.TestSupport.Postgres.Reads;

namespace BrewBotApp.TestSupport.Fixtures.Reads;

/// <summary>
/// Composes the accepted BrewMeasurement manifest with inventory movement history fixture facts.
/// </summary>
public static class InventoryHistoryFixtureProfileData
{
    private const int expectedPredecessorTableCount = 29;
    private const string operationTableName = "domain_operation";
    private const string transactionTableName = "inventory_transaction";

    public static IReadOnlyList<ReadTableManifest> ComputeTableManifests() =>
        Compose(
            BrewMeasurementFixtureProfileData.ComputeTableManifests(),
            [
                .. ReadFixtureData.CreateOperations(),
                .. BrewSessionDetailFixtureData.CreateOperations(),
                .. BrewMeasurementFixtureData.CreateOperations(),
                .. InventoryHistoryFixtureData.CreateOperations(),
            ],
            InventoryHistoryFixtureData.CreateTransactions()
        );

    public static IReadOnlyList<ReadTableManifest> Compose(
        IReadOnlyList<ReadTableManifest> predecessor,
        IEnumerable<DomainOperationRow> operations,
        IEnumerable<InventoryTransactionRow> transactions
    )
    {
        ArgumentNullException.ThrowIfNull(predecessor);
        ArgumentNullException.ThrowIfNull(operations);
        ArgumentNullException.ThrowIfNull(transactions);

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
                transactionTableName,
                transactions,
                InventoryHistoryFixtureEncoder.EncodeTransaction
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

        if (tableNames.Contains(transactionTableName))
        {
            throw new ArgumentException(
                $"Predecessor manifest must not contain candidate table '{transactionTableName}'.",
                nameof(predecessor)
            );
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
