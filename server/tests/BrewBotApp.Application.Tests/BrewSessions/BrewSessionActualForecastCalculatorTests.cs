using BrewBotApp.Application.BrewSessions;
using BrewBotApp.Application.BrewSessions.Models.Queries;
using BrewBotApp.Application.BrewSessions.Models.Results;
using BrewBotApp.BrewingCalculations.Recipes;

namespace BrewBotApp.Application.Tests.BrewSessions;

public sealed class BrewSessionActualForecastCalculatorTests
{
    private static readonly Guid sessionId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid planId = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly Guid revId = Guid.Parse("33333333-3333-3333-3333-333333333333");

    private readonly IBrewRecipeAndBatchCalculator calculator = new BrewRecipeAndBatchCalculator();

    [Fact]
    public void Compute_returns_null_predictions_and_diagnostic_when_session_has_no_actual_usages()
    {
        var source = CreateSource([]);
        var forecast = BrewSessionActualForecastCalculator.Compute(
            source,
            new BrewSessionActualForecastQuery(sessionId),
            this.calculator
        );

        Assert.Equal(0, forecast.ActualUsageCount);
        Assert.Null(forecast.PredictedIntoFermenterMl);
        Assert.Null(forecast.PredictedIbu);
        Assert.Contains("NoActualIngredients", forecast.Diagnostics);
    }

    [Fact]
    public void Compute_recalculates_achievable_volume_for_reduced_grain_bill_and_flags_unknown_hop_alpha()
    {
        var maltUsageId = Guid.NewGuid();
        var hopUsageId = Guid.NewGuid();
        var source = CreateSource([
            new BrewSessionForecastUsageInput(
                maltUsageId,
                Guid.NewGuid(),
                Guid.NewGuid(),
                "Pilsner Malt",
                Guid.NewGuid(),
                Amount: 4000m,
                Unit: "g",
                IngredientKind: "Malt",
                Form: "Grain",
                AlphaAcidPercent: null,
                ColorEbc: 4m,
                ExtractPercent: 80m,
                ExtractBasis: "DryBasis",
                MoisturePercent: 4m,
                DensityGPerMl: null,
                ReferenceExtractPercent: null,
                ReferenceExtractBasis: null,
                ReferenceColorEbc: null,
                PlanStage: "Mash",
                PlannedDurationSeconds: 3600,
                PlannedRelativeOffsetSeconds: null,
                PlannedWhirlpoolTemperatureC: null,
                PlannedTotalBoilDurationSeconds: 3600
            ),
            new BrewSessionForecastUsageInput(
                hopUsageId,
                Guid.NewGuid(),
                Guid.NewGuid(),
                "Mystery Hop",
                Guid.NewGuid(),
                Amount: 25m,
                Unit: "g",
                IngredientKind: "Hop",
                Form: "Pellet",
                AlphaAcidPercent: null,
                ColorEbc: null,
                ExtractPercent: null,
                ExtractBasis: null,
                MoisturePercent: null,
                DensityGPerMl: null,
                ReferenceExtractPercent: null,
                ReferenceExtractBasis: null,
                ReferenceColorEbc: null,
                PlanStage: "Boil",
                PlannedDurationSeconds: 3600,
                PlannedRelativeOffsetSeconds: 0,
                PlannedWhirlpoolTemperatureC: null,
                PlannedTotalBoilDurationSeconds: 3600
            ),
        ]);

        var forecast = BrewSessionActualForecastCalculator.Compute(
            source,
            new BrewSessionActualForecastQuery(sessionId),
            this.calculator
        );

        Assert.Equal(2, forecast.ActualUsageCount);
        Assert.Equal(1, forecast.FermentableUsageCount);
        Assert.Equal(1, forecast.HopUsageCount);
        Assert.NotNull(forecast.PredictedIntoFermenterMl);
        Assert.True(forecast.PredictedIntoFermenterMl < 25000m);
        Assert.True(forecast.VolumeDeltaFromPlanMl < 0m);
        Assert.NotNull(forecast.PredictedColorEbc);
        Assert.True(forecast.IsBitternessIncomplete);
        Assert.Null(forecast.PredictedIbu);
    }

    private static BrewSessionForecastSourceContext CreateSource(
        IReadOnlyList<BrewSessionForecastUsageInput> usages
    ) =>
        new(
            sessionId,
            "Brewing",
            planId,
            revId,
            "Test Plan",
            TargetVolumeMl: 25000m,
            TargetVolumeBasis: "IntoFermenter",
            TargetOgBrix: 12.5m,
            TargetFgBrix: 3.0m,
            TargetIbu: 30m,
            TargetColorEbc: 10m,
            TargetAbvPercent: 5.2m,
            PlanEfficiencyPercent: 75m,
            PlanEfficiencyBasis: "IntoFermenter",
            PlanKettleLossMl: 1000m,
            YeastApparentAttenuationPercent: 76m,
            Usages: usages
        );
}
