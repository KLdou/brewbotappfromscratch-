using BrewBotApp.Application.Common.Queries;
using BrewBotApp.Application.Recipes.Models.Commands;
using BrewBotApp.Application.Recipes.Models.Queries;
using BrewBotApp.Application.Recipes.Models.Results;
using BrewBotApp.BrewingCalculations.Common;
using BrewBotApp.TestSupport.Fixtures.Reads;
using Xunit;

namespace BrewBotApp.Get.IntegrationTests.Queries;

public sealed class RecipePreviewReadTests(PersistentGetFixture fixture)
    : IClassFixture<PersistentGetFixture>
{
    private readonly PersistentGetFixture fixture = fixture;

    [Fact]
    [Trait("GetScenario", "recipes.preview")]
    public async Task Owner_can_preview_and_calculate_recipe_with_persistent_catalog_and_zero_mutations()
    {
        var queries = this.fixture.RecipePreviewQueriesFor(
            ReadFixtureIds.OwnerA,
            out var recorder,
            out var context
        );

        var result = await queries.PreviewAndCalculateAsync(
            new RecipePreviewQuery(
                Name: "Fixture Bohemian Pilsner",
                BeerStyleId: ReadFixtureIds.BohemianPilsnerStyle,
                Targets: new RecipeTargetsInput(
                    TargetVolumeMl: 20000m,
                    TargetVolumeBasis: "IntoFermenter",
                    EfficiencyPercent: 75m,
                    EfficiencyBasis: "IntoFermenter"
                ),
                Ingredients:
                [
                    new RecipeIngredientInput(
                        "Pilsner",
                        4500m,
                        "g",
                        0,
                        "Mash",
                        ClientKey: "m1",
                        CanonicalIngredientId: ReadFixtureIds.PilsnerMalt,
                        ColorEbc: 3.5m,
                        ExtractPercent: 80m,
                        ExtractBasis: "DryBasis",
                        MoisturePercent: 4m
                    ),
                    new RecipeIngredientInput(
                        "Saaz",
                        50m,
                        "g",
                        1,
                        "Boil",
                        ClientKey: "h1",
                        CanonicalIngredientId: ReadFixtureIds.SaazHop,
                        Form: "Pellet",
                        AlphaAcidPercent: 3.5m
                    ),
                    new RecipeIngredientInput(
                        "US-05",
                        1m,
                        "each",
                        2,
                        "Fermentation",
                        ClientKey: "y1",
                        CanonicalIngredientId: ReadFixtureIds.Us05Yeast
                    ),
                ],
                Steps:
                [
                    new RecipeStepInput(
                        "Timed",
                        0,
                        "Boil 60 min",
                        ClientKey: "boil",
                        DurationSeconds: 3600
                    ),
                    new RecipeStepInput(
                        "Action",
                        0,
                        "Add Saaz",
                        ParentStepClientKey: "boil",
                        IngredientClientKey: "h1",
                        RelativeOffsetSeconds: 0
                    ),
                ],
                PreBoilVolumeMl: 23000m,
                YeastApparentAttenuationPercent: 78m
            )
        );

        Assert.True(result.IsSuccess, $"Unexpected error: {result.Error}");
        recorder.AssertZeroMutations();
        Assert.Empty(context.ChangeTracker.Entries());

        var preview = result.Value!;
        Assert.Equal(CalculationStatus.Success, preview.Status);
        Assert.NotNull(preview.BeerStyle);
        Assert.Equal("3B", preview.BeerStyle!.Code);
        Assert.NotNull(preview.StyleComparison);
        Assert.Equal(RecipeStyleMetricStatus.InRange, preview.StyleComparison!.OgBrix.Status);
        Assert.True(preview.ReadyToSave);
        Assert.All(preview.Ingredients, i => Assert.False(i.RequiresCanonicalMapping));

        recorder.Reset();
        var inactiveCanonical = await queries.PreviewAndCalculateAsync(
            new RecipePreviewQuery([
                new RecipeIngredientInput(
                    "Inactive Hops",
                    20m,
                    "g",
                    0,
                    "Boil",
                    CanonicalIngredientId: ReadFixtureIds.InactiveNobleHops
                ),
            ])
        );
        Assert.Equal(
            new QueryError(QueryFailureKind.NotFound, "CanonicalIngredientId"),
            inactiveCanonical.Error
        );
        recorder.AssertZeroMutations();
        Assert.Empty(context.ChangeTracker.Entries());
    }
}
