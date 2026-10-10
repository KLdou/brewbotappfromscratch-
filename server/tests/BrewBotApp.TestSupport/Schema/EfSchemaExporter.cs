using System.Globalization;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;

namespace BrewBotApp.TestSupport.Schema;

public static class EfSchemaExporter
{
    public static JsonDocument Export(IModel model)
    {
        var entities = model
            .GetEntityTypes()
            .Where(entity => entity.GetSchema() == "brew")
            .OrderBy(entity => entity.GetTableName(), StringComparer.Ordinal)
            .Select(entity =>
            {
                var table = StoreObjectIdentifier.Table(entity.GetTableName()!, entity.GetSchema());
                return new
                {
                    name = entity.GetTableName(),
                    columns = entity
                        .GetProperties()
                        .OrderBy(property => property.GetColumnOrder(table) ?? int.MaxValue)
                        .Select(property => new
                        {
                            name = property.GetColumnName(table),
                            type = property.GetColumnType(),
                            clrType = ClrTypeName(property.ClrType),
                            nullable = property.IsNullable,
                            defaultSql = property.GetDefaultValueSql(),
                            computedSql = property.GetComputedColumnSql(),
                            stored = property.GetIsStored() == true,
                            valueGenerated = property.ValueGenerated.ToString(),
                            valueGenerationReason = GenerationReason(property),
                            sentinel = FormatSentinel(property),
                            concurrencyToken = property.IsConcurrencyToken,
                            order = property.GetColumnOrder(table),
                        }),
                    primaryKey = entity.FindPrimaryKey() is { } primaryKey
                        ? new
                        {
                            name = primaryKey.GetName(),
                            columns = primaryKey.Properties.Select(property =>
                                property.GetColumnName(table)
                            ),
                        }
                        : null,
                    alternateKeys = entity
                        .GetKeys()
                        .Where(key => !key.IsPrimaryKey())
                        .Select(key => new
                        {
                            name = key.GetName(),
                            columns = key.Properties.Select(property =>
                                property.GetColumnName(table)
                            ),
                        })
                        .OrderBy(key => key.name, StringComparer.Ordinal),
                    checks = entity
                        .GetCheckConstraints()
                        .Select(check => new { name = check.Name, sql = check.Sql })
                        .OrderBy(check => check.name, StringComparer.Ordinal),
                    indexes = entity
                        .GetIndexes()
                        .Select(index => new
                        {
                            name = index.GetDatabaseName(),
                            columns = index.Properties.Select(property =>
                                property.GetColumnName(table)
                            ),
                            descending = Descending(index),
                            unique = index.IsUnique,
                            filter = index.GetFilter(),
                            method = index.FindAnnotation("Npgsql:IndexMethod")?.Value?.ToString()
                                ?? "btree",
                        })
                        .OrderBy(index => index.name, StringComparer.Ordinal),
                    relationships = entity
                        .GetForeignKeys()
                        .Select(foreignKey => new
                        {
                            name = foreignKey.GetConstraintName(),
                            columns = foreignKey.Properties.Select(property =>
                                property.GetColumnName(table)
                            ),
                            principalTable = foreignKey.PrincipalEntityType.GetTableName(),
                            principalColumns = foreignKey.PrincipalKey.Properties.Select(property =>
                                property.GetColumnName(
                                    StoreObjectIdentifier.Table(
                                        foreignKey.PrincipalEntityType.GetTableName()!,
                                        foreignKey.PrincipalEntityType.GetSchema()
                                    )
                                )
                            ),
                            principalKeyName = foreignKey.PrincipalKey.GetName(),
                            required = foreignKey.IsRequired,
                            unique = foreignKey.IsUnique,
                            deleteBehavior = foreignKey.DeleteBehavior.ToString(),
                            dependentNavigation = foreignKey.DependentToPrincipal?.Name,
                            principalNavigation = foreignKey.PrincipalToDependent?.Name,
                        })
                        .OrderBy(relationship => relationship.name, StringComparer.Ordinal),
                };
            })
            .ToArray();
        return JsonDocument.Parse(JsonSerializer.Serialize(new { schema = "brew", entities }));
    }

    private static bool[] Descending(IIndex index)
    {
        return index.IsDescending?.ToArray() ?? new bool[index.Properties.Count];
    }

    private static string ClrTypeName(Type type)
    {
        var nullable = Nullable.GetUnderlyingType(type);
        return nullable is null
            ? type.FullName ?? type.Name
            : $"Nullable<{nullable.FullName ?? nullable.Name}>";
    }

    private static string GenerationReason(IProperty property)
    {
        if (property.GetComputedColumnSql() is not null)
        {
            return "DatabaseComputed";
        }

        if (property.GetDefaultValueSql() is not null)
        {
            return "DatabaseDefault";
        }

        if (
            property.IsPrimaryKey()
            && property.ClrType == typeof(Guid)
            && property.DeclaringType.GetTableName() is { } table
            && ApprovedSchemaMappingPolicy.ApplicationAssignedUuidKeys.Contains(table)
        )
        {
            return "ApplicationAssignedUuid";
        }

        if (
            property.ValueGenerated == ValueGenerated.OnAdd
            && property.ClrType == typeof(Guid)
            && property.IsPrimaryKey()
        )
        {
            return "EfClientGeneratedUuid";
        }

        return "None";
    }

    private static object? FormatSentinel(IProperty property)
    {
        var sentinel = property.Sentinel;
        return sentinel switch
        {
            null => null,
            Guid value => value.ToString("D", CultureInfo.InvariantCulture),
            DateOnly value => value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            DateTimeOffset value => value.ToString("O", CultureInfo.InvariantCulture),
            NpgsqlTypes.NpgsqlTsVector value => value.ToString() ?? string.Empty,
            _ => sentinel,
        };
    }
}
