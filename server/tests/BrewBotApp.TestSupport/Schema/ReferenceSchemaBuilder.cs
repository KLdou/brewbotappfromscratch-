using System.Text.Json;
using System.Text.RegularExpressions;
using Npgsql;

namespace BrewBotApp.TestSupport.Schema;

public static class ReferenceSchemaBuilder
{
    public static string SchemaNameFor(string leaseId)
    {
        if (!Guid.TryParseExact(leaseId, "N", out _))
        {
            throw new ArgumentException(
                "A compact owned lease ID is required for a reference schema.",
                nameof(leaseId)
            );
        }
        var name = "bbref_" + leaseId;
        if (System.Text.Encoding.UTF8.GetByteCount(name) > 63)
        {
            throw new InvalidOperationException(
                "Reference schema name exceeds PostgreSQL's 63-byte limit."
            );
        }
        return name;
    }

    public static async Task CreateAsync(
        NpgsqlDataSource dataSource,
        string leaseId,
        string catalogPath,
        CancellationToken cancellationToken = default
    )
    {
        var schema = SchemaNameFor(leaseId);
        using var catalog = JsonDocument.Parse(
            await File.ReadAllTextAsync(catalogPath, cancellationToken)
        );
        var statements = Render(catalog.RootElement, schema);
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        foreach (var statement in statements)
        {
            await using var command = new NpgsqlCommand(statement, connection, transaction);
            await command.ExecuteNonQueryAsync(cancellationToken);
        }
        await transaction.CommitAsync(cancellationToken);
    }

    public static async Task DropAsync(
        NpgsqlDataSource dataSource,
        string leaseId,
        string catalogPath,
        CancellationToken cancellationToken = default
    )
    {
        var schema = SchemaNameFor(leaseId);
        using var catalog = JsonDocument.Parse(
            await File.ReadAllTextAsync(catalogPath, cancellationToken)
        );
        var tables = catalog.RootElement.GetProperty("tables").EnumerateArray().ToArray();
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        foreach (var table in tables)
        {
            foreach (var fk in table.GetProperty("fks").EnumerateArray())
            {
                var sql =
                    $"ALTER TABLE IF EXISTS {Q(schema)}.{Q(table.GetProperty("name").GetString()!)} DROP CONSTRAINT IF EXISTS {Q(fk.GetProperty("name").GetString()!)}";
                await ExecuteAsync(connection, transaction, sql, cancellationToken);
            }
        }
        foreach (var table in tables.Reverse())
        {
            await ExecuteAsync(
                connection,
                transaction,
                $"DROP TABLE IF EXISTS {Q(schema)}.{Q(table.GetProperty("name").GetString()!)}",
                cancellationToken
            );
        }
        await ExecuteAsync(
            connection,
            transaction,
            $"DROP SCHEMA IF EXISTS {Q(schema)}",
            cancellationToken
        );
        await transaction.CommitAsync(cancellationToken);
    }

    private static List<string> Render(JsonElement catalog, string schema)
    {
        var tables = catalog.GetProperty("tables").EnumerateArray().ToArray();
        var statements = new List<string> { $"CREATE SCHEMA {Q(schema)}" };
        foreach (var table in tables)
        {
            var name = table.GetProperty("name").GetString()!;
            var definitions = new List<string>();
            foreach (var column in table.GetProperty("columns").EnumerateArray())
            {
                var definition =
                    $"{Q(column.GetProperty("name").GetString()!)} {column.GetProperty("type").GetString()}";
                if (column.TryGetProperty("generated", out var generated))
                {
                    definition += $" GENERATED ALWAYS AS ({generated.GetString()}) STORED";
                }
                else if (
                    column.TryGetProperty("default", out var defaultSql)
                    && defaultSql.ValueKind != JsonValueKind.Null
                )
                {
                    definition += $" DEFAULT {defaultSql.GetString()}";
                }
                if (!column.GetProperty("nullable").GetBoolean())
                {
                    definition += " NOT NULL";
                }

                definitions.Add(definition);
            }
            var primary = table
                .GetProperty("pk")
                .EnumerateArray()
                .Select(column => Q(column.GetString()!));
            definitions.Add(
                $"CONSTRAINT {Q(PkName(name))} PRIMARY KEY ({string.Join(", ", primary)})"
            );
            foreach (var unique in table.GetProperty("unique").EnumerateArray())
            {
                var columns = unique
                    .GetProperty("columns")
                    .EnumerateArray()
                    .Select(column => Q(column.GetString()!));
                definitions.Add(
                    $"CONSTRAINT {Q(unique.GetProperty("name").GetString()!)} UNIQUE ({string.Join(", ", columns)})"
                );
            }
            foreach (var check in table.GetProperty("checks").EnumerateArray())
            {
                definitions.Add(
                    $"CONSTRAINT {Q(check.GetProperty("name").GetString()!)} CHECK ({check.GetProperty("expression").GetString()})"
                );
            }
            statements.Add(
                $"CREATE TABLE {Q(schema)}.{Q(name)} (\n  {string.Join(",\n  ", definitions)}\n)"
            );
        }
        foreach (var table in tables)
        {
            foreach (var fk in table.GetProperty("fks").EnumerateArray())
            {
                var columns = fk.GetProperty("columns")
                    .EnumerateArray()
                    .Select(column => Q(column.GetString()!));
                var target = fk.GetProperty("target")
                    .EnumerateArray()
                    .Select(column => Q(column.GetString()!));
                var sql =
                    $"ALTER TABLE {Q(schema)}.{Q(table.GetProperty("name").GetString()!)} ADD CONSTRAINT {Q(fk.GetProperty("name").GetString()!)} "
                    + $"FOREIGN KEY ({string.Join(", ", columns)}) REFERENCES {Q(schema)}.{Q(fk.GetProperty("table").GetString()!)} ({string.Join(", ", target)}) "
                    + $"MATCH {fk.GetProperty("match").GetString()} ON UPDATE {fk.GetProperty("on_update").GetString()} ON DELETE {fk.GetProperty("on_delete").GetString()}";
                if (fk.GetProperty("deferrable").GetBoolean())
                {
                    sql += " DEFERRABLE INITIALLY DEFERRED";
                }
                else
                {
                    sql += " NOT DEFERRABLE INITIALLY IMMEDIATE";
                }

                statements.Add(sql);
            }
        }
        foreach (var table in tables)
        {
            foreach (var index in table.GetProperty("indexes").EnumerateArray())
            {
                var keys = index
                    .GetProperty("keys")
                    .EnumerateArray()
                    .Select(key => RenderIndexKey(key.GetString()!));
                var unique = index.GetProperty("unique").GetBoolean() ? "UNIQUE " : "";
                var sql =
                    $"CREATE {unique}INDEX {Q(index.GetProperty("name").GetString()!)} ON {Q(schema)}.{Q(table.GetProperty("name").GetString()!)} "
                    + $"USING {index.GetProperty("method").GetString()} ({string.Join(", ", keys)})";
                if (
                    index.TryGetProperty("where", out var predicate)
                    && predicate.ValueKind != JsonValueKind.Null
                )
                {
                    sql += " WHERE " + predicate.GetString();
                }

                statements.Add(sql);
            }
        }
        return statements;
    }

    private static string RenderIndexKey(string key)
    {
        if (key.Contains('(') || key.Contains(')'))
        {
            return key;
        }

        var tokens = key.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return Q(tokens[0]) + (tokens.Length > 1 ? " " + string.Join(" ", tokens.Skip(1)) : "");
    }

    private static async Task ExecuteAsync(
        NpgsqlConnection connection,
        NpgsqlTransaction transaction,
        string sql,
        CancellationToken cancellationToken
    )
    {
        await using var command = new NpgsqlCommand(sql, connection, transaction);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private static string PkName(string table)
    {
        var name = "pk_" + table;
        if (System.Text.Encoding.UTF8.GetByteCount(name) <= 63)
        {
            return name;
        }

        return name[..50]
            + "_"
            + Convert
                .ToHexString(
                    System.Security.Cryptography.SHA256.HashData(
                        System.Text.Encoding.UTF8.GetBytes(name)
                    )
                )
                .ToLowerInvariant()[..12];
    }

    private static string Q(string value) =>
        "\"" + value.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"";
}
