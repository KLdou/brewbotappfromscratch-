using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using BrewBotApp.TestSupport.Schema;
using Microsoft.EntityFrameworkCore.Metadata;

namespace BrewBotApp.TestSupport.Schema;

public sealed record EfSourceSchemaComparison(
    JsonDocument Expected,
    JsonDocument Actual,
    IReadOnlyList<string> Differences
);

public static class EfSourceSchemaContract
{
    public static EfSourceSchemaComparison Compare(
        string catalogPath,
        string manifestPath,
        IModel model
    )
    {
        using var catalog = JsonDocument.Parse(File.ReadAllText(catalogPath));
        using var manifest = JsonDocument.Parse(File.ReadAllText(manifestPath));
        var policyErrors = ApprovedSchemaMappingPolicy
            .ValidateManifest(catalog.RootElement, manifest.RootElement)
            .ToList();
        var expected = BuildExpected(catalog.RootElement, manifest.RootElement, policyErrors);
        var actual = EfSchemaExporter.Export(model);
        var differences = policyErrors
            .Concat(SchemaJsonComparer.Compare(expected.RootElement, actual.RootElement))
            .ToArray();
        return new EfSourceSchemaComparison(expected, actual, differences);
    }

    public static JsonDocument BuildExpected(
        JsonElement catalog,
        JsonElement manifest,
        List<string>? policyErrors = null
    )
    {
        policyErrors ??= [];
        policyErrors.AddRange(ApprovedSchemaMappingPolicy.ValidateManifest(catalog, manifest));
        var tables = catalog.GetProperty("tables").EnumerateArray().ToArray();
        var tableByName = tables.ToDictionary(
            table => table.GetProperty("name").GetString()!,
            StringComparer.Ordinal
        );
        var relationships = manifest.GetProperty("relationships").EnumerateArray().ToArray();
        var entities = tables
            .OrderBy(table => table.GetProperty("name").GetString(), StringComparer.Ordinal)
            .Select(table => BuildEntity(table, tableByName, relationships, policyErrors))
            .ToArray();
        return JsonDocument.Parse(
            JsonSerializer.Serialize(
                new { schema = catalog.GetProperty("schema").GetString(), entities }
            )
        );
    }

    private static object BuildEntity(
        JsonElement table,
        IReadOnlyDictionary<string, JsonElement> tables,
        JsonElement[] manifestRelationships,
        List<string> errors
    )
    {
        var name = table.GetProperty("name").GetString()!;
        var physicalColumns = table.GetProperty("columns").EnumerateArray().ToArray();
        var primaryColumns = ApprovedSchemaMappingPolicy.Strings(table.GetProperty("pk"));
        var sourceUnique = table.GetProperty("unique").EnumerateArray().ToArray();
        var selectedAlternateKeys = new Dictionary<
            string,
            (string Name, IReadOnlyList<string> Columns)
        >(StringComparer.Ordinal);

        foreach (
            var (dependent, foreignKey) in tables.SelectMany(pair =>
                pair.Value.GetProperty("fks")
                    .EnumerateArray()
                    .Select(fk => (Dependent: pair.Key, ForeignKey: fk))
            )
        )
        {
            if (foreignKey.GetProperty("table").GetString() != name)
            {
                continue;
            }

            var reduced = ApprovedSchemaMappingPolicy.ReducedForeignKeys.SingleOrDefault(policy =>
                policy.Dependent == dependent
                && policy.Constraint == foreignKey.GetProperty("name").GetString()
            );
            var principalColumns =
                reduced?.PrincipalColumns
                ?? ApprovedSchemaMappingPolicy.Strings(foreignKey.GetProperty("target"));
            if (principalColumns.SequenceEqual(primaryColumns))
            {
                continue;
            }

            var candidates = sourceUnique
                .Where(unique =>
                    ApprovedSchemaMappingPolicy
                        .Strings(unique.GetProperty("columns"))
                        .SequenceEqual(principalColumns)
                )
                .ToArray();
            if (candidates.Length != 1)
            {
                errors.Add(
                    $"source.{name}.alternateKey({string.Join(',', principalColumns)}): expected one named UNIQUE, found {candidates.Length}"
                );
                continue;
            }
            var candidate = candidates[0];
            selectedAlternateKeys[candidate.GetProperty("name").GetString()!] = (
                candidate.GetProperty("name").GetString()!,
                principalColumns
            );
        }

        var columns = physicalColumns
            .Select(
                (column, index) =>
                {
                    var columnName = column.GetProperty("name").GetString()!;
                    var sqlType = column.GetProperty("type").GetString()!;
                    var isNullable = column.GetProperty("nullable").GetBoolean();
                    var defaultSql = NullOrString(column.GetProperty("default"));
                    var computedSql = column.TryGetProperty("generated", out var generated)
                        ? NullOrString(generated)
                        : null;
                    var stored = computedSql is not null;
                    var applicationAssignedUuid =
                        sqlType == "uuid"
                        && primaryColumns.SequenceEqual([columnName])
                        && ApprovedSchemaMappingPolicy.ApplicationAssignedUuidKeys.Contains(name);
                    var valueGenerated =
                        computedSql is not null ? "OnAddOrUpdate"
                        : defaultSql is not null
                        || (
                            sqlType == "uuid"
                            && primaryColumns.SequenceEqual([columnName])
                            && !applicationAssignedUuid
                        )
                            ? "OnAdd"
                        : "Never";
                    var generationReason =
                        computedSql is not null ? "DatabaseComputed"
                        : defaultSql is not null ? "DatabaseDefault"
                        : applicationAssignedUuid ? "ApplicationAssignedUuid"
                        : valueGenerated == "OnAdd" ? "EfClientGeneratedUuid"
                        : "None";
                    return new
                    {
                        name = columnName,
                        type = EfStoreType(sqlType),
                        clrType = EfClrType(sqlType, isNullable),
                        nullable = isNullable,
                        defaultSql,
                        computedSql,
                        stored,
                        valueGenerated,
                        valueGenerationReason = generationReason,
                        sentinel = SourceSentinel(sqlType, isNullable, defaultSql),
                        concurrencyToken = columnName == "concurrency_version"
                            && table.GetProperty("mutable").GetBoolean(),
                        order = index,
                    };
                }
            )
            .ToArray();

        var primaryKey = new { name = PrimaryKeyName(name), columns = primaryColumns };
        var alternateKeys = selectedAlternateKeys
            .Values.OrderBy(key => key.Name, StringComparer.Ordinal)
            .Select(key => new { name = key.Name, columns = key.Columns })
            .ToArray();
        var checks = table
            .GetProperty("checks")
            .EnumerateArray()
            .Select(check => new
            {
                name = check.GetProperty("name").GetString(),
                sql = check.GetProperty("expression").GetString(),
            })
            .OrderBy(check => check.name, StringComparer.Ordinal)
            .ToArray();

        var selectedNames = selectedAlternateKeys.Keys.ToHashSet(StringComparer.Ordinal);
        var indexes = new List<object>();
        foreach (
            var unique in sourceUnique.Where(unique =>
                !selectedNames.Contains(unique.GetProperty("name").GetString()!)
            )
        )
        {
            indexes.Add(
                new
                {
                    name = unique.GetProperty("name").GetString(),
                    columns = ApprovedSchemaMappingPolicy.Strings(unique.GetProperty("columns")),
                    descending = ApprovedSchemaMappingPolicy
                        .Strings(unique.GetProperty("columns"))
                        .Select(_ => false)
                        .ToArray(),
                    unique = true,
                    filter = (string?)null,
                    method = "btree",
                }
            );
        }
        foreach (var index in table.GetProperty("indexes").EnumerateArray())
        {
            var keys = ApprovedSchemaMappingPolicy.Strings(index.GetProperty("keys"));
            var allowlisted = ApprovedSchemaMappingPolicy.PhysicalOnlyIndexes.Any(policy =>
                policy.Table == name && policy.Name == index.GetProperty("name").GetString()
            );
            if (allowlisted)
            {
                continue;
            }

            if (
                keys.Any(key =>
                    key.Contains('(')
                    || key.Split(' ', StringSplitOptions.RemoveEmptyEntries)
                        .Skip(1)
                        .Any(token => token.EndsWith("_ops", StringComparison.OrdinalIgnoreCase))
                )
            )
            {
                errors.Add(
                    $"source.index[{name}/{index.GetProperty("name").GetString()}]: unsupported expression/opclass key was not allowlisted"
                );
                continue;
            }
            indexes.Add(
                new
                {
                    name = index.GetProperty("name").GetString(),
                    columns = keys.Select(ApprovedSchemaMappingPolicy.FirstIndexToken).ToArray(),
                    descending = keys.Select(key =>
                            key.Split(' ', StringSplitOptions.RemoveEmptyEntries)
                                .Skip(1)
                                .FirstOrDefault() == "DESC"
                        )
                        .ToArray(),
                    unique = index.GetProperty("unique").GetBoolean(),
                    filter = NullOrString(index.GetProperty("where")),
                    method = index.GetProperty("method").GetString(),
                }
            );
        }

        var runtimeRows = manifestRelationships
            .Where(row =>
                row.GetProperty("dependent").GetString() == name
                && string.IsNullOrEmpty(row.GetProperty("alias_of").GetString())
            )
            .ToArray();
        var modelRelationships = runtimeRows
            .Select(row =>
            {
                var principalName = row.GetProperty("principal").GetString()!;
                var principalTable = tables[principalName];
                var physical = row.GetProperty("physical");
                var runtimePk = ApprovedSchemaMappingPolicy.Strings(row.GetProperty("runtime_pk"));
                var principalKeyName = runtimePk.SequenceEqual(
                    ApprovedSchemaMappingPolicy.Strings(principalTable.GetProperty("pk"))
                )
                    ? PrimaryKeyName(principalName)
                    : principalTable
                        .GetProperty("unique")
                        .EnumerateArray()
                        .Single(unique =>
                            ApprovedSchemaMappingPolicy
                                .Strings(unique.GetProperty("columns"))
                                .SequenceEqual(runtimePk)
                        )
                        .GetProperty("name")
                        .GetString();
                return new
                {
                    name = physical.GetProperty("name").GetString(),
                    columns = ApprovedSchemaMappingPolicy.Strings(row.GetProperty("runtime_fk")),
                    principalTable = principalName,
                    principalColumns = runtimePk,
                    principalKeyName,
                    required = !row.GetProperty("optional").GetBoolean(),
                    unique = row.GetProperty("inverse_cardinality").GetString() == "one",
                    deleteBehavior = DeleteBehavior(physical.GetProperty("on_delete").GetString()!),
                    dependentNavigation = row.GetProperty("dependent_navigation").GetString(),
                    principalNavigation = row.GetProperty("principal_navigation").GetString(),
                };
            })
            .OrderBy(relationship => relationship.name, StringComparer.Ordinal)
            .ToArray();

        return new
        {
            name,
            columns,
            primaryKey,
            alternateKeys,
            checks,
            indexes = indexes.OrderBy(index => GetName(index), StringComparer.Ordinal),
            relationships = modelRelationships,
        };
    }

    private static string? GetName(object index) =>
        index.GetType().GetProperty("name")?.GetValue(index)?.ToString();

    private static string? NullOrString(JsonElement value) =>
        value.ValueKind == JsonValueKind.Null ? null : value.GetString();

    private static string EfStoreType(string sqlType)
    {
        var lower = sqlType.ToLowerInvariant();
        if (lower.StartsWith("varchar(", StringComparison.Ordinal))
        {
            return "character varying" + lower[7..];
        }

        if (lower.StartsWith("char(", StringComparison.Ordinal))
        {
            return "character" + lower[4..];
        }

        return lower switch
        {
            "timestamptz" => "timestamp with time zone",
            _ => lower,
        };
    }

    private static string EfClrType(string sqlType, bool nullable)
    {
        var type = sqlType.ToLowerInvariant() switch
        {
            "uuid" => "System.Guid",
            "boolean" => "System.Boolean",
            "bigint" => "System.Int64",
            "integer" => "System.Int32",
            "date" => "System.DateOnly",
            "timestamptz" => "System.DateTimeOffset",
            "bytea" => "System.Byte[]",
            "text[]" => "System.String[]",
            "jsonb" => "System.Text.Json.JsonDocument",
            "tsvector" => "NpgsqlTypes.NpgsqlTsVector",
            _ when sqlType.StartsWith("numeric", StringComparison.OrdinalIgnoreCase) =>
                "System.Decimal",
            _ => "System.String",
        };
        var valueType =
            type
            is "System.Guid"
                or "System.Boolean"
                or "System.Int64"
                or "System.Int32"
                or "System.DateOnly"
                or "System.DateTimeOffset"
                or "System.Decimal";
        return nullable && valueType ? $"Nullable<{type}>" : type;
    }

    private static object? SourceSentinel(string sqlType, bool nullable, string? defaultSql)
    {
        if (nullable)
        {
            return null;
        }

        if (sqlType == "boolean")
        {
            return defaultSql == "true";
        }

        if (sqlType == "uuid")
        {
            return Guid.Empty.ToString("D", CultureInfo.InvariantCulture);
        }

        if (sqlType == "bigint")
        {
            return 0L;
        }

        if (sqlType == "integer")
        {
            return 0;
        }

        if (sqlType.StartsWith("numeric", StringComparison.OrdinalIgnoreCase))
        {
            return 0m;
        }

        if (sqlType == "date")
        {
            return DateOnly.MinValue.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        }

        if (sqlType == "timestamptz")
        {
            return DateTimeOffset.MinValue.ToString("O", CultureInfo.InvariantCulture);
        }

        return null;
    }

    private static string PrimaryKeyName(string table)
    {
        var name = "pk_" + table;
        if (Encoding.UTF8.GetByteCount(name) <= 63)
        {
            return name;
        }

        return name[..50]
            + "_"
            + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(name))).ToLowerInvariant()[
                ..12
            ];
    }

    private static string DeleteBehavior(string action) =>
        action.ToUpperInvariant() switch
        {
            "CASCADE" => "Cascade",
            "RESTRICT" => "Restrict",
            "SET NULL" => "SetNull",
            _ => "NoAction",
        };
}
