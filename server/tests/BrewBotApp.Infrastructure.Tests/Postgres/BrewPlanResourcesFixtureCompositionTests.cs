using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using BrewBotApp.TestSupport.Fixtures.Reads;
using BrewBotApp.TestSupport.Postgres.Reads;

namespace BrewBotApp.Infrastructure.Tests.Postgres;

public sealed class BrewPlanResourcesFixtureCompositionTests
{
    [Fact]
    public void Candidate_has_exactly_twenty_two_unique_sorted_tables_and_fixed_counts()
    {
        var tables = BrewPlanResourcesFixtureProfileData.ComputeTableManifests();
        Assert.Equal(
            new (string Name, long Count)[]
            {
                ("app_user", 2),
                ("beer_style", 2),
                ("brew_plan", 10),
                ("brew_plan_equipment", 8),
                ("brew_plan_ingredient", 21),
                ("brew_plan_revision", 12),
                ("brew_plan_step", 10),
                ("brew_plan_water", 8),
                ("brew_plan_water_addition", 5),
                ("brew_session", 5),
                ("canonical_ingredient", 369),
                ("domain_operation", 2),
                ("equipment", 12),
                ("equipment_power", 6),
                ("inventory_item", 10),
                ("inventory_reservation", 6),
                ("measurement_device", 3),
                ("recipe", 9),
                ("recipe_ingredient", 7),
                ("recipe_step", 6),
                ("recipe_version", 11),
                ("water_profile", 2),
            },
            tables.Select(table => (table.TableName, table.RowCount)).ToArray()
        );
        Assert.Equal(22, tables.Select(table => table.TableName).Distinct().Count());
    }

    [Fact]
    public void Candidate_preserves_every_unchanged_predecessor_table_verbatim()
    {
        var baseline = BrewPlanFixtureProfileData.ComputeTableManifests();
        var candidate = BrewPlanResourcesFixtureProfileData.ComputeTableManifests();
        Assert.Equal(22, candidate.Count);
        foreach (var table in baseline.Where(row => row.TableName != "brew_plan_ingredient"))
        {
            Assert.Equal(table, Assert.Single(candidate, row => row.TableName == table.TableName));
        }
        Assert.Equal(
            "885f2d73bd307dba92074c7b368c3e7788a4fd99a84d895aed350673b23a2189",
            ReadDatabaseManifest.ComputeFixtureSha256(baseline)
        );
    }

    [Fact]
    public void Combined_ingredients_preserve_old_sixteen_facts_and_add_only_five_fixed_ids()
    {
        var old = BrewPlanFixtureProfileData.CreateBrewPlanIngredients();
        var combined = BrewPlanResourcesFixtureProfileData.CreateBrewPlanIngredients();
        Assert.Equal(16, old.Count);
        Assert.Equal(21, combined.Count);
        Assert.Equal(21, combined.Select(row => row.Id).Distinct().Count());
        var oldIds = old.Select(row => row.Id).ToHashSet();
        foreach (var row in old)
        {
            var actual = Assert.Single(combined, other => other.Id == row.Id);
            Assert.Equal(
                BrewPlanReadFixtureData.EncodeBrewPlanIngredient(row),
                BrewPlanReadFixtureData.EncodeBrewPlanIngredient(actual)
            );
        }
        Assert.Equal(
            Enumerable
                .Range(1, 5)
                .Select(number => Guid.Parse($"00000017-0000-0000-0000-{number:D12}")),
            combined.Where(row => !oldIds.Contains(row.Id)).Select(row => row.Id).Order()
        );
        foreach (var row in BrewPlanResourcesFixtureData.CreateIngredients())
        {
            Assert.Equal(
                BrewPlanReadFixtureData.EncodeBrewPlanIngredient(row),
                BrewPlanReadFixtureData.EncodeBrewPlanIngredient(
                    Assert.Single(combined, other => other.Id == row.Id)
                )
            );
        }
    }

    [Fact]
    public void Ingredient_manifest_hashes_full_twenty_one_rows_rather_than_new_only_subset()
    {
        var expectedRows = BrewPlanFixtureProfileData
            .CreateBrewPlanIngredients()
            .Concat(BrewPlanResourcesFixtureData.CreateIngredients())
            .Select(BrewPlanReadFixtureData.EncodeBrewPlanIngredient)
            .Order(StringComparer.Ordinal);
        var expectedHash = Convert
            .ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join("\n", expectedRows))))
            .ToLowerInvariant();
        var actual = Assert.Single(
            BrewPlanResourcesFixtureProfileData.ComputeTableManifests(),
            table => table.TableName == "brew_plan_ingredient"
        );
        Assert.Equal(21, actual.RowCount);
        Assert.Equal(expectedHash, actual.ContentSha256);
        Assert.NotEqual(
            Assert
                .Single(
                    BrewPlanResourcesFixtureData.ComputeAdditionalTableManifests(),
                    table => table.TableName == "brew_plan_ingredient"
                )
                .ContentSha256,
            actual.ContentSha256
        );
    }

    [Fact]
    public void Four_new_table_manifests_preserve_all_candidate_facts()
    {
        var actual = BrewPlanResourcesFixtureProfileData.ComputeTableManifests();
        Assert.Equal(22, actual.Count);
        foreach (
            var table in BrewPlanResourcesFixtureData
                .ComputeAdditionalTableManifests()
                .Where(row => row.TableName != "brew_plan_ingredient")
        )
        {
            Assert.Equal(table, Assert.Single(actual, row => row.TableName == table.TableName));
        }
    }

    [Fact]
    public void Fresh_combined_rows_cannot_mutate_later_factories_or_manifests()
    {
        var before = BrewPlanResourcesFixtureProfileData.ComputeTableManifests();
        var first = BrewPlanResourcesFixtureProfileData.CreateBrewPlanIngredients();
        var second = BrewPlanResourcesFixtureProfileData.CreateBrewPlanIngredients();
        Assert.Equal(21, first.Count);
        Assert.Equal(21, second.Count);
        Assert.NotSame(first, second);
        foreach (var row in first)
        {
            Assert.NotSame(row, Assert.Single(second, other => other.Id == row.Id));
            row.OriginalName = "caller mutation";
        }
        Assert.DoesNotContain(second, row => row.OriginalName == "caller mutation");
        Assert.DoesNotContain(
            BrewPlanResourcesFixtureProfileData.CreateBrewPlanIngredients(),
            row => row.OriginalName == "caller mutation"
        );
        Assert.Equal(before, BrewPlanResourcesFixtureProfileData.ComputeTableManifests());
    }

    [Fact]
    public void Combined_manifests_are_repeatable_and_culture_independent()
    {
        var expected = BrewPlanResourcesFixtureProfileData.ComputeTableManifests();
        Assert.Equal(22, expected.Count);
        var previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("ru-RU");
            Assert.Equal(expected, BrewPlanResourcesFixtureProfileData.ComputeTableManifests());
            Assert.Equal(expected, BrewPlanResourcesFixtureProfileData.ComputeTableManifests());
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }
}
