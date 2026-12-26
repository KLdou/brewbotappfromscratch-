using System.Globalization;
using BrewBotApp.Application.BrewSessions;
using BrewBotApp.Application.BrewSessions.Models.Queries;
using BrewBotApp.Application.BrewSessions.Models.Results;
using BrewBotApp.BrewingCalculations.Common;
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

    [Theory]
    [InlineData("Fermentation")]
    [InlineData("Packaging")]
    public void Cold_side_hop_stages_alone_do_not_flag_bitterness_incomplete_even_without_gravity_aa_or_timing(
        string stage
    )
    {
        var malt = CreateMaltUsage();
        var coldHop = CreateHopUsage(stage: stage, alphaAcid: null, durationSeconds: null);
        var source = CreateSource([malt, coldHop]) with { PlanKettleLossMl = 1000m };

        var forecast = BrewSessionActualForecastCalculator.Compute(
            source,
            new BrewSessionActualForecastQuery(sessionId, PreBoilVolumeMl: 25000m),
            this.calculator
        );

        Assert.False(forecast.IsBitternessIncomplete);
        Assert.Equal(0m, forecast.PredictedIbu);
        Assert.Empty(forecast.ExcludedUsageIds);
        Assert.DoesNotContain(
            forecast.Diagnostics,
            d => d.StartsWith("MissingHopTiming:", StringComparison.Ordinal)
        );
        Assert.DoesNotContain(
            forecast.Diagnostics,
            d => d.StartsWith("UnresolvedHopStage:", StringComparison.Ordinal)
        );
    }

    [Theory]
    [InlineData("Mash")]
    [InlineData("WaterTreatment")]
    [InlineData("Other")]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("DryHop")]
    [InlineData("boil")]
    public void Unsupported_missing_or_unrecognized_hop_stage_is_unresolved_not_boil_even_with_positive_duration(
        string? stage
    )
    {
        var malt = CreateMaltUsage();
        var hop = CreateHopUsage(stage: stage, alphaAcid: 8m, durationSeconds: 3600);
        var spy = new SpyRecipeCalculator();

        var forecast = BrewSessionActualForecastCalculator.Compute(
            CreateSource([malt, hop]),
            new BrewSessionActualForecastQuery(sessionId, PreBoilVolumeMl: 25000m),
            spy
        );

        Assert.True(forecast.IsBitternessIncomplete);
        Assert.Null(forecast.PredictedIbu);
        Assert.Equal([hop.UsageId], forecast.ExcludedUsageIds);
        Assert.Contains($"UnresolvedHopStage:{hop.UsageId}", forecast.Diagnostics);
        Assert.Empty(spy.LastSummaryRequest!.HopAdditions);
        // Independent metrics preserved
        Assert.NotNull(forecast.PredictedIntoFermenterMl);
        Assert.NotNull(forecast.PredictedColorEbc);
        Assert.NotNull(forecast.PredictedFgSg);
        Assert.NotNull(forecast.PredictedAbvPercent);
    }

    [Fact]
    public void Boil_explicit_zero_is_valid_while_offset_excess_is_unresolved_and_never_clamped_to_zero()
    {
        var malt = CreateMaltUsage();
        var explicitZero = CreateHopUsage(
            stage: "Boil",
            alphaAcid: 8m,
            durationSeconds: 0,
            relativeOffsetSeconds: 3000,
            totalBoilSeconds: 3600
        );
        var spyZero = new SpyRecipeCalculator();
        var zeroRes = BrewSessionActualForecastCalculator.Compute(
            CreateSource([malt, explicitZero]),
            new BrewSessionActualForecastQuery(sessionId, PreBoilVolumeMl: 25000m),
            spyZero
        );
        var capturedZero = Assert.Single(spyZero.LastSummaryRequest!.HopAdditions);
        Assert.Equal(TimeSpan.Zero, capturedZero.BoilTime);
        Assert.False(zeroRes.IsBitternessIncomplete);
        Assert.Equal(0m, zeroRes.PredictedIbu);
        Assert.Contains("FlameoutHopNotModeledWarning", zeroRes.Diagnostics);
        var zeroAssumption = Assert.Single(
            zeroRes.Assumptions,
            a => a.Key == $"HopTiming:{explicitZero.UsageId}"
        );
        Assert.Equal("BrewPlanSnapshot", zeroAssumption.Source);
        Assert.Contains("0 s", zeroAssumption.Value, StringComparison.Ordinal);

        // Offset > parent without explicit duration MUST be unresolved, NOT clamped to 0
        var excessOffset = CreateHopUsage(
            stage: "Boil",
            alphaAcid: 8m,
            durationSeconds: null,
            relativeOffsetSeconds: 4000,
            totalBoilSeconds: 3600
        );
        var spyExcess = new SpyRecipeCalculator();
        var excessRes = BrewSessionActualForecastCalculator.Compute(
            CreateSource([malt, excessOffset]),
            new BrewSessionActualForecastQuery(sessionId, PreBoilVolumeMl: 25000m),
            spyExcess
        );
        Assert.True(excessRes.IsBitternessIncomplete);
        Assert.Null(excessRes.PredictedIbu);
        Assert.Equal([excessOffset.UsageId], excessRes.ExcludedUsageIds);
        Assert.Contains($"MissingHopTiming:{excessOffset.UsageId}", excessRes.Diagnostics);
        Assert.Empty(spyExcess.LastSummaryRequest!.HopAdditions);
    }

    [Fact]
    public void Whirlpool_missing_temperature_never_infers_85c_and_zero_time_is_missing_timing()
    {
        var previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("ru-RU");

            var malt = CreateMaltUsage();
            var wpNoTemp = CreateHopUsage(
                stage: "Whirlpool",
                alphaAcid: 10m,
                durationSeconds: 1200,
                whirlpoolTempC: null
            );
            var spyNoTemp = new SpyRecipeCalculator();
            var resNoTemp = BrewSessionActualForecastCalculator.Compute(
                CreateSource([malt, wpNoTemp]),
                new BrewSessionActualForecastQuery(sessionId, PreBoilVolumeMl: 25000m),
                spyNoTemp
            );
            var capturedNoTemp = Assert.Single(spyNoTemp.LastSummaryRequest!.HopAdditions);
            Assert.Equal(TimeSpan.FromSeconds(1200), capturedNoTemp.WhirlpoolTime);
            Assert.Null(capturedNoTemp.WhirlpoolTemperatureC);
            Assert.True(resNoTemp.IsBitternessIncomplete);
            Assert.Null(resNoTemp.PredictedIbu);
            Assert.Contains(DiagnosticCodes.MissingWhirlpoolTemperature, resNoTemp.Diagnostics);
            Assert.Equal([wpNoTemp.UsageId], resNoTemp.ExcludedUsageIds);

            var wpZero = CreateHopUsage(
                stage: "Whirlpool",
                alphaAcid: 10m,
                durationSeconds: 0,
                whirlpoolTempC: 80m
            );
            var resZero = BrewSessionActualForecastCalculator.Compute(
                CreateSource([malt, wpZero]),
                new BrewSessionActualForecastQuery(sessionId, PreBoilVolumeMl: 25000m),
                this.calculator
            );
            Assert.True(resZero.IsBitternessIncomplete);
            Assert.Null(resZero.PredictedIbu);
            Assert.Contains($"MissingHopTiming:{wpZero.UsageId}", resZero.Diagnostics);
            Assert.Equal([wpZero.UsageId], resZero.ExcludedUsageIds);

            // Valid whirlpool hop records invariant assumption with planned seconds and temp
            var wpValid = CreateHopUsage(
                stage: "Whirlpool",
                alphaAcid: 10m,
                durationSeconds: 1200,
                whirlpoolTempC: 78.5m
            );
            var spyValid = new SpyRecipeCalculator();
            var resValid = BrewSessionActualForecastCalculator.Compute(
                CreateSource([malt, wpValid]),
                new BrewSessionActualForecastQuery(sessionId, PreBoilVolumeMl: 25000m),
                spyValid
            );
            Assert.False(resValid.IsBitternessIncomplete);
            Assert.True(resValid.PredictedIbu is > 0m);
            var timingAssumption = Assert.Single(
                resValid.Assumptions,
                a => a.Key == $"HopTiming:{wpValid.UsageId}"
            );
            Assert.Equal("BrewPlanSnapshot", timingAssumption.Source);
            Assert.Contains("1200 s", timingAssumption.Value, StringComparison.Ordinal);
            Assert.Contains("78.5", timingAssumption.Value, StringComparison.Ordinal);
            Assert.DoesNotContain(",", timingAssumption.Value, StringComparison.Ordinal);
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    [Fact]
    public void Mixed_boil_and_cold_side_hops_compute_only_boil_ibu_without_incomplete_flag()
    {
        var malt = CreateMaltUsage();
        var boilHop = CreateHopUsage(stage: "Boil", alphaAcid: 8m, durationSeconds: 600);
        var dryHop = CreateHopUsage(stage: "Fermentation", alphaAcid: null, durationSeconds: null);
        var boilOnly = BrewSessionActualForecastCalculator.Compute(
            CreateSource([malt, boilHop]),
            new BrewSessionActualForecastQuery(sessionId, PreBoilVolumeMl: 25000m),
            this.calculator
        );
        var mixed = BrewSessionActualForecastCalculator.Compute(
            CreateSource([malt, boilHop, dryHop]),
            new BrewSessionActualForecastQuery(sessionId, PreBoilVolumeMl: 25000m),
            this.calculator
        );
        Assert.False(mixed.IsBitternessIncomplete);
        Assert.Equal(boilOnly.PredictedIbu, mixed.PredictedIbu);
        Assert.Empty(mixed.ExcludedUsageIds);
    }

    private static BrewSessionForecastUsageInput CreateMaltUsage() =>
        new(
            Guid.NewGuid(),
            Guid.NewGuid(),
            Guid.NewGuid(),
            "Pilsner Malt",
            Guid.NewGuid(),
            4000m,
            "g",
            "Malt",
            "Grain",
            null,
            4m,
            80m,
            "DryBasis",
            4m,
            null,
            null,
            null,
            null,
            "Mash",
            3600,
            null,
            null,
            null
        );

    private static BrewSessionForecastUsageInput CreateHopUsage(
        string? stage,
        decimal? alphaAcid,
        int? durationSeconds,
        int? relativeOffsetSeconds = null,
        int? totalBoilSeconds = null,
        decimal? whirlpoolTempC = null
    ) =>
        new(
            Guid.NewGuid(),
            Guid.NewGuid(),
            Guid.NewGuid(),
            "Cascade",
            Guid.NewGuid(),
            25m,
            "g",
            "Hop",
            "Pellet",
            alphaAcid,
            null,
            null,
            null,
            null,
            null,
            null,
            null,
            null,
            stage,
            durationSeconds,
            relativeOffsetSeconds,
            whirlpoolTempC,
            totalBoilSeconds
        );

    private sealed class SpyRecipeCalculator : IBrewRecipeAndBatchCalculator
    {
        private readonly BrewRecipeAndBatchCalculator inner = new();

        public RecipeSummaryRequest? LastSummaryRequest { get; private set; }

        public CalculationResult<OriginalGravityData> CalculateOriginalGravity(
            OriginalGravityRequest request
        ) => this.inner.CalculateOriginalGravity(request);

        public CalculationResult<BatchRecalculationData> RecalculateBatchForGrainBillChange(
            BatchRecalculationRequest request
        ) => this.inner.RecalculateBatchForGrainBillChange(request);

        public CalculationResult<BitternessData> CalculateBitterness(BitternessRequest request) =>
            this.inner.CalculateBitterness(request);

        public CalculationResult<ColorData> CalculateColor(ColorRequest request) =>
            this.inner.CalculateColor(request);

        public CalculationResult<FermentationAndAlcoholData> CalculateFermentationAndAlcohol(
            FermentationAndAlcoholRequest request
        ) => this.inner.CalculateFermentationAndAlcohol(request);

        public CalculationResult<HopSubstitutionData> SubstituteHop(
            HopSubstitutionRequest request
        ) => this.inner.SubstituteHop(request);

        public CalculationResult<FermentableSubstitutionData> SubstituteFermentable(
            FermentableSubstitutionRequest request
        ) => this.inner.SubstituteFermentable(request);

        public CalculationResult<HopAgingData> CalculateAgedHopAlphaAcid(HopAgingRequest request) =>
            this.inner.CalculateAgedHopAlphaAcid(request);

        public CalculationResult<RecipeScalingData> ScaleRecipe(RecipeScalingRequest request) =>
            this.inner.ScaleRecipe(request);

        public CalculationResult<RecipeSummaryData> CalculateRecipeSummary(
            RecipeSummaryRequest request
        )
        {
            this.LastSummaryRequest = request;
            return this.inner.CalculateRecipeSummary(request);
        }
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
