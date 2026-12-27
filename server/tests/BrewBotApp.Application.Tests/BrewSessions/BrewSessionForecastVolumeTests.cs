using System.Globalization;
using BrewBotApp.Application.BrewSessions;
using BrewBotApp.Application.BrewSessions.Models.Queries;
using BrewBotApp.Application.BrewSessions.Models.Results;
using BrewBotApp.BrewingCalculations.Common;
using BrewBotApp.BrewingCalculations.Recipes;

namespace BrewBotApp.Application.Tests.BrewSessions;

public sealed class BrewSessionForecastVolumeTests
{
    private static readonly Guid sessionId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid planId = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly Guid revId = Guid.Parse("33333333-3333-3333-3333-333333333333");

    [Theory]
    [InlineData("IntoFermenter")]
    [InlineData("MashExtraction")]
    public void PostBoil_22L_minus_2L_loss_equals_IntoFermenter_20L_and_preserves_raw_targets(
        string effBasis
    )
    {
        var calc = new BrewRecipeAndBatchCalculator();
        var postBoilSrc = CreateSource(
            targetVolumeMl: 22000m,
            targetVolumeBasis: "PostBoil",
            planEfficiencyBasis: effBasis,
            planKettleLossMl: 2000m,
            usages: [CreateMaltUsage(4000m)]
        );
        var intoFermSrc = CreateSource(
            targetVolumeMl: 20000m,
            targetVolumeBasis: "IntoFermenter",
            planEfficiencyBasis: effBasis,
            planKettleLossMl: 2000m,
            usages: [CreateMaltUsage(4000m)]
        );

        var query = new BrewSessionActualForecastQuery(
            sessionId,
            EfficiencyBasisOverride: effBasis
        );
        var rPost = BrewSessionActualForecastCalculator.Compute(postBoilSrc, query, calc);
        var rFerm = BrewSessionActualForecastCalculator.Compute(intoFermSrc, query, calc);

        Assert.NotNull(rPost.PredictedIntoFermenterMl);
        Assert.NotNull(rPost.VolumeDeltaFromPlanMl);
        Assert.NotNull(rPost.OgAtOriginalVolumeSg);
        Assert.NotNull(rPost.OgAtOriginalVolumeBrix);
        Assert.NotNull(rPost.PredictedColorEbc);
        Assert.NotNull(rPost.PredictedFgSg);
        Assert.NotNull(rPost.PredictedAbvPercent);

        Assert.Equal(rFerm.PredictedIntoFermenterMl, rPost.PredictedIntoFermenterMl);
        Assert.Equal(rFerm.PredictedPostBoilMl, rPost.PredictedPostBoilMl);
        Assert.Equal(rFerm.VolumeDeltaFromPlanMl, rPost.VolumeDeltaFromPlanMl);
        Assert.Equal(rFerm.OgAtOriginalVolumeSg, rPost.OgAtOriginalVolumeSg);
        Assert.Equal(rFerm.OgAtOriginalVolumeBrix, rPost.OgAtOriginalVolumeBrix);
        Assert.Equal(rFerm.PredictedColorEbc, rPost.PredictedColorEbc);
        Assert.Equal(rFerm.PredictedFgSg, rPost.PredictedFgSg);
        Assert.Equal(rFerm.PredictedAbvPercent, rPost.PredictedAbvPercent);

        // Raw planned targets remain unmodified
        Assert.Equal(22000m, rPost.PlannedTargets.TargetVolumeMl);
        Assert.Equal("PostBoil", rPost.PlannedTargets.TargetVolumeBasis);
        Assert.Equal(20000m, rFerm.PlannedTargets.TargetVolumeMl);
        Assert.Equal("IntoFermenter", rFerm.PlannedTargets.TargetVolumeBasis);

        // Conversion assumption recorded with source and resulting volume
        Assert.Contains(rPost.Assumptions, a => a.Key == "TargetVolumeNormalizedToIntoFermenter");
    }

    [Fact]
    public void KettleLoss_override_including_explicit_zero_takes_precedence_and_formats_invariantly()
    {
        var previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("ru-RU");
            var calc = new BrewRecipeAndBatchCalculator();
            var src = CreateSource(
                targetVolumeMl: 22000m,
                targetVolumeBasis: "PostBoil",
                planEfficiencyBasis: "IntoFermenter",
                planKettleLossMl: 2000m,
                usages: [CreateMaltUsage(4000m)]
            );
            var ref22 = CreateSource(
                targetVolumeMl: 22000m,
                targetVolumeBasis: "IntoFermenter",
                planEfficiencyBasis: "IntoFermenter",
                planKettleLossMl: 0m,
                usages: [CreateMaltUsage(4000m)]
            );

            // Explicit zero overrides plan 2000m
            var zeroRes = BrewSessionActualForecastCalculator.Compute(
                src,
                new BrewSessionActualForecastQuery(sessionId, KettleLossMlOverride: 0m),
                calc
            );
            var refRes = BrewSessionActualForecastCalculator.Compute(
                ref22,
                new BrewSessionActualForecastQuery(sessionId, KettleLossMlOverride: 0m),
                calc
            );
            Assert.Equal(refRes.VolumeDeltaFromPlanMl, zeroRes.VolumeDeltaFromPlanMl);
            Assert.Equal(refRes.OgAtOriginalVolumeSg, zeroRes.OgAtOriginalVolumeSg);

            // Fractional override formats with '.' under ru-RU
            var fracRes = BrewSessionActualForecastCalculator.Compute(
                src,
                new BrewSessionActualForecastQuery(sessionId, KettleLossMlOverride: 1500.5m),
                calc
            );
            var assumption = Assert.Single(
                fracRes.Assumptions,
                a => a.Key == "TargetVolumeNormalizedToIntoFermenter"
            );
            Assert.Contains("1500.5", assumption.Value, StringComparison.Ordinal);
            Assert.Contains("20499.5", assumption.Value, StringComparison.Ordinal);
            Assert.DoesNotContain(",", assumption.Value, StringComparison.Ordinal);
            Assert.Equal("ExplicitInput", assumption.Source);
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    [Theory]
    [InlineData("PostBoil", null, "TargetVolumeConversionRequiresKettleLoss")]
    [InlineData("PostBoil", -500, "TargetVolumeInvalidKettleLoss")]
    [InlineData("PostBoil", 22000, "TargetVolumeNotPositiveAfterLoss")]
    [InlineData("PostBoil", 25000, "TargetVolumeNotPositiveAfterLoss")]
    [InlineData("PreBoil", 2000, "TargetVolumeBasisConversionUnavailable:PreBoil")]
    [InlineData("Packaged", 2000, "TargetVolumeBasisConversionUnavailable:Packaged")]
    [InlineData(null, 2000, "TargetVolumeBasisMissing")]
    [InlineData("UnknownBasis", 2000, "TargetVolumeBasisConversionUnavailable:UnknownBasis")]
    public void Non_convertible_volume_basis_or_loss_withholds_delta_and_orig_og_but_keeps_independent_prediction(
        string? basis,
        int? loss,
        string expectedDiagnostic
    )
    {
        var calc = new BrewRecipeAndBatchCalculator();
        var src = CreateSource(
            targetVolumeMl: 22000m,
            targetVolumeBasis: basis,
            planEfficiencyBasis: "IntoFermenter",
            planKettleLossMl: loss.HasValue ? loss.Value : null,
            usages: [CreateMaltUsage(4000m)]
        );

        var res = BrewSessionActualForecastCalculator.Compute(
            src,
            new BrewSessionActualForecastQuery(sessionId),
            calc
        );

        Assert.Null(res.VolumeDeltaFromPlanMl);
        Assert.Null(res.OgAtOriginalVolumeSg);
        Assert.Null(res.OgAtOriginalVolumeBrix);
        Assert.Contains(expectedDiagnostic, res.Diagnostics);
        // Normal IntoFermenter efficiency is NOT suppressed for missing loss; independent prediction & summary survive
        // (negative KettleLossMl is rejected by the shared batch calculator itself).
        if (loss is < 0)
        {
            Assert.Null(res.PredictedIntoFermenterMl);
        }
        else
        {
            Assert.NotNull(res.PredictedIntoFermenterMl);
            Assert.NotNull(res.TargetOgSg);
            Assert.NotNull(res.PredictedColorEbc);
        }
    }

    [Fact]
    public void Hops_only_fallback_uses_normalized_target_and_skips_summary_when_unsafe()
    {
        var spyOk = new SpyCalc();
        var okSrc = CreateSource(
            targetVolumeMl: 22000m,
            targetVolumeBasis: "PostBoil",
            planEfficiencyBasis: "IntoFermenter",
            planKettleLossMl: 2000m,
            usages: [CreateHopUsage()]
        );
        _ = BrewSessionActualForecastCalculator.Compute(
            okSrc,
            new BrewSessionActualForecastQuery(sessionId),
            spyOk
        );
        Assert.Equal(0, spyOk.SummaryCallCount);
        Assert.Equal(1, spyOk.BitternessCallCount);
        Assert.Equal(20000m, spyOk.LastBitternessRequest!.BatchVolumeMl);

        var spyUnsafe = new SpyCalc();
        var unsafeSrc = CreateSource(
            targetVolumeMl: 20000m,
            targetVolumeBasis: "Packaged",
            planEfficiencyBasis: "IntoFermenter",
            planKettleLossMl: 2000m,
            usages: [CreateHopUsage()]
        );
        var unsafeRes = BrewSessionActualForecastCalculator.Compute(
            unsafeSrc,
            new BrewSessionActualForecastQuery(sessionId),
            spyUnsafe
        );
        Assert.Equal(0, spyUnsafe.SummaryCallCount);
        Assert.Equal(0, spyUnsafe.BitternessCallCount);
        Assert.Contains("SummaryVolumeUnavailable", unsafeRes.Diagnostics);
    }

    [Fact]
    public void MashExtraction_with_missing_kettle_loss_retains_post_boil_and_withholds_aliased_fermenter_metrics_and_summary()
    {
        var spy = new SpyCalc();
        var src = CreateSource(
            targetVolumeMl: 20000m,
            targetVolumeBasis: "IntoFermenter",
            planEfficiencyBasis: "MashExtraction",
            planKettleLossMl: null,
            usages: [CreateMaltUsage(4000m)]
        );

        var res = BrewSessionActualForecastCalculator.Compute(
            src,
            new BrewSessionActualForecastQuery(sessionId),
            spy
        );

        Assert.NotNull(res.PredictedPostBoilMl);
        Assert.NotNull(res.TargetOgSg);
        Assert.Null(res.PredictedIntoFermenterMl);
        Assert.Null(res.VolumeDeltaFromPlanMl);
        Assert.Null(res.OgAtOriginalVolumeSg);
        Assert.Null(res.OgAtOriginalVolumeBrix);
        Assert.Equal(0, spy.SummaryCallCount);
        Assert.Null(spy.LastBatchRequest!.OriginalTargetVolumeMl);
        Assert.Contains("MashExtractionRequiresKettleLossForFermenterVolume", res.Diagnostics);
        Assert.DoesNotContain(res.Assumptions, a => a.Key == "MashExtractionVolumeBasis");
        Assert.DoesNotContain(
            res.Assumptions,
            a =>
                a.Value.Contains(
                    "PredictedIntoFermenterMl equals post-boil",
                    StringComparison.Ordinal
                )
                || (
                    a.Notes is not null
                    && a.Notes.Contains(
                        "PredictedIntoFermenterMl equals post-boil",
                        StringComparison.Ordinal
                    )
                )
        );
        Assert.NotEmpty(res.Assumptions);
        Assert.Contains(
            res.Assumptions,
            a => a.Key.Contains("Efficiency", StringComparison.Ordinal)
        );
    }

    [Fact]
    public void MashExtraction_with_explicit_zero_kettle_loss_computes_fermenter_volume_and_runs_summary()
    {
        var spy = new SpyCalc();
        var src = CreateSource(
            targetVolumeMl: 20000m,
            targetVolumeBasis: "IntoFermenter",
            planEfficiencyBasis: "MashExtraction",
            planKettleLossMl: 0m,
            usages: [CreateMaltUsage(4000m)]
        );

        var res = BrewSessionActualForecastCalculator.Compute(
            src,
            new BrewSessionActualForecastQuery(sessionId),
            spy
        );

        Assert.NotNull(res.PredictedPostBoilMl);
        Assert.NotNull(res.PredictedIntoFermenterMl);
        Assert.Equal(res.PredictedPostBoilMl, res.PredictedIntoFermenterMl);
        Assert.Equal(1, spy.SummaryCallCount);
        Assert.Equal(res.PredictedIntoFermenterMl, spy.LastSummaryRequest!.TargetVolumeMl);
        Assert.DoesNotContain(
            "MashExtractionRequiresKettleLossForFermenterVolume",
            res.Diagnostics
        );
        Assert.DoesNotContain(res.Assumptions, a => a.Key == "MashExtractionVolumeBasis");
    }

    [Fact]
    public void Missing_loss_remains_visible_when_batch_returns_no_data()
    {
        var source = CreateSource(
            targetVolumeMl: 20000m,
            targetVolumeBasis: "IntoFermenter",
            planEfficiencyBasis: "MashExtraction",
            planKettleLossMl: null,
            usages: [CreateMaltUsage(4000m)]
        ) with
        {
            TargetOgBrix = 0m,
        };
        var spy = new SpyCalc();
        var result = BrewSessionActualForecastCalculator.Compute(
            source,
            new BrewSessionActualForecastQuery(sessionId),
            spy
        );

        Assert.Null(result.TargetOgSg);
        Assert.Equal(0, spy.SummaryCallCount);
        Assert.Contains("MashExtractionRequiresKettleLossForFermenterVolume", result.Diagnostics);
    }

    [Fact]
    public void Missing_target_volume_reports_TargetVolumeMissing_and_preserves_independent_prediction()
    {
        var calc = new BrewRecipeAndBatchCalculator();
        var source = CreateSource(
            targetVolumeMl: null,
            targetVolumeBasis: null,
            planEfficiencyBasis: "IntoFermenter",
            planKettleLossMl: 2000m,
            usages: [CreateMaltUsage(4000m)]
        );

        var result = BrewSessionActualForecastCalculator.Compute(
            source,
            new BrewSessionActualForecastQuery(sessionId),
            calc
        );

        Assert.Single(
            result.Diagnostics,
            d => string.Equals(d, "TargetVolumeMissing", StringComparison.Ordinal)
        );
        Assert.DoesNotContain("TargetVolumeBasisMissing", result.Diagnostics);
        Assert.DoesNotContain("TargetVolumeNotPositive", result.Diagnostics);
        Assert.True(result.PredictedIntoFermenterMl > 0m);
        Assert.NotNull(result.TargetOgSg);
        Assert.NotNull(result.PredictedColorEbc);
        Assert.NotNull(result.PredictedFgSg);
        Assert.NotNull(result.PredictedAbvPercent);
        Assert.Null(result.OgAtOriginalVolumeSg);
        Assert.Null(result.OgAtOriginalVolumeBrix);
        Assert.Null(result.VolumeDeltaFromPlanMl);
        Assert.Null(result.PlannedTargets.TargetVolumeMl);
        Assert.Null(result.PlannedTargets.TargetVolumeBasis);
    }

    [Fact]
    public void Missing_target_volume_with_no_usages_keeps_NoActualIngredients_early_return_without_TargetVolumeMissing()
    {
        var spy = new SpyCalc();
        var source = CreateSource(
            targetVolumeMl: null,
            targetVolumeBasis: null,
            planEfficiencyBasis: "IntoFermenter",
            planKettleLossMl: 2000m,
            usages: []
        );

        var result = BrewSessionActualForecastCalculator.Compute(
            source,
            new BrewSessionActualForecastQuery(sessionId),
            spy
        );

        Assert.Contains("NoActualIngredients", result.Diagnostics);
        Assert.DoesNotContain("TargetVolumeMissing", result.Diagnostics);
        Assert.Null(spy.LastBatchRequest);
        Assert.Equal(0, spy.SummaryCallCount);
        Assert.Null(result.PlannedTargets.TargetVolumeMl);
        Assert.Null(result.PlannedTargets.TargetVolumeBasis);
    }

    [Theory]
    [InlineData("IntoFermenter")]
    [InlineData("MashExtraction")]
    public void PostBoil_normalization_passes_normalized_target_to_batch_and_predicted_volume_to_summary(
        string effBasis
    )
    {
        var spy = new SpyCalc();
        var source = CreateSource(
            targetVolumeMl: 22000m,
            targetVolumeBasis: "PostBoil",
            planEfficiencyBasis: effBasis,
            planKettleLossMl: 2000m,
            usages: [CreateMaltUsage(4000m)]
        );

        var result = BrewSessionActualForecastCalculator.Compute(
            source,
            new BrewSessionActualForecastQuery(sessionId, EfficiencyBasisOverride: effBasis),
            spy
        );

        Assert.NotNull(spy.LastBatchRequest);
        Assert.Equal(20000m, spy.LastBatchRequest.OriginalTargetVolumeMl);
        Assert.Equal(1, spy.SummaryCallCount);
        Assert.NotNull(result.PredictedIntoFermenterMl);
        Assert.True(result.PredictedIntoFermenterMl.Value > 0m);
        Assert.NotEqual(20000m, result.PredictedIntoFermenterMl.Value);
        Assert.Equal(result.PredictedIntoFermenterMl.Value, spy.LastSummaryRequest!.TargetVolumeMl);
    }

    [Fact]
    public void PostBoil_normalization_assumption_preserves_full_decimal_precision_invariantly()
    {
        var previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("ru-RU");

            var spy = new SpyCalc();
            var src = CreateSource(
                targetVolumeMl: 22000m,
                targetVolumeBasis: "PostBoil",
                planEfficiencyBasis: "IntoFermenter",
                planKettleLossMl: 2000m,
                usages: [CreateMaltUsage(4000m)]
            );

            var res = BrewSessionActualForecastCalculator.Compute(
                src,
                new BrewSessionActualForecastQuery(sessionId, KettleLossMlOverride: 1500.0000004m),
                spy
            );

            var assumption = Assert.Single(
                res.Assumptions,
                a => a.Key == "TargetVolumeNormalizedToIntoFermenter"
            );
            Assert.Equal(
                "Converted 22000 ml PostBoil to 20499.9999996 ml IntoFermenter by subtracting 1500.0000004 ml KettleLossMl.",
                assumption.Value
            );
            Assert.Equal("ExplicitInput", assumption.Source);
            Assert.DoesNotContain(",", assumption.Value, StringComparison.Ordinal);
            Assert.NotNull(spy.LastBatchRequest);
            Assert.Equal(20499.9999996m, spy.LastBatchRequest.OriginalTargetVolumeMl);
            Assert.Equal(1500.0000004m, spy.LastBatchRequest.KettleLossMl);
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    private static BrewSessionForecastUsageInput CreateMaltUsage(decimal amountG) =>
        new(
            Guid.NewGuid(),
            Guid.NewGuid(),
            Guid.NewGuid(),
            "Pilsner Malt",
            Guid.NewGuid(),
            amountG,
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
            3600
        );

    private static BrewSessionForecastUsageInput CreateHopUsage() =>
        new(
            Guid.NewGuid(),
            Guid.NewGuid(),
            Guid.NewGuid(),
            "Cascade",
            Guid.NewGuid(),
            30m,
            "g",
            "Hop",
            "Pellet",
            6.5m,
            null,
            null,
            null,
            null,
            null,
            null,
            null,
            null,
            "Boil",
            3600,
            0,
            null,
            3600
        );

    private static BrewSessionForecastSourceContext CreateSource(
        decimal? targetVolumeMl,
        string? targetVolumeBasis,
        string? planEfficiencyBasis,
        decimal? planKettleLossMl,
        IReadOnlyList<BrewSessionForecastUsageInput> usages
    ) =>
        new(
            sessionId,
            "Brewing",
            planId,
            revId,
            "Volume Test Plan",
            targetVolumeMl,
            targetVolumeBasis,
            TargetOgBrix: 12.5m,
            TargetFgBrix: 3.0m,
            TargetIbu: 30m,
            TargetColorEbc: 10m,
            TargetAbvPercent: 5.2m,
            PlanEfficiencyPercent: 75m,
            PlanEfficiencyBasis: planEfficiencyBasis,
            PlanKettleLossMl: planKettleLossMl,
            YeastApparentAttenuationPercent: 76m,
            Usages: usages
        );

    private sealed class SpyCalc : IBrewRecipeAndBatchCalculator
    {
        private readonly BrewRecipeAndBatchCalculator inner = new();

        public int SummaryCallCount { get; private set; }
        public int BitternessCallCount { get; private set; }
        public BatchRecalculationRequest? LastBatchRequest { get; private set; }
        public RecipeSummaryRequest? LastSummaryRequest { get; private set; }
        public BitternessRequest? LastBitternessRequest { get; private set; }

        public CalculationResult<OriginalGravityData> CalculateOriginalGravity(
            OriginalGravityRequest request
        ) => this.inner.CalculateOriginalGravity(request);

        public CalculationResult<BatchRecalculationData> RecalculateBatchForGrainBillChange(
            BatchRecalculationRequest request
        )
        {
            this.LastBatchRequest = request;
            return this.inner.RecalculateBatchForGrainBillChange(request);
        }

        public CalculationResult<BitternessData> CalculateBitterness(BitternessRequest request)
        {
            this.BitternessCallCount++;
            this.LastBitternessRequest = request;
            return this.inner.CalculateBitterness(request);
        }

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
            this.SummaryCallCount++;
            this.LastSummaryRequest = request;
            return this.inner.CalculateRecipeSummary(request);
        }
    }
}
