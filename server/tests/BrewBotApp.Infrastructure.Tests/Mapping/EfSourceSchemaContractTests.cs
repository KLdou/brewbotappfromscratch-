using System.Text.Json.Nodes;
using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.TestSupport.Schema;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Metadata.Conventions;
using Microsoft.EntityFrameworkCore.Metadata.Conventions.Infrastructure;

namespace BrewBotApp.Infrastructure.Tests.Mapping;

public sealed class EfSourceSchemaContractTests
{
    [Fact]
    public void Complete_ef_model_matches_catalog_under_fixed_mapping_policy()
    {
        using var context = CreateContext();
        var comparison = EfSourceSchemaContract.Compare(
            CatalogPath(),
            ManifestPath(),
            context.GetService<IDesignTimeModel>().Model
        );
        Assert.True(
            comparison.Differences.Count == 0,
            string.Join(Environment.NewLine, comparison.Differences)
        );
    }

    [Fact]
    public void Source_contract_rejects_manifest_tuple_outside_fixed_nullable_key_exceptions()
    {
        using var context = CreateContext();
        var node = JsonNode.Parse(File.ReadAllText(ManifestPath()))!;
        var mapping = node["relationships"]!
            .AsArray()
            .Single(row =>
                row!["dependent"]!.GetValue<string>() == "operation_stock_line"
                && row["physical"]!["name"]!.GetValue<string>()
                    == "fk_operation_stock_line_user_id_inventory_item_id__a09514e30104"
            );
        mapping!["runtime_fk"]![0] = "unapproved_column";
        var tempPath = Path.Combine(
            Path.GetTempPath(),
            $"brewbot-manifest-{Guid.NewGuid():N}.json"
        );
        try
        {
            File.WriteAllText(tempPath, node.ToJsonString());
            var comparison = EfSourceSchemaContract.Compare(
                CatalogPath(),
                tempPath,
                context.GetService<IDesignTimeModel>().Model
            );
            Assert.Contains(
                comparison.Differences,
                difference =>
                    difference.Contains(
                        "manifest.relationships[operation_stock_line/fk_operation_stock_line_user_id_inventory_item_id__a09514e30104].runtime_fk",
                        StringComparison.Ordinal
                    )
            );
        }
        finally
        {
            if (File.Exists(tempPath))
            {
                File.Delete(tempPath);
            }
        }
    }

    [Fact]
    public void Source_contract_reports_specific_ef_index_key_and_value_generation_mutations()
    {
        using var context = CreateContext();
        var modelBuilder = new ModelBuilder(
            context.GetService<IConventionSetBuilder>().CreateConventionSet()
        );
        modelBuilder.HasDefaultSchema("brew");
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(BrewBotDbContext).Assembly);
        foreach (var entity in modelBuilder.Model.GetEntityTypes())
        {
            foreach (
                var index in entity
                    .GetIndexes()
                    .Where(index =>
                        index.GetDatabaseName() is null
                        || index.GetDatabaseName()!.StartsWith("IX_", StringComparison.Ordinal)
                    )
                    .ToArray()
            )
            {
                entity.RemoveIndex(index);
            }
        }
        var model = modelBuilder.Model;
        var equipment = model
            .GetEntityTypes()
            .Single(entity => entity.GetTableName() == "equipment");
        var historyIndex = equipment
            .GetIndexes()
            .Single(index => index.GetDatabaseName() == "ix_equipment_viewer");
        historyIndex.SetFilter("archived_at IS NOT NULL");
        var equipmentKey = equipment.GetKeys().Single(key => !key.IsPrimaryKey());
        equipmentKey.SetName("uq_wrong_runtime_name");
        var recipe = model.GetEntityTypes().Single(entity => entity.GetTableName() == "recipe");
        ((IConventionProperty)recipe.FindProperty("Id")!).SetValueGenerated(
            ValueGenerated.OnAdd,
            fromDataAnnotation: true
        );

        var comparison = EfSourceSchemaContract.Compare(
            CatalogPath(),
            ManifestPath(),
            (IModel)model
        );
        Assert.Contains(
            comparison.Differences,
            difference =>
                difference.Contains(
                    "$.entities[equipment].indexes[ix_equipment_viewer].filter",
                    StringComparison.Ordinal
                )
        );
        Assert.Contains(
            comparison.Differences,
            difference =>
                difference.Contains(
                    "$.entities[equipment].alternateKeys[uq_equipment_owner]: missing metadata",
                    StringComparison.Ordinal
                )
        );
        Assert.Contains(
            comparison.Differences,
            difference =>
                difference.Contains(
                    "$.entities[equipment].alternateKeys[uq_wrong_runtime_name]: unexpected metadata",
                    StringComparison.Ordinal
                )
        );
        Assert.Contains(
            comparison.Differences,
            difference =>
                difference.Contains(
                    "$.entities[recipe].columns[id].valueGenerated",
                    StringComparison.Ordinal
                )
        );
    }

    private static BrewBotDbContext CreateContext() =>
        new(
            new DbContextOptionsBuilder<BrewBotDbContext>()
                .UseNpgsql("Host=localhost;Database=model_only;Username=unused;Password=unused")
                .Options
        );

    private static string CatalogPath() =>
        Path.GetFullPath(
            Path.Combine(
                AppContext.BaseDirectory,
                "../../../../../../docs/architecture/schema/catalog.json"
            )
        );

    private static string ManifestPath() =>
        Path.GetFullPath(
            Path.Combine(
                AppContext.BaseDirectory,
                "../../../../../../server/src/BrewBotApp.Infrastructure/Persistence/navigation-manifest.json"
            )
        );
}
