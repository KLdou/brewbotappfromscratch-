using System.Text.RegularExpressions;
using BrewBotApp.TestSupport.Fixtures.Reads;
using BrewBotApp.TestSupport.Postgres.Reads;
using Npgsql;
using NpgsqlTypes;

namespace BrewBotApp.Infrastructure.Tests.Postgres;

public sealed class InventoryHistoryFixtureBatchTests
{
    private static readonly (string Name, NpgsqlDbType DbType)[] expectedOperationColumns =
    [
        ("id", NpgsqlDbType.Uuid),
        ("user_id", NpgsqlDbType.Uuid),
        ("kind", NpgsqlDbType.Text),
        ("idempotency_key", NpgsqlDbType.Text),
        ("request_hash", NpgsqlDbType.Char),
        ("status", NpgsqlDbType.Varchar),
        ("committed_at", NpgsqlDbType.TimestampTz),
        ("created_at", NpgsqlDbType.TimestampTz),
        ("updated_at", NpgsqlDbType.TimestampTz),
        ("concurrency_version", NpgsqlDbType.Bigint),
    ];

    private static readonly (string Name, NpgsqlDbType DbType)[] expectedTransactionColumns =
    [
        ("id", NpgsqlDbType.Uuid),
        ("user_id", NpgsqlDbType.Uuid),
        ("inventory_item_id", NpgsqlDbType.Uuid),
        ("operation_id", NpgsqlDbType.Uuid),
        ("line_number", NpgsqlDbType.Integer),
        ("kind", NpgsqlDbType.Varchar),
        ("amount_delta", NpgsqlDbType.Numeric),
        ("correction_of_id", NpgsqlDbType.Uuid),
        ("occurred_at", NpgsqlDbType.TimestampTz),
        ("reason", NpgsqlDbType.Text),
        ("created_at", NpgsqlDbType.TimestampTz),
    ];

    [Fact]
    public void Batch_starts_disconnected_with_error_barriers_disabled()
    {
        IInventoryHistoryFixtureBatchFactory factory = new InventoryHistoryFixtureBatchFactory();
        using var batch = factory.CreateBatch();

        Assert.Null(batch.Connection);
        Assert.Null(batch.Transaction);
        Assert.False(batch.EnableErrorBarriers);
        Assert.Equal(12, batch.BatchCommands.Count);
    }

    [Fact]
    public void Inserts_emit_six_operations_then_six_movements_in_exact_column_and_parameter_order()
    {
        using var batch = new InventoryHistoryFixtureBatchFactory().CreateBatch();
        var operations = InventoryHistoryFixtureData.CreateOperations();
        var transactions = InventoryHistoryFixtureData.CreateTransactions();

        Assert.Equal(12, batch.BatchCommands.Count);
        Assert.Equal(6, operations.Count);
        Assert.Equal(6, transactions.Count);

        for (var i = 0; i < 6; i++)
        {
            var command = batch.BatchCommands[i];
            AssertParameterizedInsert(command, "domain_operation", expectedOperationColumns);

            var op = operations[i];
            AssertParameter(command.Parameters[0], "id", NpgsqlDbType.Uuid, op.Id);
            AssertParameter(command.Parameters[1], "user_id", NpgsqlDbType.Uuid, op.UserId);
            AssertParameter(command.Parameters[2], "kind", NpgsqlDbType.Text, op.Kind);
            AssertParameter(
                command.Parameters[3],
                "idempotency_key",
                NpgsqlDbType.Text,
                op.IdempotencyKey
            );
            AssertParameter(
                command.Parameters[4],
                "request_hash",
                NpgsqlDbType.Char,
                op.RequestHash
            );
            AssertParameter(command.Parameters[5], "status", NpgsqlDbType.Varchar, op.Status);
            AssertParameter(
                command.Parameters[6],
                "committed_at",
                NpgsqlDbType.TimestampTz,
                op.CommittedAt!
            );
            AssertParameter(
                command.Parameters[7],
                "created_at",
                NpgsqlDbType.TimestampTz,
                op.CreatedAt
            );
            AssertParameter(
                command.Parameters[8],
                "updated_at",
                NpgsqlDbType.TimestampTz,
                op.UpdatedAt
            );
            AssertParameter(
                command.Parameters[9],
                "concurrency_version",
                NpgsqlDbType.Bigint,
                op.ConcurrencyVersion
            );
        }

        for (var i = 0; i < 6; i++)
        {
            var command = batch.BatchCommands[6 + i];
            AssertParameterizedInsert(command, "inventory_transaction", expectedTransactionColumns);

            var tx = transactions[i];
            AssertParameter(command.Parameters[0], "id", NpgsqlDbType.Uuid, tx.Id);
            AssertParameter(command.Parameters[1], "user_id", NpgsqlDbType.Uuid, tx.UserId);
            AssertParameter(
                command.Parameters[2],
                "inventory_item_id",
                NpgsqlDbType.Uuid,
                tx.InventoryItemId
            );
            AssertParameter(
                command.Parameters[3],
                "operation_id",
                NpgsqlDbType.Uuid,
                tx.OperationId
            );
            AssertParameter(
                command.Parameters[4],
                "line_number",
                NpgsqlDbType.Integer,
                tx.LineNumber
            );
            AssertParameter(command.Parameters[5], "kind", NpgsqlDbType.Varchar, tx.Kind);
            AssertParameter(
                command.Parameters[6],
                "amount_delta",
                NpgsqlDbType.Numeric,
                tx.AmountDelta
            );
            AssertParameter(
                command.Parameters[7],
                "correction_of_id",
                NpgsqlDbType.Uuid,
                (object?)tx.CorrectionOfId ?? DBNull.Value
            );
            AssertParameter(
                command.Parameters[8],
                "occurred_at",
                NpgsqlDbType.TimestampTz,
                (object?)tx.OccurredAt ?? DBNull.Value
            );
            AssertParameter(command.Parameters[9], "reason", NpgsqlDbType.Text, tx.Reason);
            AssertParameter(
                command.Parameters[10],
                "created_at",
                NpgsqlDbType.TimestampTz,
                tx.CreatedAt
            );
        }
    }

    [Fact]
    public void Batch_preserves_fk_order_nullable_types_and_numeric_precision()
    {
        using var batch = new InventoryHistoryFixtureBatchFactory().CreateBatch();
        Assert.Equal(12, batch.BatchCommands.Count);

        var opIndices = Enumerable
            .Range(0, 6)
            .ToDictionary(i => (Guid)batch.BatchCommands[i].Parameters["id"].Value!);
        var txIndices = Enumerable
            .Range(6, 6)
            .ToDictionary(i => (Guid)batch.BatchCommands[i].Parameters["id"].Value!);

        for (var i = 6; i < 12; i++)
        {
            var cmd = batch.BatchCommands[i];
            Assert.True(opIndices[(Guid)cmd.Parameters["operation_id"].Value!] < i);
            if (cmd.Parameters["correction_of_id"].Value is Guid targetId)
            {
                Assert.True(txIndices[targetId] < i);
            }
        }

        // T1: typed null correction_of_id and occurred_at
        var t1 = batch.BatchCommands[6];
        AssertParameter(
            t1.Parameters["correction_of_id"],
            "correction_of_id",
            NpgsqlDbType.Uuid,
            DBNull.Value
        );
        AssertParameter(
            t1.Parameters["occurred_at"],
            "occurred_at",
            NpgsqlDbType.TimestampTz,
            DBNull.Value
        );
        AssertParameter(t1.Parameters["amount_delta"], "amount_delta", NpgsqlDbType.Numeric, 500m);

        // T2: signed decimal precision and non-null occurred_at
        var t2 = batch.BatchCommands[7];
        AssertParameter(
            t2.Parameters["amount_delta"],
            "amount_delta",
            NpgsqlDbType.Numeric,
            -400.125m
        );
        AssertParameter(
            t2.Parameters["occurred_at"],
            "occurred_at",
            NpgsqlDbType.TimestampTz,
            new DateTimeOffset(2026, 10, 17, 9, 1, 0, TimeSpan.Zero)
        );

        // T3: positive fractional delta and correction_of_id referencing T2
        var t3 = batch.BatchCommands[8];
        AssertParameter(
            t3.Parameters["amount_delta"],
            "amount_delta",
            NpgsqlDbType.Numeric,
            0.125m
        );
        AssertParameter(
            t3.Parameters["correction_of_id"],
            "correction_of_id",
            NpgsqlDbType.Uuid,
            Guid.Parse("0000003b-0000-0000-0000-000000000002")
        );
    }

    [Fact]
    public void Batch_calls_isolate_commands_and_parameters_from_caller_mutation()
    {
        var factory = new InventoryHistoryFixtureBatchFactory();
        using var first = factory.CreateBatch();
        using var second = factory.CreateBatch();

        Assert.NotSame(first, second);
        Assert.Equal(12, first.BatchCommands.Count);
        Assert.Equal(12, second.BatchCommands.Count);

        for (var i = 0; i < 12; i++)
        {
            Assert.NotSame(first.BatchCommands[i], second.BatchCommands[i]);
            Assert.Equal(
                first.BatchCommands[i].Parameters.Count,
                second.BatchCommands[i].Parameters.Count
            );
            for (var p = 0; p < first.BatchCommands[i].Parameters.Count; p++)
            {
                Assert.NotSame(
                    first.BatchCommands[i].Parameters[p],
                    second.BatchCommands[i].Parameters[p]
                );
            }
        }

        var savedOpId = second.BatchCommands[0].Parameters["id"].Value;
        var savedDelta = second.BatchCommands[7].Parameters["amount_delta"].Value;
        first.BatchCommands[0].Parameters["id"].Value = Guid.Empty;
        first.BatchCommands[7].Parameters["amount_delta"].Value = 999m;
        first.BatchCommands.Clear();

        using var third = factory.CreateBatch();
        Assert.Equal(12, third.BatchCommands.Count);
        Assert.Equal(savedOpId, third.BatchCommands[0].Parameters["id"].Value);
        Assert.Equal(savedDelta, third.BatchCommands[7].Parameters["amount_delta"].Value);
    }

    private static void AssertParameterizedInsert(
        NpgsqlBatchCommand command,
        string expectedTable,
        IReadOnlyList<(string Name, NpgsqlDbType DbType)> expectedColumns
    )
    {
        Assert.False(command.AppendErrorBarrier ?? false);
        var sql = Regex.Match(
            command.CommandText,
            @"\A\s*INSERT\s+INTO\s+brew\.([a-z_]+)\s*\(([^)]+)\)\s+VALUES\s*\(([^)]+)\)\s*;?\s*\z",
            RegexOptions.IgnoreCase
        );
        Assert.True(sql.Success, "Expected one parameterized INSERT into a fixed brew table.");
        Assert.Equal(expectedTable, sql.Groups[1].Value);
        Assert.Equal(
            expectedColumns.Select(c => c.Name),
            sql.Groups[2].Value.Split(',').Select(name => name.Trim())
        );
        Assert.Equal(
            expectedColumns.Select(c => "@" + c.Name),
            sql.Groups[3].Value.Split(',').Select(name => name.Trim())
        );
        Assert.Equal(expectedColumns.Count, command.Parameters.Count);

        for (var i = 0; i < expectedColumns.Count; i++)
        {
            Assert.Equal(
                expectedColumns[i].Name,
                command.Parameters[i].ParameterName.TrimStart('@')
            );
            Assert.Equal(expectedColumns[i].DbType, command.Parameters[i].NpgsqlDbType);
        }
    }

    private static void AssertParameter(
        NpgsqlParameter parameter,
        string name,
        NpgsqlDbType type,
        object value
    )
    {
        Assert.Equal(name, parameter.ParameterName.TrimStart('@'));
        Assert.Equal(type, parameter.NpgsqlDbType);
        Assert.Equal(value, parameter.Value);
    }
}
