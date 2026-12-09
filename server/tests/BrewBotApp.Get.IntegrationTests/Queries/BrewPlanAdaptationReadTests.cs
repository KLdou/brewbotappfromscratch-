using BrewBotApp.Application.BrewPlans.Models.Commands;
using BrewBotApp.Application.BrewPlans.Models.Queries;
using BrewBotApp.Application.BrewPlans.Models.Results;
using BrewBotApp.Application.BrewPlans.Queries;
using BrewBotApp.Application.Common.Queries;
using BrewBotApp.BrewingCalculations.Common;
using BrewBotApp.TestSupport.Fixtures.Reads;
using Xunit;
using static BrewBotApp.Get.IntegrationTests.Queries.BrewPlanReadTestSupport;

namespace BrewBotApp.Get.IntegrationTests.Queries;

public sealed class BrewPlanAdaptationReadTests(PersistentGetFixture fixture)
    : IClassFixture<PersistentGetFixture>
{
    private readonly PersistentGetFixture fixture = fixture;

    [Fact, Trait("GetScenario", "plans.adaptation")]
    public async Task PreviewAdaptationAsync_scales_recipe_and_checks_stock_with_zero_mutations()
    {
        var session = this.fixture.CreateSession(new TestActor(ReadFixtureIds.OwnerA));
        var queries = session.GetRequiredService<IBrewPlanAdaptationQueries>();

        var result = await queries.PreviewAdaptationAsync(
            new BrewPlanAdaptationPreviewQuery(
                ReadFixtureIds.OwnerARecipeVersion,
                TargetVolumeMl: 25000m,
                TargetVolumeBasis: "IntoFermenter"
            )
        );

        Assert.True(result.IsSuccess, $"Unexpected error: {result.Error}");
        var preview = Assert.IsType<BrewPlanAdaptationPreview>(result.Value);
        Assert.Equal(ReadFixtureIds.OwnerARecipeVersion, preview.SourceRecipeVersionId);
        Assert.Equal(25000m, preview.TargetVolumeMl);
        Assert.NotEmpty(preview.Ingredients);
        Assert.NotEmpty(preview.Availability);
        Assert.NotNull(preview.CalculatedTargets);

        session.Recorder.AssertZeroMutations();
        Assert.Empty(session.Context.ChangeTracker.Entries());
    }

    [Fact, Trait("GetScenario", "plans.adaptation")]
    public async Task PreviewAdaptationAsync_rejects_cross_owner_recipe_and_equipment_without_leaking_data()
    {
        var session = this.fixture.CreateSession(new TestActor(ReadFixtureIds.OwnerA));
        var queries = session.GetRequiredService<IBrewPlanAdaptationQueries>();

        var foreignRecipe = await queries.PreviewAdaptationAsync(
            new BrewPlanAdaptationPreviewQuery(ReadFixtureIds.OwnerBRecipeVersion)
        );
        Assert.False(foreignRecipe.IsSuccess);
        Assert.Equal(QueryFailureKind.NotFound, foreignRecipe.Error!.Kind);

        var foreignEquipment = await queries.PreviewAdaptationAsync(
            new BrewPlanAdaptationPreviewQuery(
                ReadFixtureIds.OwnerARecipeVersion,
                SelectedEquipment:
                [
                    new BrewPlanEquipmentSelectionInput(
                        ReadFixtureIds.OwnerBEquipmentKettleA,
                        "Boil",
                        null
                    ),
                ]
            )
        );
        Assert.False(foreignEquipment.IsSuccess);
        Assert.Equal(QueryFailureKind.NotFound, foreignEquipment.Error!.Kind);

        session.Recorder.AssertZeroMutations();
        Assert.Empty(session.Context.ChangeTracker.Entries());
    }

    [Fact, Trait("GetScenario", "plans.substitution")]
    public async Task CalculateIngredientSubstitutionAsync_scales_aa_against_owned_package_and_enforces_ownership()
    {
        var session = this.fixture.CreateSession(new TestActor(ReadFixtureIds.OwnerA));
        var queries = session.GetRequiredService<IBrewPlanAdaptationQueries>();

        // Plan2 / Revision2 / Ingredient2 is SaazHop (50 g @ 4.5% AA); OwnerAMagnumPackage is 100 g @ 14.5% AA.
        var scaledRes = await queries.CalculateIngredientSubstitutionAsync(
            new BrewPlanSubstitutionQuery(
                BrewPlanId: P(2),
                PlanIngredientId: I(2),
                RevisionId: R(2),
                ReplacementPackageId: ReadFixtureIds.OwnerAMagnumPackage
            )
        );

        Assert.True(scaledRes.IsSuccess, $"Unexpected error: {scaledRes.Error}");
        var calc = Assert.IsType<BrewPlanSubstitutionCalculation>(scaledRes.Value);
        Assert.Equal(P(2), calc.BrewPlanId);
        Assert.Equal(I(2), calc.PlanIngredientId);
        Assert.Equal(50m, calc.OriginalAmount);
        Assert.Equal("g", calc.OriginalUnit);
        Assert.True(calc.RecommendedAmount.HasValue);
        var expected = decimal.Round(50m * 4.5m / 14.5m, 6, MidpointRounding.AwayFromZero);
        Assert.InRange(calc.RecommendedAmount!.Value, expected - 0.01m, expected + 0.01m);
        Assert.NotNull(calc.PackageAvailability);
        Assert.Equal(100m, calc.PackageAvailability!.CurrentAmount);
        Assert.True(calc.PackageAvailability.FreeAmount >= calc.RecommendedAmount.Value);

        // OwnerABrewPlan / OwnerAPlanIngredientHop has null AlphaAcidPercent -> honest Unavailable report, no guess.
        var unknownAaRes = await queries.CalculateIngredientSubstitutionAsync(
            new BrewPlanSubstitutionQuery(
                BrewPlanId: ReadFixtureIds.OwnerABrewPlan,
                PlanIngredientId: ReadFixtureIds.OwnerAPlanIngredientHop,
                ReplacementPackageId: ReadFixtureIds.OwnerAMagnumPackage
            )
        );
        Assert.True(unknownAaRes.IsSuccess, $"Unexpected error: {unknownAaRes.Error}");
        Assert.Equal(CalculationStatus.Unavailable, unknownAaRes.Value!.Status);
        Assert.Null(unknownAaRes.Value.RecommendedAmount);
        Assert.Contains(
            unknownAaRes.Value.MissingInputs,
            r => string.Equals(r, "OriginalAlphaAcidMissing", StringComparison.Ordinal)
        );

        // Cross-owner plan / package returns NotFound.
        var foreignPlan = await queries.CalculateIngredientSubstitutionAsync(
            new BrewPlanSubstitutionQuery(
                BrewPlanId: ReadFixtureIds.OwnerBBrewPlan,
                PlanIngredientId: ReadFixtureIds.OwnerBPlanIngredient,
                ReplacementPackageId: ReadFixtureIds.OwnerAMagnumPackage
            )
        );
        Assert.False(foreignPlan.IsSuccess);
        Assert.Equal(QueryFailureKind.NotFound, foreignPlan.Error!.Kind);

        var foreignPackage = await queries.CalculateIngredientSubstitutionAsync(
            new BrewPlanSubstitutionQuery(
                BrewPlanId: P(2),
                PlanIngredientId: I(2),
                RevisionId: R(2),
                ReplacementPackageId: ReadFixtureIds.OwnerBPackage
            )
        );
        Assert.False(foreignPackage.IsSuccess);
        Assert.Equal(QueryFailureKind.NotFound, foreignPackage.Error!.Kind);

        session.Recorder.AssertZeroMutations();
        Assert.Empty(session.Context.ChangeTracker.Entries());
    }
}
