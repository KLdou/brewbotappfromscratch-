using System.Text.Json;
using BrewBotApp.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;

namespace BrewBotApp.Infrastructure.Tests.Mapping;

public sealed class ModelContractTests
{
    private static readonly IReadOnlyDictionary<
        string,
        (string[] ForeignKey, string[] PrincipalKey)
    > reducedForeignKeys = new Dictionary<string, (string[], string[])>(StringComparer.Ordinal)
    {
        ["operation_stock_line/fk_operation_stock_line_user_id_inventory_item_id__a09514e30104"] = (
            ["user_id", "existing_usage_id"],
            ["user_id", "id"]
        ),
        ["usage_ledger_allocation/fk_usage_ledger_allocation_user_id_inventory_item_id_usage_id"] =
            (["user_id", "usage_id"], ["user_id", "id"]),
        ["brew_session/fk_brew_session_user_id_brew_plan_id_plan_revision_id"] = (
            ["user_id", "brew_plan_id"],
            ["user_id", "id"]
        ),
        ["brew_session/fk_brew_session_user_id_id_current_calculation_id"] = (
            ["user_id", "current_calculation_id"],
            ["user_id", "id"]
        ),
        [
            "calculation_usage_input/fk_calculation_usage_input_user_id_brew_session_id_409b50a1ad75"
        ] = (["user_id", "calculation_id"], ["user_id", "id"]),
        [
            "calculation_measurement_input/fk_calculation_measurement_input_user_id_brew_sess_76228d82ca43"
        ] = (["user_id", "calculation_id"], ["user_id", "id"]),
    };

    [Fact]
    public void Model_matches_the_physical_table_and_column_inventory()
    {
        var catalog = LoadCatalog();
        using var context = new BrewBotDbContext(
            new DbContextOptionsBuilder<BrewBotDbContext>()
                .UseNpgsql("Host=localhost;Database=model_only;Username=unused;Password=unused")
                .Options
        );
        var entities = context.Model.GetEntityTypes().Where(e => e.GetSchema() == "brew").ToArray();
        Assert.Equal(catalog.RootElement.GetProperty("tables").GetArrayLength(), entities.Length);
        foreach (var table in catalog.RootElement.GetProperty("tables").EnumerateArray())
        {
            var entity = Assert.Single(
                entities,
                e => e.GetTableName() == table.GetProperty("name").GetString()
            );
            var store = StoreObjectIdentifier.Table(entity.GetTableName()!, entity.GetSchema());
            var expected = table
                .GetProperty("columns")
                .EnumerateArray()
                .Select(c => c.GetProperty("name").GetString())
                .Order()
                .ToArray();
            var actual = entity
                .GetProperties()
                .Select(p => p.GetColumnName(store))
                .Order()
                .ToArray();
            Assert.True(
                expected.SequenceEqual(actual),
                $"Column mismatch for {table.GetProperty("name").GetString()}: expected [{string.Join(",", expected)}], actual [{string.Join(",", actual)}]"
            );
            Assert.DoesNotContain(entity.GetProperties(), p => p.IsShadowProperty());
        }
    }

    [Fact]
    public void Model_has_a_navigation_for_each_declared_physical_foreign_key()
    {
        var catalog = LoadCatalog();
        using var context = new BrewBotDbContext(
            new DbContextOptionsBuilder<BrewBotDbContext>()
                .UseNpgsql("Host=localhost;Database=model_only;Username=unused;Password=unused")
                .Options
        );
        var manifest = LoadManifest();
        var expected = manifest.RootElement.GetProperty("runtimeRelationshipCount").GetInt32();
        var actual = context
            .Model.GetEntityTypes()
            .Where(e => e.GetSchema() == "brew")
            .Sum(e => e.GetForeignKeys().Count());
        Assert.Equal(expected, actual);
        var physical = catalog
            .RootElement.GetProperty("tables")
            .EnumerateArray()
            .Sum(t => t.GetProperty("fks").GetArrayLength());
        Assert.Equal(
            physical,
            manifest.RootElement.GetProperty("physicalForeignKeyCount").GetInt32()
        );
        Assert.Equal(physical, manifest.RootElement.GetProperty("relationships").GetArrayLength());
    }

    [Fact]
    public void Model_preserves_exact_column_types_defaults_keys_checks_and_declared_indexes()
    {
        var catalog = LoadCatalog();
        var manifest = LoadManifest();
        using var context = new BrewBotDbContext(
            new DbContextOptionsBuilder<BrewBotDbContext>()
                .UseNpgsql("Host=localhost;Database=model_only;Username=unused;Password=unused")
                .Options
        );
        var model = context.GetService<IDesignTimeModel>().Model;
        var physicalOnly = manifest
            .RootElement.GetProperty("physicalOnlyIndexes")
            .EnumerateArray()
            .Select(index =>
                $"{index.GetProperty("table").GetString()}:{index.GetProperty("name").GetString()}"
            )
            .ToHashSet(StringComparer.Ordinal);
        foreach (var table in catalog.RootElement.GetProperty("tables").EnumerateArray())
        {
            var name = table.GetProperty("name").GetString()!;
            var entity = Assert.Single(model.GetEntityTypes(), e => e.GetTableName() == name);
            var store = StoreObjectIdentifier.Table(name, "brew");
            foreach (var column in table.GetProperty("columns").EnumerateArray())
            {
                var columnName = column.GetProperty("name").GetString()!;
                var property = Assert.Single(
                    entity.GetProperties(),
                    p => p.GetColumnName(store) == columnName
                );
                Assert.True(
                    column.GetProperty("nullable").GetBoolean() == property.IsNullable,
                    $"Nullability mismatch at {name}.{columnName}: catalog={column.GetProperty("nullable").GetBoolean()}, EF={property.IsNullable}, FKs=[{string.Join(";", property.GetContainingForeignKeys().Select(fk => $"{fk.GetConstraintName()} required={fk.IsRequired} props={string.Join(",", fk.Properties.Select(p => p.Name))}"))}], Keys=[{string.Join(";", entity.GetKeys().Where(key => key.Properties.Contains(property)).Select(key => string.Join(",", key.Properties.Select(p => p.Name))))}]"
                );
                Assert.Equal(
                    ExpectedStoreType(column.GetProperty("type").GetString()!),
                    property.GetColumnType(),
                    ignoreCase: true
                );
                Assert.Equal(
                    column.GetProperty("default").ValueKind == JsonValueKind.Null
                        ? null
                        : column.GetProperty("default").GetString(),
                    property.GetDefaultValueSql()
                );
                var generated = column.TryGetProperty("generated", out var generatedElement)
                    ? generatedElement.GetString()
                    : null;
                Assert.Equal(generated, property.GetComputedColumnSql());
                Assert.Equal(
                    columnName == "concurrency_version"
                        && table.GetProperty("mutable").GetBoolean(),
                    property.IsConcurrencyToken
                );
                Assert.Equal(
                    table
                        .GetProperty("columns")
                        .EnumerateArray()
                        .ToArray()
                        .ToList()
                        .FindIndex(c => c.GetProperty("name").GetString() == columnName),
                    property.GetColumnOrder(store)
                );
            }

            var expectedPrimaryKey = table
                .GetProperty("pk")
                .EnumerateArray()
                .Select(p => p.GetString())
                .ToArray();
            var actualPrimaryKey = entity
                .FindPrimaryKey()!
                .Properties.Select(p => p.GetColumnName(store))
                .ToArray();
            Assert.Equal(expectedPrimaryKey, actualPrimaryKey);
            var expectedChecks = table
                .GetProperty("checks")
                .EnumerateArray()
                .Select(c =>
                    $"{c.GetProperty("name").GetString()}:{c.GetProperty("expression").GetString()}"
                )
                .Order()
                .ToArray();
            var actualChecks = entity
                .GetCheckConstraints()
                .Select(c => $"{c.Name}:{c.Sql}")
                .Order()
                .ToArray();
            Assert.Equal(expectedChecks, actualChecks);

            var alternateKeyColumns = manifest
                .RootElement.GetProperty("relationships")
                .EnumerateArray()
                .Where(row =>
                    row.GetProperty("principal").GetString() == name
                    && string.IsNullOrEmpty(row.GetProperty("alias_of").GetString())
                )
                .Select(row =>
                    string.Join(
                        "|",
                        row.GetProperty("runtime_pk")
                            .EnumerateArray()
                            .Select(column => column.GetString())
                    )
                )
                .ToHashSet(StringComparer.Ordinal);
            var expectedIndexes = table
                .GetProperty("unique")
                .EnumerateArray()
                .Where(unique =>
                    !alternateKeyColumns.Contains(
                        string.Join(
                            "|",
                            unique
                                .GetProperty("columns")
                                .EnumerateArray()
                                .Select(column => column.GetString())
                        )
                    )
                )
                .Select(u => u.GetProperty("name").GetString()!)
                .Concat(
                    table
                        .GetProperty("indexes")
                        .EnumerateArray()
                        .Where(i =>
                            !physicalOnly.Contains($"{name}:{i.GetProperty("name").GetString()}")
                        )
                        .Select(i => i.GetProperty("name").GetString()!)
                )
                .Order()
                .ToArray();
            var actualIndexes = entity
                .GetIndexes()
                .Select(i => i.GetDatabaseName()!)
                .Order()
                .ToArray();
            Assert.Equal(expectedIndexes, actualIndexes);
        }
    }

    [Fact]
    public void Model_relationships_match_the_explicit_runtime_mapping_manifest()
    {
        var manifest = LoadManifest();
        using var context = new BrewBotDbContext(
            new DbContextOptionsBuilder<BrewBotDbContext>()
                .UseNpgsql("Host=localhost;Database=model_only;Username=unused;Password=unused")
                .Options
        );
        var model = context.GetService<IDesignTimeModel>().Model;
        using var efExport = BrewBotApp.TestSupport.Schema.EfSchemaExporter.Export(model);
        var exportedEntities = efExport
            .RootElement.GetProperty("entities")
            .EnumerateArray()
            .ToArray();
        Assert.Equal(74, exportedEntities.Length);
        Assert.Equal(
            1096,
            exportedEntities.Sum(entity => entity.GetProperty("columns").GetArrayLength())
        );
        Assert.Equal(
            233,
            exportedEntities.Sum(entity => entity.GetProperty("relationships").GetArrayLength())
        );
        Assert.Equal(
            243,
            exportedEntities.Sum(entity => entity.GetProperty("indexes").GetArrayLength())
        );
        var relationships = manifest
            .RootElement.GetProperty("relationships")
            .EnumerateArray()
            .ToArray();
        var runtime = relationships
            .GroupBy(row => row.GetProperty("relationship_id").GetString())
            .Select(group =>
                group.First(row => string.IsNullOrEmpty(row.GetProperty("alias_of").GetString()))
            )
            .ToArray();
        Assert.Equal(74, model.GetEntityTypes().Count(entity => entity.GetSchema() == "brew"));
        Assert.Equal(233, runtime.Length);
        Assert.Equal(
            50,
            model
                .GetEntityTypes()
                .Where(entity => entity.GetSchema() == "brew")
                .Sum(entity => entity.GetKeys().Count(key => !key.IsPrimaryKey()))
        );

        foreach (var mapping in runtime)
        {
            var dependentName = mapping.GetProperty("dependent").GetString()!;
            var principalName = mapping.GetProperty("principal").GetString()!;
            var dependent = Assert.Single(
                model.GetEntityTypes(),
                entity => entity.GetTableName() == dependentName
            );
            var principal = Assert.Single(
                model.GetEntityTypes(),
                entity => entity.GetTableName() == principalName
            );
            var expectedFk = mapping
                .GetProperty("runtime_fk")
                .EnumerateArray()
                .Select(column => column.GetString())
                .ToArray();
            var expectedPrincipal = mapping
                .GetProperty("runtime_pk")
                .EnumerateArray()
                .Select(column => column.GetString())
                .ToArray();
            var expectedDependentNavigation = mapping
                .GetProperty("dependent_navigation")
                .GetString();
            var expectedPrincipalNavigation = mapping
                .GetProperty("principal_navigation")
                .GetString();
            var foreignKey = Assert.Single(
                dependent.GetForeignKeys(),
                candidate =>
                    candidate.PrincipalEntityType == principal
                    && candidate
                        .Properties.Select(property =>
                            property.GetColumnName(
                                StoreObjectIdentifier.Table(dependentName, "brew")
                            )
                        )
                        .SequenceEqual(expectedFk)
            );
            Assert.Equal(
                expectedPrincipal,
                foreignKey.PrincipalKey.Properties.Select(property =>
                    property.GetColumnName(StoreObjectIdentifier.Table(principalName, "brew"))
                )
            );
            Assert.Equal(expectedDependentNavigation, foreignKey.DependentToPrincipal?.Name);
            Assert.Equal(expectedPrincipalNavigation, foreignKey.PrincipalToDependent?.Name);
            Assert.Equal(
                mapping.GetProperty("inverse_cardinality").GetString() == "one",
                foreignKey.IsUnique
            );
            Assert.Equal(mapping.GetProperty("optional").GetBoolean(), !foreignKey.IsRequired);
        }
    }

    [Fact]
    public void Model_alternate_keys_keep_the_exact_source_unique_names_and_tuples()
    {
        using var catalog = LoadCatalog();
        using var context = new BrewBotDbContext(
            new DbContextOptionsBuilder<BrewBotDbContext>()
                .UseNpgsql("Host=localhost;Database=model_only;Username=unused;Password=unused")
                .Options
        );
        var tables = catalog.RootElement.GetProperty("tables").EnumerateArray().ToArray();
        var byName = tables.ToDictionary(
            table => table.GetProperty("name").GetString()!,
            StringComparer.Ordinal
        );
        var expected = new HashSet<string>(StringComparer.Ordinal);
        foreach (var dependent in tables)
        {
            var dependentName = dependent.GetProperty("name").GetString()!;
            foreach (var foreignKey in dependent.GetProperty("fks").EnumerateArray())
            {
                var foreignKeyName = foreignKey.GetProperty("name").GetString()!;
                var principalName = foreignKey.GetProperty("table").GetString()!;
                var principal = byName[principalName];
                var policyKey = $"{dependentName}/{foreignKeyName}";
                var principalColumns = reducedForeignKeys.TryGetValue(policyKey, out var reduced)
                    ? reduced.PrincipalKey
                    : foreignKey
                        .GetProperty("target")
                        .EnumerateArray()
                        .Select(column => column.GetString()!)
                        .ToArray();
                if (
                    principalColumns.SequenceEqual(
                        principal
                            .GetProperty("pk")
                            .EnumerateArray()
                            .Select(column => column.GetString())
                    )
                )
                {
                    continue;
                }

                var unique = Assert.Single(
                    principal.GetProperty("unique").EnumerateArray(),
                    constraint =>
                        constraint
                            .GetProperty("columns")
                            .EnumerateArray()
                            .Select(column => column.GetString())
                            .SequenceEqual(principalColumns)
                );
                Assert.All(
                    principalColumns,
                    column =>
                        Assert.False(
                            Assert
                                .Single(
                                    principal.GetProperty("columns").EnumerateArray(),
                                    item => item.GetProperty("name").GetString() == column
                                )
                                .GetProperty("nullable")
                                .GetBoolean()
                        )
                );
                expected.Add(
                    $"{principalName}:{unique.GetProperty("name").GetString()}:{string.Join(",", principalColumns)}"
                );
            }
        }

        var actual = context
            .GetService<IDesignTimeModel>()
            .Model.GetEntityTypes()
            .Where(entity => entity.GetSchema() == "brew")
            .SelectMany(entity =>
                entity
                    .GetKeys()
                    .Where(key => !key.IsPrimaryKey())
                    .Select(key =>
                        $"{entity.GetTableName()}:{key.GetName()}:{string.Join(",", key.Properties.Select(property => property.GetColumnName(StoreObjectIdentifier.Table(entity.GetTableName()!, "brew"))))}"
                    )
            )
            .ToHashSet(StringComparer.Ordinal);
        Assert.Equal(expected.Order(StringComparer.Ordinal), actual.Order(StringComparer.Ordinal));
        Assert.Equal(50, expected.Count);
    }

    [Fact]
    public void Generated_boolean_properties_match_true_database_default_sentinels()
    {
        using var catalog = LoadCatalog();
        using var context = new BrewBotDbContext(
            new DbContextOptionsBuilder<BrewBotDbContext>()
                .UseNpgsql("Host=localhost;Database=model_only;Username=unused;Password=unused")
                .Options
        );
        var model = context.GetService<IDesignTimeModel>().Model;
        foreach (var table in catalog.RootElement.GetProperty("tables").EnumerateArray())
        {
            var entity = Assert.Single(
                model.GetEntityTypes(),
                candidate => candidate.GetTableName() == table.GetProperty("name").GetString()
            );
            foreach (
                var column in table
                    .GetProperty("columns")
                    .EnumerateArray()
                    .Where(column =>
                        column.GetProperty("type").GetString() == "boolean"
                        && column.GetProperty("default").GetString() == "true"
                    )
            )
            {
                var property = Assert.Single(
                    entity.GetProperties(),
                    candidate =>
                        candidate.GetColumnName(
                            StoreObjectIdentifier.Table(entity.GetTableName()!, "brew")
                        ) == column.GetProperty("name").GetString()
                );
                var instance = Activator.CreateInstance(entity.ClrType)!;
                Assert.Equal(true, property.PropertyInfo!.GetValue(instance));
                Assert.Equal(true, property.Sentinel);
            }
        }
    }

    private static string ExpectedStoreType(string sqlType)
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
            "uuid" => "uuid",
            "bigint" => "bigint",
            "integer" => "integer",
            "boolean" => "boolean",
            "date" => "date",
            "timestamptz" => "timestamp with time zone",
            "text" => "text",
            "text[]" => "text[]",
            "bytea" => "bytea",
            "jsonb" => "jsonb",
            "tsvector" => "tsvector",
            _ => lower,
        };
    }

    private static JsonDocument LoadCatalog()
    {
        var path = Path.GetFullPath(
            Path.Combine(
                AppContext.BaseDirectory,
                "../../../../../../docs/architecture/schema/catalog.json"
            )
        );
        return JsonDocument.Parse(File.ReadAllText(path));
    }

    private static JsonDocument LoadManifest()
    {
        var path = Path.GetFullPath(
            Path.Combine(
                AppContext.BaseDirectory,
                "../../../../../../server/src/BrewBotApp.Infrastructure/Persistence/navigation-manifest.json"
            )
        );
        return JsonDocument.Parse(File.ReadAllText(path));
    }
}
