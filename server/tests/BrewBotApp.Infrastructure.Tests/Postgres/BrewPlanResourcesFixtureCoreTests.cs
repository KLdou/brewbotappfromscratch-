using System.Globalization;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.EquipmentWater;
using BrewBotApp.Infrastructure.Persistence.Models.RecipesPlans;
using BrewBotApp.TestSupport.Fixtures.Reads;
using BrewBotApp.TestSupport.Postgres.Reads;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Xunit;

namespace BrewBotApp.Infrastructure.Tests.Postgres;

public sealed class BrewPlanResourcesFixtureCoreTests
{
    // Transcribed from the accepted physical schema, independently of the candidate encoder.
    private static readonly Dictionary<string, string[]> columns = new()
    {
        [nameof(BrewPlanEquipmentRow)] =
            "Id UserId BrewPlanId EquipmentId PowerId Role NameSnapshot CapacityMl WorkingMinMl WorkingMaxMl FermentationMaxMl Watts HeatingCPerSecond BoilOffMlPerHour CreatedAt PlanRevisionId".Split(
                ' '
            ),
        [nameof(WaterProfileRow)] =
            "Id UserId Name CaPpm MgPpm NaPpm ClPpm So4Ppm Hco3Ppm Ph SourceDocumentVersionId Notes CreatedAt UpdatedAt ConcurrencyVersion ArchivedAt".Split(
                ' '
            ),
        [nameof(BrewPlanWaterRow)] =
            "Id UserId BrewPlanId Kind WaterProfileId SourceName VolumeMl SourceCaPpm SourceMgPpm SourceNaPpm SourceClPpm SourceSo4Ppm SourceHco3Ppm SourcePh TargetCaMinPpm TargetCaMaxPpm TargetMgMinPpm TargetMgMaxPpm TargetNaMinPpm TargetNaMaxPpm TargetClMinPpm TargetClMaxPpm TargetSo4MinPpm TargetSo4MaxPpm TargetHco3MinPpm TargetHco3MaxPpm PredictedCaPpm PredictedMgPpm PredictedNaPpm PredictedClPpm PredictedSo4Ppm PredictedHco3Ppm TreatmentState CalculationMethod Notes CreatedAt PlanRevisionId".Split(
                ' '
            ),
        [nameof(BrewPlanWaterAdditionRow)] =
            "Id UserId BrewPlanId WaterGroupId IngredientId CreatedAt PlanRevisionId".Split(' '),
        [nameof(BrewPlanIngredientRow)] =
            "Id UserId BrewPlanId SourceRecipeVersionId SourceIngredientId CanonicalIngredientId UnmappedPackageId OriginalName Amount Unit IngredientKind ManufacturerName CountryOfOrigin Form CropYear AlphaAcidPercent ColorEbc ExtractPercent ExtractBasis MoisturePercent ConcentrationPercent ConcentrationBasis DensityGPerMl GrainState IngredientReferenceId PropertyBasis StockMode Position Stage CreatedAt PlanRevisionId".Split(
                ' '
            ),
    };

    public static IEnumerable<object[]> RowKinds() =>
        columns.Keys.Select(kind => new object[] { kind });

    public static IEnumerable<object[]> ScalarCases() =>
        columns.SelectMany(pair => pair.Value.Select(name => new object[] { pair.Key, name }));

    public static IEnumerable<object[]> NullableCases()
    {
        var context = new NullabilityInfoContext();
        foreach (var pair in columns)
        {
            foreach (var name in pair.Value)
            {
                var property = RowType(pair.Key).GetProperty(name)!;
                if (
                    Nullable.GetUnderlyingType(property.PropertyType) is not null
                    || context.Create(property).ReadState == NullabilityState.Nullable
                )
                {
                    yield return new object[] { pair.Key, name };
                }
            }
        }
    }

    [Fact]
    public void Exactly_twenty_eight_new_ids_have_the_fixed_owner_and_table_distribution()
    {
        foreach (
            var (kind, prefix, count, foreign) in new[]
            {
                (nameof(BrewPlanEquipmentRow), "14", 8, 7),
                (nameof(WaterProfileRow), "15", 2, 2),
                (nameof(BrewPlanWaterRow), "16", 8, 7),
                (nameof(BrewPlanIngredientRow), "17", 5, 5),
                (nameof(BrewPlanWaterAdditionRow), "18", 5, 5),
            }
        )
        {
            var rows = Rows(kind);
            Assert.Equal(count, rows.Count);
            Assert.Equal(
                Enumerable.Range(1, count).Select(n => Id(prefix, n)),
                rows.Select(RowId).OrderBy(id => id.ToString("D"), StringComparer.Ordinal)
            );
            foreach (var row in rows)
            {
                Assert.Equal(
                    RowId(row) == Id(prefix, foreign)
                        ? ReadFixtureIds.OwnerB
                        : ReadFixtureIds.OwnerA,
                    Property<Guid>(row, "UserId")
                );
            }
        }
        var actualIds = typeof(BrewPlanResourcesFixtureIds)
            .GetFields(BindingFlags.Public | BindingFlags.Static)
            .Select(field => (Guid)field.GetValue(null)!)
            .OrderBy(id => id.ToString("D"), StringComparer.Ordinal);
        var expectedIds = new[] { ("14", 8), ("15", 2), ("16", 8), ("17", 5), ("18", 5) }
            .SelectMany(pair => Enumerable.Range(1, pair.Item2).Select(n => Id(pair.Item1, n)))
            .OrderBy(id => id.ToString("D"), StringComparer.Ordinal);
        Assert.Equal(expectedIds, actualIds);
    }

    [Theory]
    [InlineData(
        1,
        2,
        2,
        1,
        "Boil",
        "Old saved kettle",
        "28000",
        "10000",
        "24000",
        null,
        1200,
        "0.0125",
        "1800"
    )]
    [InlineData(
        2,
        2,
        3,
        1,
        "Boil",
        "Current saved kettle",
        "30000.5",
        "0",
        "25000.5",
        null,
        1500,
        "0.025",
        "1250.125"
    )]
    [InlineData(3, 2, 3, 1, "Mash", "Saved mash role", "30000.5", null, null, null, null, "0", "0")]
    [InlineData(
        4,
        3,
        4,
        3,
        "Ferment",
        "Old saved fermenter",
        "40000",
        null,
        null,
        "30000",
        null,
        null,
        null
    )]
    [InlineData(
        5,
        3,
        5,
        10,
        "Boil",
        "Saved archived-source kettle",
        "0",
        "0",
        "0",
        null,
        null,
        "0",
        "0"
    )]
    [InlineData(
        6,
        7,
        9,
        2,
        "Boil",
        "Saved archived-plan kettle",
        null,
        null,
        null,
        null,
        null,
        null,
        null
    )]
    [InlineData(
        7,
        8,
        10,
        11,
        "Boil",
        "Saved Owner B kettle",
        "22000",
        null,
        null,
        null,
        1800,
        null,
        null
    )]
    [InlineData(
        8,
        2,
        3,
        2,
        "Boil",
        "Saved unknown kettle",
        null,
        null,
        null,
        null,
        null,
        null,
        null
    )]
    public void Equipment_snapshots_have_exact_saved_context_and_physical_values(
        int number,
        int plan,
        int revision,
        int equipment,
        string role,
        string name,
        string? capacity,
        string? min,
        string? max,
        string? fermentation,
        int? watts,
        string? heating,
        string? boilOff
    )
    {
        var row = Assert.Single(
            BrewPlanResourcesFixtureData.CreateEquipment(),
            item => item.Id == Id("14", number)
        );
        Assert.Equal(Id("0f", plan), row.BrewPlanId);
        Assert.Equal(Id("10", revision), row.PlanRevisionId);
        Assert.Equal(Id("0c", equipment), row.EquipmentId);
        Assert.Equal(number == 2 ? ReadFixtureIds.OwnerAEquipmentPower1 : (Guid?)null, row.PowerId);
        Assert.Equal(role, row.Role);
        Assert.Equal(name, row.NameSnapshot);
        Assert.Equal(Time(), row.CreatedAt);
        Assert.Equal(Decimal(capacity), row.CapacityMl);
        Assert.Equal(Decimal(min), row.WorkingMinMl);
        Assert.Equal(Decimal(max), row.WorkingMaxMl);
        Assert.Equal(Decimal(fermentation), row.FermentationMaxMl);
        Assert.Equal(watts, row.Watts);
        Assert.Equal(Decimal(heating), row.HeatingCPerSecond);
        Assert.Equal(Decimal(boilOff), row.BoilOffMlPerHour);
    }

    [Theory]
    [InlineData(1, 2, 2, "Mash", 1, "Saved old mash water", "10000", "NotCalculated")]
    [InlineData(2, 2, 3, "Mash", 1, "Saved current mash source", "18000.125", "Calculated")]
    [InlineData(3, 2, 3, "Sparge", null, null, "9000", "UnknownSource")]
    [InlineData(4, 3, 4, "Mash", 1, "Saved old frozen source", "12000", "NotCalculated")]
    [InlineData(5, 3, 5, "Mash", 1, "Saved frozen source", "15000", "Calculated")]
    [InlineData(6, 7, 9, "Sparge", 1, "Saved archived plan source", null, "Incomplete")]
    [InlineData(7, 8, 10, "Mash", 2, "Saved Owner B source", "7777.777777", "NotCalculated")]
    [InlineData(8, 3, 5, "Sparge", null, null, "0", "NotCalculated")]
    public void Water_groups_preserve_selection_source_identity_volume_and_state(
        int number,
        int plan,
        int revision,
        string kind,
        int? profile,
        string? source,
        string? volume,
        string state
    )
    {
        var row = Assert.Single(
            BrewPlanResourcesFixtureData.CreateWaterGroups(),
            item => item.Id == Id("16", number)
        );
        Assert.Equal(Id("0f", plan), row.BrewPlanId);
        Assert.Equal(Id("10", revision), row.PlanRevisionId);
        Assert.Equal(kind, row.Kind);
        Assert.Equal(profile.HasValue ? Id("15", profile.Value) : (Guid?)null, row.WaterProfileId);
        Assert.Equal(source, row.SourceName);
        Assert.Equal(Decimal(volume), row.VolumeMl);
        Assert.Equal(state, row.TreatmentState);
        Assert.Equal(Time(), row.CreatedAt);
    }

    [Fact]
    public void Water_source_targets_predictions_and_partial_bounds_remain_distinct()
    {
        var groups = BrewPlanResourcesFixtureData.CreateWaterGroups().ToDictionary(row => row.Id);
        Assert.Equal(8, groups.Count);
        foreach (var number in Enumerable.Range(1, 8))
        {
            var row = groups[Id("16", number)];
            decimal?[] source = number switch
            {
                1 => [11.111111m, null, null, null, null, null],
                2 => [12.345678m, 0m, 3.25m, 4.5m, null, 15.75m],
                5 or 8 => [0m, 0m, 0m, 0m, 0m, 0m],
                7 => [77.777777m, null, null, null, null, null],
                _ => [null, null, null, null, null, null],
            };
            decimal?[] target = number switch
            {
                2 => [40.125m, 60.875m, 5m, 15m, null, null, 25m, 45m, null, 100m, null, null],
                3 or 5 => [0m, 0m, null, null, null, null, null, null, null, null, null, null],
                6 => [10m, null, null, null, null, null, null, null, null, null, null, null],
                _ => Enumerable.Repeat<decimal?>(null, 12).ToArray(),
            };
            decimal?[] predicted = number switch
            {
                2 => [50.5m, 10m, 3.25m, 35m, 70.75m, 15.75m],
                5 => [0m, 0m, 0m, 0m, 0m, 0m],
                _ => [null, null, null, null, null, null],
            };
            Assert.Equal(
                source,
                new[]
                {
                    row.SourceCaPpm,
                    row.SourceMgPpm,
                    row.SourceNaPpm,
                    row.SourceClPpm,
                    row.SourceSo4Ppm,
                    row.SourceHco3Ppm,
                }
            );
            Assert.Equal(
                target,
                new[]
                {
                    row.TargetCaMinPpm,
                    row.TargetCaMaxPpm,
                    row.TargetMgMinPpm,
                    row.TargetMgMaxPpm,
                    row.TargetNaMinPpm,
                    row.TargetNaMaxPpm,
                    row.TargetClMinPpm,
                    row.TargetClMaxPpm,
                    row.TargetSo4MinPpm,
                    row.TargetSo4MaxPpm,
                    row.TargetHco3MinPpm,
                    row.TargetHco3MaxPpm,
                }
            );
            Assert.Equal(
                predicted,
                new[]
                {
                    row.PredictedCaPpm,
                    row.PredictedMgPpm,
                    row.PredictedNaPpm,
                    row.PredictedClPpm,
                    row.PredictedSo4Ppm,
                    row.PredictedHco3Ppm,
                }
            );
            Assert.Equal(
                number == 1 ? 7.1m
                    : number == 2 ? 6.75m
                    : (decimal?)null,
                row.SourcePh
            );
            Assert.Equal(
                number == 2 ? "saved-fixture-v1"
                    : number == 5 ? "saved-zero-fixture"
                    : null,
                row.CalculationMethod
            );
            Assert.Equal(number == 2 ? "Saved treatment only" : null, row.Notes);
        }
    }

    [Fact]
    public void Source_profiles_are_owned_changed_and_archived_without_overwriting_snapshots()
    {
        var profiles = BrewPlanResourcesFixtureData.CreateWaterProfiles();
        Assert.Equal(2, profiles.Count);
        var one = Assert.Single(profiles, row => row.Id == Id("15", 1));
        var two = Assert.Single(profiles, row => row.Id == Id("15", 2));
        Assert.Equal("Current archived source", one.Name);
        Assert.Equal("Current Owner B source", two.Name);
        Assert.Equal(
            new decimal?[] { 90m, 9m, 11m, 12m, 13m, 14m, 7.8m },
            new[] { one.CaPpm, one.MgPpm, one.NaPpm, one.ClPpm, one.So4Ppm, one.Hco3Ppm, one.Ph }
        );
        Assert.Equal(
            new decimal?[] { 88m, 8m, 10m, 11m, 12m, 13m, 7.6m },
            new[] { two.CaPpm, two.MgPpm, two.NaPpm, two.ClPpm, two.So4Ppm, two.Hco3Ppm, two.Ph }
        );
        Assert.Equal("Current profile differs from saved water", one.Notes);
        Assert.Null(two.Notes);
        Assert.Equal(DateTimeOffset.Parse("2026-10-15T08:00:00Z"), one.ArchivedAt);
        Assert.Null(two.ArchivedAt);
        Assert.All(
            profiles,
            row =>
            {
                Assert.Null(row.SourceDocumentVersionId);
                Assert.Equal(1L, row.ConcurrencyVersion);
                Assert.Equal(DateTimeOffset.Parse("2026-10-12T07:00:00Z"), row.CreatedAt);
                Assert.Equal(DateTimeOffset.Parse("2026-10-14T07:00:00Z"), row.UpdatedAt);
            }
        );
        var water = Assert.Single(
            BrewPlanResourcesFixtureData.CreateWaterGroups(),
            row => row.Id == Id("16", 2)
        );
        Assert.NotEqual(one.Name, water.SourceName);
        Assert.NotEqual(one.CaPpm, water.SourceCaPpm);
    }

    [Theory]
    [InlineData(1, 2, 2, "Saved old calcium chloride", "2.25", "g", null, null)]
    [InlineData(2, 2, 3, "Saved calcium chloride solution", "3.125", "g", "20", "1.125")]
    [InlineData(3, 2, 3, "Saved lactic acid", "1.234567", "ml", "80", "1.21")]
    [InlineData(4, 3, 5, "Saved frozen treatment", "0.125", "g", null, null)]
    [InlineData(5, 8, 10, "Saved Owner B treatment", "0.625", "g", null, null)]
    public void Treatment_ingredients_keep_saved_dose_units_concentration_and_unknown_properties(
        int number,
        int plan,
        int revision,
        string name,
        string amount,
        string unit,
        string? concentration,
        string? density
    )
    {
        var row = Assert.Single(
            BrewPlanResourcesFixtureData.CreateIngredients(),
            item => item.Id == Id("17", number)
        );
        Assert.Equal(Id("0f", plan), row.BrewPlanId);
        Assert.Equal(Id("10", revision), row.PlanRevisionId);
        Assert.Equal(
            number == 5 ? ReadFixtureIds.OwnerBRecipeVersion : ReadFixtureIds.OwnerARecipeVersion,
            row.SourceRecipeVersionId
        );
        Assert.Equal(name, row.OriginalName);
        Assert.Equal(Decimal(amount), row.Amount);
        Assert.True(row.Amount > 0);
        Assert.Equal(unit, row.Unit);
        Assert.Equal("WaterAddition", row.IngredientKind);
        Assert.Equal("Explicit", row.PropertyBasis);
        Assert.Equal("AssumedAvailable", row.StockMode);
        Assert.Equal(10, row.Position);
        Assert.Equal(number == 3 ? "WaterTreatment" : "Mash", row.Stage);
        Assert.Equal(Time(), row.CreatedAt);
        Assert.Null(row.SourceIngredientId);
        Assert.Null(row.CanonicalIngredientId);
        Assert.Null(row.UnmappedPackageId);
        Assert.Null(row.IngredientReferenceId);
        Assert.Equal(Decimal(concentration), row.ConcentrationPercent);
        Assert.Equal(concentration is null ? null : "MassFraction", row.ConcentrationBasis);
        Assert.Equal(Decimal(density), row.DensityGPerMl);
        Assert.Equal(number is 2 or 3 ? "Saved treatment supplier" : null, row.ManufacturerName);
        Assert.Equal(number is 2 or 3 ? "Liquid" : null, row.Form);
        Assert.Null(row.CountryOfOrigin);
        Assert.Null(row.CropYear);
        Assert.Null(row.AlphaAcidPercent);
        Assert.Null(row.ColorEbc);
        Assert.Null(row.ExtractPercent);
        Assert.Null(row.ExtractBasis);
        Assert.Null(row.MoisturePercent);
        Assert.Null(row.GrainState);
    }

    [Fact]
    public void Treatment_ingredient_stages_fit_the_accepted_persistence_vocabulary()
    {
        string[] permittedStages =
        [
            "Mash",
            "Boil",
            "Whirlpool",
            "Fermentation",
            "Packaging",
            "WaterTreatment",
            "Other",
        ];
        var rows = BrewPlanResourcesFixtureData.CreateIngredients();
        Assert.Equal(5, rows.Count);
        Assert.All(rows, row => Assert.Contains(row.Stage, permittedStages));
    }

    [Fact]
    public void Links_owners_revisions_source_equipment_and_unique_constraints_are_coherent()
    {
        var revisions = BrewPlanFixtureProfileData
            .CreateBrewPlanRevisions()
            .ToDictionary(row => row.Id);
        var equipment = EquipmentReadFixtureData.CreateEquipment().ToDictionary(row => row.Id);
        var powers = EquipmentReadFixtureData.CreateEquipmentPowers().ToDictionary(row => row.Id);
        var profiles = BrewPlanResourcesFixtureData
            .CreateWaterProfiles()
            .ToDictionary(row => row.Id);
        var groups = BrewPlanResourcesFixtureData.CreateWaterGroups().ToDictionary(row => row.Id);
        var ingredients = BrewPlanResourcesFixtureData
            .CreateIngredients()
            .ToDictionary(row => row.Id);
        var snapshots = BrewPlanResourcesFixtureData.CreateEquipment();
        Assert.Equal(8, snapshots.Count);
        foreach (var row in snapshots)
        {
            Assert.Equal(
                (revisions[row.PlanRevisionId].UserId, revisions[row.PlanRevisionId].BrewPlanId),
                (row.UserId, row.BrewPlanId)
            );
            Assert.Equal(row.UserId, equipment[row.EquipmentId].UserId);
            if (row.PowerId.HasValue)
            {
                Assert.Equal(
                    (row.UserId, row.EquipmentId),
                    (powers[row.PowerId.Value].UserId, powers[row.PowerId.Value].EquipmentId)
                );
            }
            Assert.True(row.Watts is null or > 0);
            if (row.WorkingMinMl.HasValue && row.WorkingMaxMl.HasValue)
            {
                Assert.True(row.WorkingMinMl <= row.WorkingMaxMl);
            }
        }
        Assert.Equal(
            snapshots.Count,
            snapshots
                .Select(row =>
                    (row.UserId, row.BrewPlanId, row.PlanRevisionId, row.Role, row.EquipmentId)
                )
                .Distinct()
                .Count()
        );
        Assert.Equal(8, groups.Count);
        Assert.Equal(5, ingredients.Count);
        Assert.Equal(2, profiles.Count);
        foreach (var row in groups.Values)
        {
            Assert.Equal(
                (revisions[row.PlanRevisionId].UserId, revisions[row.PlanRevisionId].BrewPlanId),
                (row.UserId, row.BrewPlanId)
            );
            if (row.WaterProfileId.HasValue)
            {
                Assert.Equal(row.UserId, profiles[row.WaterProfileId.Value].UserId);
            }
        }
        Assert.Equal(
            groups.Count,
            groups
                .Values.Select(row => (row.UserId, row.BrewPlanId, row.PlanRevisionId, row.Kind))
                .Distinct()
                .Count()
        );
        foreach (var row in ingredients.Values)
        {
            var revision = revisions[row.PlanRevisionId];
            Assert.Equal(
                (revision.UserId, revision.BrewPlanId, revision.SourceRecipeVersionId),
                (row.UserId, row.BrewPlanId, row.SourceRecipeVersionId)
            );
        }
        var additions = BrewPlanResourcesFixtureData.CreateWaterAdditions();
        Assert.Equal(5, additions.Count);
        var expectedGroups = new[] { 1, 2, 3, 5, 7 };
        foreach (var number in Enumerable.Range(1, 5))
        {
            var row = Assert.Single(additions, item => item.Id == Id("18", number));
            var group = groups[row.WaterGroupId];
            var ingredient = ingredients[row.IngredientId];
            Assert.Equal(Id("17", number), row.IngredientId);
            Assert.Equal(Id("16", expectedGroups[number - 1]), row.WaterGroupId);
            Assert.Equal(Time(), row.CreatedAt);
            Assert.Equal(
                (group.UserId, group.BrewPlanId, group.PlanRevisionId),
                (row.UserId, row.BrewPlanId, row.PlanRevisionId)
            );
            Assert.Equal(
                (ingredient.UserId, ingredient.BrewPlanId, ingredient.PlanRevisionId),
                (row.UserId, row.BrewPlanId, row.PlanRevisionId)
            );
        }
        Assert.Equal(
            additions.Count,
            additions
                .Select(row => (row.UserId, row.BrewPlanId, row.PlanRevisionId, row.IngredientId))
                .Distinct()
                .Count()
        );
        Assert.DoesNotContain(snapshots, row => row.BrewPlanId == BrewPlanFixtureIds.Plan1);
        Assert.DoesNotContain(groups.Values, row => row.BrewPlanId == BrewPlanFixtureIds.Plan1);
        Assert.NotNull(equipment[ReadFixtureIds.OwnerAEquipmentArchivedKettle].ArchivedAt);
        Assert.Equal(
            2,
            snapshots.Count(row =>
                row.PlanRevisionId == BrewPlanFixtureIds.Revision3
                && row.EquipmentId == ReadFixtureIds.OwnerAEquipmentKettleA
            )
        );
    }

    [Theory, MemberData(nameof(RowKinds))]
    public void Each_factory_call_returns_fresh_mutable_rows(string kind)
    {
        var first = Rows(kind);
        var second = Rows(kind);
        Assert.NotEmpty(first);
        Assert.Equal(first.Count, second.Count);
        Assert.NotSame(first, second);
        var id = RowId(second[0]);
        Assert.NotSame(first[0], second[0]);
        first[0]
            .GetType()
            .GetProperty("Id")!
            .SetValue(first[0], Guid.Parse("ffffffff-ffff-ffff-ffff-ffffffffffff"));
        Assert.Equal(id, RowId(second[0]));
        Assert.Equal(id, RowId(Rows(kind)[0]));
    }

    [Theory, MemberData(nameof(RowKinds))]
    public void Column_dictionary_covers_exact_ef_scalars_in_physical_order(string kind)
    {
        using var context = new BrewBotDbContext(
            new DbContextOptionsBuilder<BrewBotDbContext>()
                .UseNpgsql("Host=localhost;Database=unused;Username=unused;Password=synthetic")
                .Options
        );
        var properties = context
            .GetService<IDesignTimeModel>()
            .Model.FindEntityType(RowType(kind))!
            .GetProperties()
            .OrderBy(property => property.GetColumnOrder())
            .Select(property => property.Name);
        Assert.Equal(columns[kind], properties);
    }

    [Theory, MemberData(nameof(RowKinds))]
    public void Full_field_encoding_matches_independent_protocol_reference(string kind)
    {
        var row = EncodingRow(kind);
        Assert.Equal(ReferenceEncode(row), Encode(row));
    }

    [Theory, MemberData(nameof(ScalarCases))]
    public void Every_persisted_fact_affects_its_encoding(string kind, string name)
    {
        var row = EncodingRow(kind);
        var before = Encode(row);
        var property = RowType(kind).GetProperty(name)!;
        property.SetValue(row, Value(property.PropertyType, 999));
        Assert.NotEqual(before, Encode(row));
        Assert.Equal(ReferenceEncode(row), Encode(row));
    }

    [Theory, MemberData(nameof(NullableCases))]
    public void Unknown_nullable_fact_differs_from_explicit_saved_value(string kind, string name)
    {
        var row = EncodingRow(kind);
        var before = Encode(row);
        RowType(kind).GetProperty(name)!.SetValue(row, null);
        Assert.NotEqual(before, Encode(row));
        Assert.Equal(ReferenceEncode(row), Encode(row));
    }

    [Theory, MemberData(nameof(RowKinds))]
    public void Codec_is_culture_independent_and_preserves_length_delimited_text(string kind)
    {
        var row = EncodingRow(kind);
        var expected = ReferenceEncode(row);
        var previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("ru-RU");
            Assert.Equal(expected, Encode(row));
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    [Theory, MemberData(nameof(RowKinds))]
    public void Null_row_is_rejected_before_encoding(string kind) =>
        Assert.Throws<ArgumentNullException>(() => EncodeNull(kind));

    [Fact]
    public void New_row_only_manifests_have_exact_counts_order_and_independent_hashes()
    {
        var actual = BrewPlanResourcesFixtureData.ComputeAdditionalTableManifests();
        Assert.Equal(5, actual.Count);
        Assert.Equal(
            new[]
            {
                "brew_plan_equipment",
                "brew_plan_ingredient",
                "brew_plan_water",
                "brew_plan_water_addition",
                "water_profile",
            },
            actual.Select(row => row.TableName)
        );
        foreach (
            var (kind, table, count) in new[]
            {
                (nameof(BrewPlanEquipmentRow), "brew_plan_equipment", 8),
                (nameof(WaterProfileRow), "water_profile", 2),
                (nameof(BrewPlanWaterRow), "brew_plan_water", 8),
                (nameof(BrewPlanIngredientRow), "brew_plan_ingredient", 5),
                (nameof(BrewPlanWaterAdditionRow), "brew_plan_water_addition", 5),
            }
        )
        {
            var rows = Rows(kind);
            Assert.Equal(count, rows.Count);
            var item = Assert.Single(actual, row => row.TableName == table);
            var payload = string.Join(
                "\n",
                rows.OrderBy(row => RowId(row).ToString("D"), StringComparer.Ordinal)
                    .Select(ReferenceEncode)
            );
            Assert.Equal(count, item.RowCount);
            Assert.Equal(
                Convert
                    .ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(payload)))
                    .ToLowerInvariant(),
                item.ContentSha256
            );
        }
    }

    [Fact]
    public void Candidate_construction_does_not_change_existing_profile_or_fixture_rows()
    {
        _ = BrewPlanResourcesFixtureData.CreateEquipment();
        _ = BrewPlanResourcesFixtureData.CreateWaterProfiles();
        _ = BrewPlanResourcesFixtureData.CreateWaterGroups();
        _ = BrewPlanResourcesFixtureData.CreateIngredients();
        _ = BrewPlanResourcesFixtureData.CreateWaterAdditions();
        var expected = new BrewPlanReadFixtureProfile().LoadExpectedManifest();
        Assert.Equal(18, expected.Tables.Count);
        Assert.Equal(
            "885f2d73bd307dba92074c7b368c3e7788a4fd99a84d895aed350673b23a2189",
            expected.FixtureSha256
        );
        Assert.Equal(10, BrewPlanFixtureProfileData.CreateBrewPlans().Count);
        Assert.Equal(16, BrewPlanFixtureProfileData.CreateBrewPlanIngredients().Count);
    }

    private static Guid Id(string prefix, int number) =>
        Guid.Parse($"000000{prefix}-0000-0000-0000-{number:000000000000}");

    private static DateTimeOffset Time() => new(2026, 10, 13, 9, 0, 0, TimeSpan.Zero);

    private static decimal? Decimal(string? value) =>
        value is null ? null : decimal.Parse(value, CultureInfo.InvariantCulture);

    private static T Property<T>(object row, string name) =>
        (T)row.GetType().GetProperty(name)!.GetValue(row)!;

    private static Guid RowId(object row) => Property<Guid>(row, "Id");

    private static Type RowType(string kind) =>
        kind switch
        {
            nameof(BrewPlanEquipmentRow) => typeof(BrewPlanEquipmentRow),
            nameof(WaterProfileRow) => typeof(WaterProfileRow),
            nameof(BrewPlanWaterRow) => typeof(BrewPlanWaterRow),
            nameof(BrewPlanIngredientRow) => typeof(BrewPlanIngredientRow),
            nameof(BrewPlanWaterAdditionRow) => typeof(BrewPlanWaterAdditionRow),
            _ => throw new ArgumentException("Unexpected row kind", nameof(kind)),
        };

    private static IReadOnlyList<object> Rows(string kind) =>
        kind switch
        {
            nameof(BrewPlanEquipmentRow) => BrewPlanResourcesFixtureData
                .CreateEquipment()
                .Cast<object>()
                .ToArray(),
            nameof(WaterProfileRow) => BrewPlanResourcesFixtureData
                .CreateWaterProfiles()
                .Cast<object>()
                .ToArray(),
            nameof(BrewPlanWaterRow) => BrewPlanResourcesFixtureData
                .CreateWaterGroups()
                .Cast<object>()
                .ToArray(),
            nameof(BrewPlanIngredientRow) => BrewPlanResourcesFixtureData
                .CreateIngredients()
                .Cast<object>()
                .ToArray(),
            nameof(BrewPlanWaterAdditionRow) => BrewPlanResourcesFixtureData
                .CreateWaterAdditions()
                .Cast<object>()
                .ToArray(),
            _ => throw new ArgumentException("Unexpected row kind", nameof(kind)),
        };

    private static object EncodingRow(string kind)
    {
        var row = Activator.CreateInstance(RowType(kind))!;
        for (var i = 0; i < columns[kind].Length; i++)
        {
            var property = RowType(kind).GetProperty(columns[kind][i])!;
            property.SetValue(row, Value(property.PropertyType, i + 1));
        }
        return row;
    }

    private static object Value(Type type, int marker)
    {
        type = Nullable.GetUnderlyingType(type) ?? type;
        if (type == typeof(string))
        {
            return $"Снимок:{marker}:|\x1E\\";
        }
        if (type == typeof(Guid))
        {
            return Id("fe", marker);
        }
        if (type == typeof(decimal))
        {
            return marker + 0.125m;
        }
        if (type == typeof(int))
        {
            return marker;
        }
        if (type == typeof(long))
        {
            return (long)marker;
        }
        if (type == typeof(DateTimeOffset))
        {
            return Time().AddSeconds(marker);
        }
        throw new ArgumentException("Unexpected scalar type");
    }

    private static string ReferenceEncode(object row) =>
        string.Join(
            "\x1E",
            columns[row.GetType().Name]
                .Select(name =>
                {
                    var value = row.GetType().GetProperty(name)!.GetValue(row);
                    if (value is null)
                    {
                        return "-1:";
                    }
                    var text = value switch
                    {
                        decimal number => number.ToString("G29", CultureInfo.InvariantCulture),
                        DateTimeOffset timestamp => timestamp
                            .ToUniversalTime()
                            .ToString("O", CultureInfo.InvariantCulture),
                        Guid id => id.ToString("D"),
                        IFormattable formattable => formattable.ToString(
                            null,
                            CultureInfo.InvariantCulture
                        ),
                        _ => value.ToString()!,
                    };
                    return text.Length.ToString(CultureInfo.InvariantCulture) + ":" + text;
                })
        );

    private static string Encode(object row) =>
        row switch
        {
            BrewPlanEquipmentRow value => BrewPlanResourcesFixtureData.EncodeEquipment(value),
            WaterProfileRow value => BrewPlanResourcesFixtureData.EncodeWaterProfile(value),
            BrewPlanWaterRow value => BrewPlanResourcesFixtureData.EncodeWaterGroup(value),
            BrewPlanIngredientRow value => BrewPlanReadFixtureData.EncodeBrewPlanIngredient(value),
            BrewPlanWaterAdditionRow value => BrewPlanResourcesFixtureData.EncodeWaterAddition(
                value
            ),
            _ => throw new ArgumentException("Unexpected row"),
        };

    private static void EncodeNull(string kind)
    {
        _ = kind switch
        {
            nameof(BrewPlanEquipmentRow) => BrewPlanResourcesFixtureData.EncodeEquipment(null!),
            nameof(WaterProfileRow) => BrewPlanResourcesFixtureData.EncodeWaterProfile(null!),
            nameof(BrewPlanWaterRow) => BrewPlanResourcesFixtureData.EncodeWaterGroup(null!),
            nameof(BrewPlanIngredientRow) => BrewPlanReadFixtureData.EncodeBrewPlanIngredient(
                null!
            ),
            nameof(BrewPlanWaterAdditionRow) => BrewPlanResourcesFixtureData.EncodeWaterAddition(
                null!
            ),
            _ => throw new ArgumentException("Unexpected row kind", nameof(kind)),
        };
    }
}
