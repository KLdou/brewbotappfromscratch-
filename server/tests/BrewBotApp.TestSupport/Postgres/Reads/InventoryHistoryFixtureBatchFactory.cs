using BrewBotApp.Infrastructure.Persistence.Models.Identity;
using BrewBotApp.Infrastructure.Persistence.Models.Inventory;
using BrewBotApp.TestSupport.Fixtures.Reads;
using Npgsql;
using NpgsqlTypes;

namespace BrewBotApp.TestSupport.Postgres.Reads;

public sealed class InventoryHistoryFixtureBatchFactory
    : IInventoryHistoryFixtureBatchFactory,
        IBrewPlanFixtureBatchFactory
{
    private readonly record struct ColumnBinding<TRow>(
        string Name,
        NpgsqlDbType DbType,
        Func<TRow, object?> GetValue
    );

    private static readonly ColumnBinding<DomainOperationRow>[] domainOperationColumns =
    [
        new("id", NpgsqlDbType.Uuid, row => row.Id),
        new("user_id", NpgsqlDbType.Uuid, row => row.UserId),
        new("kind", NpgsqlDbType.Text, row => row.Kind),
        new("idempotency_key", NpgsqlDbType.Text, row => row.IdempotencyKey),
        new("request_hash", NpgsqlDbType.Char, row => row.RequestHash),
        new("status", NpgsqlDbType.Varchar, row => row.Status),
        new("committed_at", NpgsqlDbType.TimestampTz, row => row.CommittedAt),
        new("created_at", NpgsqlDbType.TimestampTz, row => row.CreatedAt),
        new("updated_at", NpgsqlDbType.TimestampTz, row => row.UpdatedAt),
        new("concurrency_version", NpgsqlDbType.Bigint, row => row.ConcurrencyVersion),
    ];

    private static readonly ColumnBinding<InventoryTransactionRow>[] inventoryTransactionColumns =
    [
        new("id", NpgsqlDbType.Uuid, row => row.Id),
        new("user_id", NpgsqlDbType.Uuid, row => row.UserId),
        new("inventory_item_id", NpgsqlDbType.Uuid, row => row.InventoryItemId),
        new("operation_id", NpgsqlDbType.Uuid, row => row.OperationId),
        new("line_number", NpgsqlDbType.Integer, row => row.LineNumber),
        new("kind", NpgsqlDbType.Varchar, row => row.Kind),
        new("amount_delta", NpgsqlDbType.Numeric, row => row.AmountDelta),
        new("correction_of_id", NpgsqlDbType.Uuid, row => row.CorrectionOfId),
        new("occurred_at", NpgsqlDbType.TimestampTz, row => row.OccurredAt),
        new("reason", NpgsqlDbType.Text, row => row.Reason),
        new("created_at", NpgsqlDbType.TimestampTz, row => row.CreatedAt),
    ];

    public NpgsqlBatch CreateBatch()
    {
        var batch = new NpgsqlBatch { EnableErrorBarriers = false };
        var operations = InventoryHistoryFixtureData.CreateOperations();
        var transactions = InventoryHistoryFixtureData.CreateTransactions();

        AddInserts(
            batch,
            "domain_operation",
            domainOperationColumns,
            operations,
            static row => row.Id
        );
        AddInserts(
            batch,
            "inventory_transaction",
            inventoryTransactionColumns,
            transactions,
            static row => row.Id
        );

        return batch;
    }

    private static void AddInserts<TRow>(
        NpgsqlBatch batch,
        string table,
        IReadOnlyList<ColumnBinding<TRow>> columns,
        IReadOnlyList<TRow> rows,
        Func<TRow, Guid> getId
    )
    {
        var columnList = string.Join(", ", columns.Select(column => column.Name));
        var parameterList = string.Join(", ", columns.Select(column => "@" + column.Name));
        var sql = $"INSERT INTO brew.{table} ({columnList}) VALUES ({parameterList})";

        foreach (var row in rows.OrderBy(item => getId(item).ToString("D"), StringComparer.Ordinal))
        {
            var command = new NpgsqlBatchCommand(sql);
            foreach (var column in columns)
            {
                command.Parameters.Add(
                    new NpgsqlParameter
                    {
                        ParameterName = column.Name,
                        NpgsqlDbType = column.DbType,
                        Value = column.GetValue(row) ?? DBNull.Value,
                    }
                );
            }

            batch.BatchCommands.Add(command);
        }
    }
}
