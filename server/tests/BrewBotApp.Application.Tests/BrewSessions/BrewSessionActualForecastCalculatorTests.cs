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
        var spy = new BrewSessionForecastCalculatorSpy();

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
        var spyZero = new BrewSessionForecastCalculatorSpy();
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
        var spyExcess = new BrewSessionForecastCalculatorSpy();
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
            var spyNoTemp = new BrewSessionForecastCalculatorSpy();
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
            var spyValid = new BrewSessionForecastCalculatorSpy();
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

    [Theory]
    [InlineData("101")]
    [InlineData("-0.01")]
    public void Out_of_range_whirlpool_temperature_isolates_hop_and_preserves_independent_metrics(
        string tempText
    )
    {
        var previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("ru-RU");
            var tempC = decimal.Parse(tempText, CultureInfo.InvariantCulture);

            var malt = CreateMaltUsage();
            var control = BrewSessionActualForecastCalculator.Compute(
                CreateSource([malt]),
                new BrewSessionActualForecastQuery(sessionId, PreBoilVolumeMl: 25000m),
                this.calculator
            );
            Assert.NotNull(control.PredictedIntoFermenterMl);
            Assert.NotNull(control.PredictedColorEbc);
            Assert.NotNull(control.PredictedFgSg);
            Assert.NotNull(control.PredictedFgBrix);
            Assert.NotNull(control.PredictedAbvPercent);

            var invalidWp = CreateHopUsage(
                stage: "Whirlpool",
                alphaAcid: 10m,
                durationSeconds: 1200,
                whirlpoolTempC: tempC
            );
            var spy = new BrewSessionForecastCalculatorSpy();
            var forecast = BrewSessionActualForecastCalculator.Compute(
                CreateSource([malt, invalidWp]),
                new BrewSessionActualForecastQuery(sessionId, PreBoilVolumeMl: 25000m),
                spy
            );

            Assert.Equal(control.PredictedIntoFermenterMl, forecast.PredictedIntoFermenterMl);
            Assert.Equal(control.PredictedPostBoilMl, forecast.PredictedPostBoilMl);
            Assert.Equal(control.PredictedColorEbc, forecast.PredictedColorEbc);
            Assert.Equal(control.PredictedFgSg, forecast.PredictedFgSg);
            Assert.Equal(control.PredictedFgBrix, forecast.PredictedFgBrix);
            Assert.Equal(control.PredictedAbvPercent, forecast.PredictedAbvPercent);

            Assert.Empty(spy.LastSummaryRequest!.HopAdditions);
            Assert.True(forecast.IsBitternessIncomplete);
            Assert.Null(forecast.PredictedIbu);
            Assert.Contains(DiagnosticCodes.OutOfRangeTemperature, forecast.Diagnostics);
            Assert.Equal([invalidWp.UsageId], forecast.ExcludedUsageIds);

            var timingAssumption = Assert.Single(
                forecast.Assumptions,
                a => a.Key == $"HopTiming:{invalidWp.UsageId}"
            );
            Assert.Equal("BrewPlanSnapshot", timingAssumption.Source);
            Assert.Equal($"Whirlpool 1200 s at {tempText} C", timingAssumption.Value);
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    [Fact]
    public void Invalid_whirlpool_temperature_alongside_valid_hot_hop_hides_partial_ibu_and_preserves_independent_metrics()
    {
        var malt = CreateMaltUsage();
        var validBoilHop = CreateHopUsage(stage: "Boil", alphaAcid: 8m, durationSeconds: 600);
        var invalidWp = CreateHopUsage(
            stage: "Whirlpool",
            alphaAcid: 10m,
            durationSeconds: 1200,
            whirlpoolTempC: 101m
        );

        var control = BrewSessionActualForecastCalculator.Compute(
            CreateSource([malt]),
            new BrewSessionActualForecastQuery(sessionId, PreBoilVolumeMl: 25000m),
            this.calculator
        );
        var validOnly = BrewSessionActualForecastCalculator.Compute(
            CreateSource([malt, validBoilHop]),
            new BrewSessionActualForecastQuery(sessionId, PreBoilVolumeMl: 25000m),
            this.calculator
        );
        Assert.False(validOnly.IsBitternessIncomplete);
        Assert.True(validOnly.PredictedIbu is > 0m);

        var spy = new BrewSessionForecastCalculatorSpy();
        var mixed = BrewSessionActualForecastCalculator.Compute(
            CreateSource([malt, validBoilHop, invalidWp]),
            new BrewSessionActualForecastQuery(sessionId, PreBoilVolumeMl: 25000m),
            spy
        );

        Assert.Equal(control.PredictedIntoFermenterMl, mixed.PredictedIntoFermenterMl);
        Assert.Equal(control.PredictedColorEbc, mixed.PredictedColorEbc);
        Assert.Equal(control.PredictedFgSg, mixed.PredictedFgSg);
        Assert.Equal(control.PredictedFgBrix, mixed.PredictedFgBrix);
        Assert.Equal(control.PredictedAbvPercent, mixed.PredictedAbvPercent);

        var forwardedHop = Assert.Single(spy.LastSummaryRequest!.HopAdditions);
        Assert.Equal(validBoilHop.UsageId.ToString("D"), forwardedHop.Id);
        Assert.True(mixed.IsBitternessIncomplete);
        Assert.Null(mixed.PredictedIbu);
        Assert.Contains(DiagnosticCodes.OutOfRangeTemperature, mixed.Diagnostics);
        Assert.Equal([invalidWp.UsageId], mixed.ExcludedUsageIds);
    }

    [Theory]
    [InlineData("0", false)]
    [InlineData("80", true)]
    [InlineData("100", true)]
    public void Valid_whirlpool_temperature_endpoints_and_ordinary_timing_forward_unchanged(
        string tempText,
        bool expectPositiveIbu
    )
    {
        var tempC = decimal.Parse(tempText, CultureInfo.InvariantCulture);
        var malt = CreateMaltUsage();
        var wp = CreateHopUsage(
            stage: "Whirlpool",
            alphaAcid: 10m,
            durationSeconds: 1200,
            whirlpoolTempC: tempC
        );
        var spy = new BrewSessionForecastCalculatorSpy();

        var forecast = BrewSessionActualForecastCalculator.Compute(
            CreateSource([malt, wp]),
            new BrewSessionActualForecastQuery(sessionId, PreBoilVolumeMl: 25000m),
            spy
        );

        var forwarded = Assert.Single(spy.LastSummaryRequest!.HopAdditions);
        Assert.Equal(tempC, forwarded.WhirlpoolTemperatureC);
        Assert.Equal(TimeSpan.FromSeconds(1200), forwarded.WhirlpoolTime);
        Assert.False(forecast.IsBitternessIncomplete);
        Assert.Empty(forecast.ExcludedUsageIds);
        Assert.DoesNotContain(DiagnosticCodes.OutOfRangeTemperature, forecast.Diagnostics);
        if (expectPositiveIbu)
        {
            Assert.True(forecast.PredictedIbu is > 0m);
        }
        else
        {
            Assert.Equal(0m, forecast.PredictedIbu);
            Assert.Contains(DiagnosticCodes.LowWhirlpoolTemperatureWarning, forecast.Diagnostics);
        }
    }

    [Fact]
    public void Whirlpool_hop_timing_assumption_preserves_full_decimal_precision_invariantly_at_39_9999999c()
    {
        var previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("ru-RU");

            const decimal tempC = 39.9999999m;
            var malt = CreateMaltUsage();
            var wp = CreateHopUsage(
                stage: "Whirlpool",
                alphaAcid: 10m,
                durationSeconds: 1200,
                whirlpoolTempC: tempC
            );
            var spy = new BrewSessionForecastCalculatorSpy();

            var forecast = BrewSessionActualForecastCalculator.Compute(
                CreateSource([malt, wp]),
                new BrewSessionActualForecastQuery(sessionId, PreBoilVolumeMl: 25000m),
                spy
            );

            var forwarded = Assert.Single(spy.LastSummaryRequest!.HopAdditions);
            Assert.Equal(tempC, forwarded.WhirlpoolTemperatureC);
            Assert.False(forecast.IsBitternessIncomplete);
            Assert.Equal(0m, forecast.PredictedIbu);
            Assert.Contains(DiagnosticCodes.LowWhirlpoolTemperatureWarning, forecast.Diagnostics);

            var timingAssumption = Assert.Single(
                forecast.Assumptions,
                a => a.Key == $"HopTiming:{wp.UsageId}"
            );
            Assert.Equal("BrewPlanSnapshot", timingAssumption.Source);
            Assert.Equal("Whirlpool 1200 s at 39.9999999 C", timingAssumption.Value);

            var wpTrailingZeros = CreateHopUsage(
                stage: "Whirlpool",
                alphaAcid: 10m,
                durationSeconds: 1200,
                whirlpoolTempC: 78.500m
            );
            var resTrailingZeros = BrewSessionActualForecastCalculator.Compute(
                CreateSource([malt, wpTrailingZeros]),
                new BrewSessionActualForecastQuery(sessionId, PreBoilVolumeMl: 25000m),
                this.calculator
            );
            var trailingAssumption = Assert.Single(
                resTrailingZeros.Assumptions,
                a => a.Key == $"HopTiming:{wpTrailingZeros.UsageId}"
            );
            Assert.Equal("Whirlpool 1200 s at 78.5 C", trailingAssumption.Value);
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    [Theory]
    [InlineData("Fermentation")]
    [InlineData("Packaging")]
    [InlineData("Fermentation+Packaging")]
    public void Cold_hop_only_without_aa_timing_or_gravity_reports_zero_ibu_without_summary_call(
        string stagesSpec
    )
    {
        var usages = stagesSpec
            .Split('+')
            .Select(stage => CreateHopUsage(stage: stage, alphaAcid: null, durationSeconds: null))
            .ToArray();
        var spy = new BrewSessionForecastCalculatorSpy();

        var forecast = BrewSessionActualForecastCalculator.Compute(
            CreateSource(usages),
            new BrewSessionActualForecastQuery(sessionId),
            spy
        );

        Assert.Equal(usages.Length, forecast.ActualUsageCount);
        Assert.Equal(0, forecast.FermentableUsageCount);
        Assert.Equal(0, forecast.HopUsageCount);
        Assert.Equal(0m, forecast.PredictedIbu);
        Assert.False(forecast.IsBitternessIncomplete);
        Assert.Empty(forecast.ExcludedUsageIds);
        Assert.Null(spy.LastSummaryRequest);

        Assert.Null(forecast.PredictedIntoFermenterMl);
        Assert.Null(forecast.PredictedPostBoilMl);
        Assert.Null(forecast.VolumeDeltaFromPlanMl);
        Assert.Null(forecast.TargetOgSg);
        Assert.Null(forecast.TargetOgBrix);
        Assert.Null(forecast.OgAtOriginalVolumeSg);
        Assert.Null(forecast.OgAtOriginalVolumeBrix);
        Assert.Null(forecast.PredictedFgSg);
        Assert.Null(forecast.PredictedFgBrix);
        Assert.Null(forecast.PredictedAbvPercent);
        Assert.Null(forecast.PredictedColorEbc);

        Assert.DoesNotContain(
            forecast.Diagnostics,
            d =>
                d.StartsWith("MissingHop", StringComparison.Ordinal)
                || d.StartsWith("UnresolvedHopStage:", StringComparison.Ordinal)
                || d.StartsWith("UnknownHopAlphaAcid:", StringComparison.Ordinal)
        );
    }

    [Fact]
    public void Cold_hop_only_with_safe_converted_post_boil_target_reports_zero_ibu_without_summary_call()
    {
        var coldHop = CreateHopUsage(stage: "Fermentation", alphaAcid: null, durationSeconds: null);
        var source = CreateSource([coldHop]) with
        {
            TargetVolumeMl = 26000m,
            TargetVolumeBasis = "PostBoil",
            PlanKettleLossMl = 1000m,
        };
        var spy = new BrewSessionForecastCalculatorSpy();

        var forecast = BrewSessionActualForecastCalculator.Compute(
            source,
            new BrewSessionActualForecastQuery(sessionId),
            spy
        );

        Assert.Equal(0m, forecast.PredictedIbu);
        Assert.False(forecast.IsBitternessIncomplete);
        Assert.Empty(forecast.ExcludedUsageIds);
        Assert.Null(spy.LastSummaryRequest);
        Assert.Null(forecast.PredictedIntoFermenterMl);
        Assert.Null(forecast.PredictedColorEbc);
        Assert.Null(forecast.PredictedFgSg);
        Assert.Null(forecast.PredictedAbvPercent);
        Assert.Contains(
            forecast.Assumptions,
            a => a.Key == "TargetVolumeNormalizedToIntoFermenter"
        );
    }

    [Fact]
    public void Empty_usages_and_cold_hop_only_with_missing_or_unsafe_volume_keep_null_ibu()
    {
        var spyEmpty = new BrewSessionForecastCalculatorSpy();
        var emptyForecast = BrewSessionActualForecastCalculator.Compute(
            CreateSource([]),
            new BrewSessionActualForecastQuery(sessionId),
            spyEmpty
        );
        Assert.Null(emptyForecast.PredictedIbu);
        Assert.Contains("NoActualIngredients", emptyForecast.Diagnostics);
        Assert.Null(spyEmpty.LastSummaryRequest);

        var coldHop = CreateHopUsage(stage: "Fermentation", alphaAcid: null, durationSeconds: null);

        var missingVolSpy = new BrewSessionForecastCalculatorSpy();
        var missingVol = BrewSessionActualForecastCalculator.Compute(
            CreateSource([coldHop]) with
            {
                TargetVolumeMl = null,
            },
            new BrewSessionActualForecastQuery(sessionId),
            missingVolSpy
        );
        Assert.Null(missingVol.PredictedIbu);
        Assert.Contains("TargetVolumeMissing", missingVol.Diagnostics);
        Assert.Null(missingVolSpy.LastSummaryRequest);

        var zeroVolSpy = new BrewSessionForecastCalculatorSpy();
        var zeroVol = BrewSessionActualForecastCalculator.Compute(
            CreateSource([coldHop]) with
            {
                TargetVolumeMl = 0m,
            },
            new BrewSessionActualForecastQuery(sessionId),
            zeroVolSpy
        );
        Assert.Null(zeroVol.PredictedIbu);
        Assert.Contains("TargetVolumeNotPositive", zeroVol.Diagnostics);
        Assert.Null(zeroVolSpy.LastSummaryRequest);

        var postBoilNoLossSpy = new BrewSessionForecastCalculatorSpy();
        var postBoilNoLoss = BrewSessionActualForecastCalculator.Compute(
            CreateSource([coldHop]) with
            {
                TargetVolumeMl = 26000m,
                TargetVolumeBasis = "PostBoil",
                PlanKettleLossMl = null,
            },
            new BrewSessionActualForecastQuery(sessionId),
            postBoilNoLossSpy
        );
        Assert.Null(postBoilNoLoss.PredictedIbu);
        Assert.Contains("TargetVolumeConversionRequiresKettleLoss", postBoilNoLoss.Diagnostics);
        Assert.Null(postBoilNoLossSpy.LastSummaryRequest);

        var mashMissingLossSpy = new BrewSessionForecastCalculatorSpy();
        var mashMissingLoss = BrewSessionActualForecastCalculator.Compute(
            CreateSource([coldHop]) with
            {
                PlanEfficiencyBasis = "MashExtraction",
                PlanKettleLossMl = null,
            },
            new BrewSessionActualForecastQuery(sessionId),
            mashMissingLossSpy
        );
        Assert.Null(mashMissingLoss.PredictedIbu);
        Assert.Contains(
            "MashExtractionRequiresKettleLossForFermenterVolume",
            mashMissingLoss.Diagnostics
        );
        Assert.Null(mashMissingLossSpy.LastSummaryRequest);
    }

    [Fact]
    public void Cold_hop_mixed_with_unresolved_or_unusable_hot_hop_keeps_null_incomplete_ibu_with_exact_exclusion()
    {
        var coldHop = CreateHopUsage(stage: "Fermentation", alphaAcid: null, durationSeconds: null);
        var unresolvedHop = CreateHopUsage(stage: "DryHop", alphaAcid: 8m, durationSeconds: 3600);
        var unresolvedSpy = new BrewSessionForecastCalculatorSpy();
        var unresolvedForecast = BrewSessionActualForecastCalculator.Compute(
            CreateSource([coldHop, unresolvedHop]),
            new BrewSessionActualForecastQuery(sessionId),
            unresolvedSpy
        );
        Assert.Null(unresolvedForecast.PredictedIbu);
        Assert.True(unresolvedForecast.IsBitternessIncomplete);
        Assert.Equal([unresolvedHop.UsageId], unresolvedForecast.ExcludedUsageIds);
        Assert.Contains(
            $"UnresolvedHopStage:{unresolvedHop.UsageId}",
            unresolvedForecast.Diagnostics
        );
        Assert.Null(unresolvedSpy.LastSummaryRequest);

        var unusableBoilHop = CreateHopUsage(stage: "Boil", alphaAcid: 8m, durationSeconds: null);
        var unusableSpy = new BrewSessionForecastCalculatorSpy();
        var unusableForecast = BrewSessionActualForecastCalculator.Compute(
            CreateSource([coldHop, unusableBoilHop]),
            new BrewSessionActualForecastQuery(sessionId),
            unusableSpy
        );
        Assert.Null(unusableForecast.PredictedIbu);
        Assert.True(unusableForecast.IsBitternessIncomplete);
        Assert.Equal([unusableBoilHop.UsageId], unusableForecast.ExcludedUsageIds);
        Assert.Contains(
            $"MissingHopTiming:{unusableBoilHop.UsageId}",
            unusableForecast.Diagnostics
        );
        Assert.Null(unusableSpy.LastSummaryRequest);
    }

    [Fact]
    public void Cold_hop_mixed_with_non_hop_usage_without_fermentables_keeps_null_ibu()
    {
        var coldHop = CreateHopUsage(stage: "Packaging", alphaAcid: null, durationSeconds: null);
        var yeast = new BrewSessionForecastUsageInput(
            Guid.NewGuid(),
            Guid.NewGuid(),
            Guid.NewGuid(),
            "US-05",
            Guid.NewGuid(),
            11m,
            "g",
            "Yeast",
            "Dry",
            null,
            null,
            null,
            null,
            null,
            null,
            null,
            null,
            null,
            "Fermentation",
            null,
            null,
            null,
            null
        );
        var spy = new BrewSessionForecastCalculatorSpy();

        var forecast = BrewSessionActualForecastCalculator.Compute(
            CreateSource([coldHop, yeast]),
            new BrewSessionActualForecastQuery(sessionId),
            spy
        );

        Assert.Null(forecast.PredictedIbu);
        Assert.Null(spy.LastSummaryRequest);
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

    [Fact]
    public void Reference_fallback_prefers_lot_extract_basis_pair_moisture_including_zero_and_color_zero_independently()
    {
        var previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("ru-RU");

            var canonicalB = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
            var canonicalA = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb");
            var refId = Guid.Parse("cccccccc-cccc-cccc-cccc-cccccccccccc");

            // 1. DryBasis 80% with lot moisture 5% -> 76% AsIs; lot moisture wins over ref moisture 4.5%; lot color 0 wins over ref color 3.4
            var uMoisture5 = CreateMaltWithRef(
                canonicalAtUseId: canonicalA,
                currentCanonicalId: canonicalB,
                extract: null,
                extractBasis: null,
                moisture: 5m,
                color: 0m,
                refId: refId,
                refRev: 2,
                refExtract: 80m,
                refExtractBasis: "DryBasis",
                refMoisture: 4.5m,
                refColor: 3.4m
            );
            var spy5 = new BrewSessionForecastCalculatorSpy();
            var res5 = BrewSessionActualForecastCalculator.Compute(
                CreateSource([uMoisture5]),
                new BrewSessionActualForecastQuery(sessionId, PreBoilVolumeMl: 25000m),
                spy5
            );
            var f5 = Assert.Single(spy5.LastSummaryRequest!.Fermentables);
            Assert.Equal(80m, f5.ExtractPercent);
            Assert.Equal(ExtractBasis.DryBasis, f5.ExtractBasis);
            Assert.Equal(5m, f5.MoisturePercent);
            Assert.Equal(0m, f5.ColorEbc);
            // 80% * (1 - 0.05) = 76% AsIs
            var extractAssumption5 = Assert.Single(
                res5.Assumptions,
                a => a.Key == $"Extract:{uMoisture5.UsageId}"
            );
            Assert.Equal("CanonicalReference", extractAssumption5.Source);
            Assert.Equal("80% (DryBasis)", extractAssumption5.Value);
            Assert.Contains(
                $"CanonicalIngredientId={canonicalB:D}",
                extractAssumption5.Notes,
                StringComparison.Ordinal
            );
            Assert.Contains(
                $"ReferenceId={refId:D}",
                extractAssumption5.Notes,
                StringComparison.Ordinal
            );
            Assert.Contains(
                "ReferenceRevision=2",
                extractAssumption5.Notes,
                StringComparison.Ordinal
            );
            Assert.DoesNotContain(res5.Assumptions, a => a.Key == $"Moisture:{uMoisture5.UsageId}");
            Assert.DoesNotContain(res5.Assumptions, a => a.Key == $"Color:{uMoisture5.UsageId}");

            // 2. DryBasis 80% with lot moisture 0% -> 80% AsIs; known zero moisture wins over ref moisture
            var uMoisture0 = uMoisture5 with
            {
                UsageId = Guid.NewGuid(),
                MoisturePercent = 0m,
            };
            var spy0 = new BrewSessionForecastCalculatorSpy();
            var res0 = BrewSessionActualForecastCalculator.Compute(
                CreateSource([uMoisture0]),
                new BrewSessionActualForecastQuery(sessionId, PreBoilVolumeMl: 25000m),
                spy0
            );
            var f0 = Assert.Single(spy0.LastSummaryRequest!.Fermentables);
            Assert.Equal(0m, f0.MoisturePercent);
            Assert.True(res0.PredictedIntoFermenterMl > res5.PredictedIntoFermenterMl);
            Assert.True(res0.OgAtOriginalVolumeSg > res5.OgAtOriginalVolumeSg);
            Assert.DoesNotContain(res0.Assumptions, a => a.Key == $"Moisture:{uMoisture0.UsageId}");
            // Compare exact OG/volume equivalence: 80% dry at 5% == 76% AsIs, 80% dry at 0% == 80% AsIs
            var uAsIs76 = CreateMaltWithRef(
                canonicalAtUseId: canonicalA,
                currentCanonicalId: canonicalB,
                extract: 76m,
                extractBasis: "AsIs",
                moisture: null,
                color: 0m,
                refId: null,
                refRev: null,
                refExtract: null,
                refExtractBasis: null,
                refMoisture: null,
                refColor: null
            );
            var resAsIs76 = BrewSessionActualForecastCalculator.Compute(
                CreateSource([uAsIs76]),
                new BrewSessionActualForecastQuery(sessionId, PreBoilVolumeMl: 25000m),
                this.calculator
            );
            Assert.Equal(resAsIs76.PredictedIntoFermenterMl, res5.PredictedIntoFermenterMl);
            Assert.Equal(resAsIs76.OgAtOriginalVolumeSg, res5.OgAtOriginalVolumeSg);
            var uAsIs80 = uAsIs76 with { UsageId = Guid.NewGuid(), ExtractPercent = 80m };
            var resAsIs80 = BrewSessionActualForecastCalculator.Compute(
                CreateSource([uAsIs80]),
                new BrewSessionActualForecastQuery(sessionId, PreBoilVolumeMl: 25000m),
                this.calculator
            );
            Assert.Equal(resAsIs80.PredictedIntoFermenterMl, res0.PredictedIntoFermenterMl);
            Assert.Equal(resAsIs80.OgAtOriginalVolumeSg, res0.OgAtOriginalVolumeSg);
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    [Fact]
    public void Reference_fallback_uses_ref_moisture_and_color_with_provenance_and_never_mixes_basis_or_assumes_zero_moisture()
    {
        var previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("ru-RU");

            var canonicalB = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
            var canonicalA = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb");
            var refId = Guid.Parse("dddddddd-dddd-dddd-dddd-dddddddddddd");

            // 1. Late-mapped Pilsner: 81.25% DryBasis at 4.5% ref moisture => 77.59375% AsIs, ref color 3.4 used when lot color null
            var uRefAll = CreateMaltWithRef(
                canonicalAtUseId: null,
                currentCanonicalId: canonicalB,
                extract: null,
                extractBasis: null,
                moisture: null,
                color: null,
                refId: refId,
                refRev: 2,
                refExtract: 81.25m,
                refExtractBasis: "DryBasis",
                refMoisture: 4.5m,
                refColor: 3.4m
            );
            var spyAll = new BrewSessionForecastCalculatorSpy();
            var resAll = BrewSessionActualForecastCalculator.Compute(
                CreateSource([uRefAll]),
                new BrewSessionActualForecastQuery(sessionId, PreBoilVolumeMl: 25000m),
                spyAll
            );
            var fAll = Assert.Single(spyAll.LastSummaryRequest!.Fermentables);
            Assert.Equal(81.25m, fAll.ExtractPercent);
            Assert.Equal(ExtractBasis.DryBasis, fAll.ExtractBasis);
            Assert.Equal(4.5m, fAll.MoisturePercent);
            Assert.Equal(3.4m, fAll.ColorEbc);

            var expectedAsIs = 81.25m * (1m - 4.5m / 100m); // 77.59375m
            Assert.Equal(77.59375m, expectedAsIs);
            var resExpectedAsIs = BrewSessionActualForecastCalculator.Compute(
                CreateSource([
                    CreateMaltWithRef(
                        canonicalAtUseId: null,
                        currentCanonicalId: canonicalB,
                        extract: expectedAsIs,
                        extractBasis: "AsIs",
                        moisture: null,
                        color: 3.4m,
                        refId: null,
                        refRev: null,
                        refExtract: null,
                        refExtractBasis: null,
                        refMoisture: null,
                        refColor: null
                    ),
                ]),
                new BrewSessionActualForecastQuery(sessionId, PreBoilVolumeMl: 25000m),
                this.calculator
            );
            Assert.Equal(resExpectedAsIs.TargetOgSg, resAll.TargetOgSg);
            Assert.Equal(resExpectedAsIs.PredictedColorEbc, resAll.PredictedColorEbc);

            var extA = Assert.Single(
                resAll.Assumptions,
                a => a.Key == $"Extract:{uRefAll.UsageId}"
            );
            Assert.Equal("CanonicalReference", extA.Source);
            Assert.Equal("81.25% (DryBasis)", extA.Value);
            Assert.Contains(
                $"CanonicalIngredientId={canonicalB:D}",
                extA.Notes,
                StringComparison.Ordinal
            );
            Assert.Contains($"ReferenceId={refId:D}", extA.Notes, StringComparison.Ordinal);
            Assert.Contains("ReferenceRevision=2", extA.Notes, StringComparison.Ordinal);

            var moistA = Assert.Single(
                resAll.Assumptions,
                a => a.Key == $"Moisture:{uRefAll.UsageId}"
            );
            Assert.Equal("CanonicalReference", moistA.Source);
            Assert.Equal("4.5%", moistA.Value);
            Assert.Contains(
                $"CanonicalIngredientId={canonicalB:D}",
                moistA.Notes,
                StringComparison.Ordinal
            );
            Assert.Contains($"ReferenceId={refId:D}", moistA.Notes, StringComparison.Ordinal);
            Assert.Contains("ReferenceRevision=2", moistA.Notes, StringComparison.Ordinal);

            var colorA = Assert.Single(
                resAll.Assumptions,
                a => a.Key == $"Color:{uRefAll.UsageId}"
            );
            Assert.Equal("CanonicalReference", colorA.Source);
            Assert.Equal("3.4 EBC", colorA.Value);
            Assert.Contains(
                $"CanonicalIngredientId={canonicalB:D}",
                colorA.Notes,
                StringComparison.Ordinal
            );
            Assert.Contains($"ReferenceId={refId:D}", colorA.Notes, StringComparison.Ordinal);
            Assert.Contains("ReferenceRevision=2", colorA.Notes, StringComparison.Ordinal);

            // 2. Unknown lot basis is NOT AsIs and MUST NOT borrow ref basis or ref moisture
            var uUnknownBasis = CreateMaltWithRef(
                canonicalAtUseId: canonicalA,
                currentCanonicalId: canonicalB,
                extract: 80m,
                extractBasis: null,
                moisture: null,
                color: 4m,
                refId: refId,
                refRev: 2,
                refExtract: 81.25m,
                refExtractBasis: "DryBasis",
                refMoisture: 4.5m,
                refColor: 3.4m
            );
            var spyUnknown = new BrewSessionForecastCalculatorSpy();
            var resUnknown = BrewSessionActualForecastCalculator.Compute(
                CreateSource([uUnknownBasis]),
                new BrewSessionActualForecastQuery(sessionId, PreBoilVolumeMl: 25000m),
                spyUnknown
            );
            var fUnknown = Assert.Single(spyUnknown.LastSummaryRequest!.Fermentables);
            Assert.Equal(80m, fUnknown.ExtractPercent);
            Assert.Null(fUnknown.ExtractBasis);
            Assert.Null(fUnknown.MoisturePercent);
            Assert.DoesNotContain(resUnknown.Assumptions, a => a.Source == "CanonicalReference");
            Assert.Contains(DiagnosticCodes.MissingFermentableExtractBasis, resUnknown.Diagnostics);

            // 3. Stray lot ExtractBasis with null lot ExtractPercent MUST NOT mix with ref ExtractPercent
            var uStrayBasis = CreateMaltWithRef(
                canonicalAtUseId: null,
                currentCanonicalId: canonicalB,
                extract: null,
                extractBasis: "DryBasis",
                moisture: null,
                color: 4m,
                refId: refId,
                refRev: 1,
                refExtract: 78.5m,
                refExtractBasis: "AsIs",
                refMoisture: 4.0m,
                refColor: 4.2m
            );
            var spyStray = new BrewSessionForecastCalculatorSpy();
            var resStray = BrewSessionActualForecastCalculator.Compute(
                CreateSource([uStrayBasis]),
                new BrewSessionActualForecastQuery(sessionId, PreBoilVolumeMl: 25000m),
                spyStray
            );
            var fStray = Assert.Single(spyStray.LastSummaryRequest!.Fermentables);
            Assert.Equal(78.5m, fStray.ExtractPercent);
            Assert.Equal(ExtractBasis.AsIs, fStray.ExtractBasis);
            Assert.DoesNotContain(
                resStray.Assumptions,
                a => a.Key == $"Moisture:{uStrayBasis.UsageId}"
            );

            // 4. DryBasis without lot or ref moisture NEVER assumes zero moisture
            var uNoMoist = CreateMaltWithRef(
                canonicalAtUseId: null,
                currentCanonicalId: canonicalB,
                extract: null,
                extractBasis: null,
                moisture: null,
                color: 4m,
                refId: refId,
                refRev: 3,
                refExtract: 80m,
                refExtractBasis: "DryBasis",
                refMoisture: null,
                refColor: 4m
            );
            var spyNoMoist = new BrewSessionForecastCalculatorSpy();
            var resNoMoist = BrewSessionActualForecastCalculator.Compute(
                CreateSource([uNoMoist]),
                new BrewSessionActualForecastQuery(sessionId, PreBoilVolumeMl: 25000m),
                spyNoMoist
            );
            var fNoMoist = Assert.Single(spyNoMoist.LastSummaryRequest!.Fermentables);
            Assert.Null(fNoMoist.MoisturePercent);
            Assert.Contains(DiagnosticCodes.MissingFermentableMoisture, resNoMoist.Diagnostics);
            Assert.DoesNotContain(
                resNoMoist.Assumptions,
                a => a.Key == $"Moisture:{uNoMoist.UsageId}"
            );

            // 5. Excluded zero-mass usage emits NO CanonicalReference assumption
            var uZeroMass = CreateMaltWithRef(
                canonicalAtUseId: null,
                currentCanonicalId: canonicalB,
                extract: null,
                extractBasis: null,
                moisture: null,
                color: null,
                refId: refId,
                refRev: 2,
                refExtract: 81.25m,
                refExtractBasis: "DryBasis",
                refMoisture: 4.5m,
                refColor: 3.4m
            ) with
            {
                Amount = 0m,
            };
            var resZeroMass = BrewSessionActualForecastCalculator.Compute(
                CreateSource([uZeroMass]),
                new BrewSessionActualForecastQuery(sessionId, PreBoilVolumeMl: 25000m),
                this.calculator
            );
            Assert.DoesNotContain(resZeroMass.Assumptions, a => a.Source == "CanonicalReference");
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    [Fact]
    public void Previous_forecast_remains_unchanged_after_simulated_remap()
    {
        var canonicalA = Guid.Parse("11111111-0000-0000-0000-00000000000a");
        var canonicalB = Guid.Parse("22222222-0000-0000-0000-00000000000b");
        var refA = Guid.Parse("33333333-0000-0000-0000-00000000000a");
        var refB = Guid.Parse("44444444-0000-0000-0000-00000000000b");

        var beforeUsage = CreateMaltWithRef(
            canonicalAtUseId: canonicalA,
            currentCanonicalId: canonicalA,
            extract: null,
            extractBasis: null,
            moisture: null,
            color: 0m,
            refId: refA,
            refRev: 1,
            refExtract: 78.5m,
            refExtractBasis: "AsIs",
            refMoisture: 4.0m,
            refColor: 4.2m
        );
        var beforeForecast = BrewSessionActualForecastCalculator.Compute(
            CreateSource([beforeUsage]),
            new BrewSessionActualForecastQuery(sessionId, PreBoilVolumeMl: 25000m),
            this.calculator
        );
        var capturedBeforeOg = beforeForecast.OgAtOriginalVolumeSg;
        var capturedBeforeVol = beforeForecast.PredictedIntoFermenterMl;
        var capturedBeforeNotes = Assert
            .Single(beforeForecast.Assumptions, a => a.Key == $"Extract:{beforeUsage.UsageId}")
            .Notes;

        var afterUsage = CreateMaltWithRef(
            canonicalAtUseId: canonicalA,
            currentCanonicalId: canonicalB,
            extract: null,
            extractBasis: null,
            moisture: null,
            color: 0m,
            refId: refB,
            refRev: 2,
            refExtract: 81.25m,
            refExtractBasis: "DryBasis",
            refMoisture: 4.5m,
            refColor: 3.4m
        ) with
        {
            UsageId = beforeUsage.UsageId,
        };
        var afterForecast = BrewSessionActualForecastCalculator.Compute(
            CreateSource([afterUsage]),
            new BrewSessionActualForecastQuery(sessionId, PreBoilVolumeMl: 25000m),
            this.calculator
        );

        Assert.Equal(capturedBeforeOg, beforeForecast.OgAtOriginalVolumeSg);
        Assert.Equal(capturedBeforeVol, beforeForecast.PredictedIntoFermenterMl);
        Assert.Equal(
            capturedBeforeNotes,
            Assert
                .Single(beforeForecast.Assumptions, a => a.Key == $"Extract:{beforeUsage.UsageId}")
                .Notes
        );
        Assert.NotEqual(beforeForecast.OgAtOriginalVolumeSg, afterForecast.OgAtOriginalVolumeSg);
        Assert.NotEqual(
            beforeForecast.PredictedIntoFermenterMl,
            afterForecast.PredictedIntoFermenterMl
        );
        Assert.Equal(canonicalA, afterUsage.CanonicalAtUseId);
        Assert.Contains(
            $"CanonicalIngredientId={canonicalB:D}",
            Assert
                .Single(afterForecast.Assumptions, a => a.Key == $"Extract:{afterUsage.UsageId}")
                .Notes,
            StringComparison.Ordinal
        );
    }

    private static BrewSessionForecastUsageInput CreateMaltWithRef(
        Guid? canonicalAtUseId,
        Guid? currentCanonicalId,
        decimal? extract,
        string? extractBasis,
        decimal? moisture,
        decimal? color,
        Guid? refId,
        int? refRev,
        decimal? refExtract,
        string? refExtractBasis,
        decimal? refMoisture,
        decimal? refColor
    ) =>
        new(
            Guid.NewGuid(),
            Guid.NewGuid(),
            Guid.NewGuid(),
            "Pilsner Malt",
            canonicalAtUseId,
            4000m,
            "g",
            "Malt",
            "Grain",
            null,
            color,
            extract,
            extractBasis,
            moisture,
            null,
            refExtract,
            refExtractBasis,
            refColor,
            "Mash",
            3600,
            null,
            null,
            null,
            CurrentCanonicalIngredientId: currentCanonicalId,
            ReferenceId: refId,
            ReferenceRevisionNumber: refRev,
            ReferenceMoisturePercent: refMoisture
        );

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

    [Fact]
    public void Missing_revision_kind_recovers_current_canonical_malt_and_adjunct_with_mash_efficiency_and_strict_guards()
    {
        var canonicalB = Guid.Parse("bbbbbbbb-6812-0000-0000-000000000001");
        var refB = Guid.Parse("bbbbbbbb-6812-0000-0000-000000000002");

        BrewSessionForecastSourceContext Create20LSource(
            IReadOnlyList<BrewSessionForecastUsageInput> usages
        ) =>
            CreateSource(usages) with
            {
                TargetVolumeMl = 20000m,
                TargetOgBrix = 12.0m,
                PlanEfficiencyPercent = 75m,
                PlanEfficiencyBasis = "IntoFermenter",
            };

        var maltRecovered = new BrewSessionForecastUsageInput(
            Guid.NewGuid(),
            Guid.NewGuid(),
            null,
            "Late Mapped Malt",
            CanonicalAtUseId: null,
            Amount: 4000m,
            Unit: "g",
            IngredientKind: null,
            Form: null,
            AlphaAcidPercent: null,
            ColorEbc: null,
            ExtractPercent: null,
            ExtractBasis: null,
            MoisturePercent: null,
            DensityGPerMl: null,
            ReferenceExtractPercent: 80m,
            ReferenceExtractBasis: "AsIs",
            ReferenceColorEbc: 4.0m,
            PlanStage: null,
            PlannedDurationSeconds: null,
            PlannedRelativeOffsetSeconds: null,
            PlannedWhirlpoolTemperatureC: null,
            PlannedTotalBoilDurationSeconds: null,
            CurrentCanonicalIngredientId: canonicalB,
            ReferenceId: refB,
            ReferenceRevisionNumber: 2,
            ReferenceMoisturePercent: null,
            CurrentCanonicalIngredientKind: "Malt"
        );

        var maltForecast = BrewSessionActualForecastCalculator.Compute(
            Create20LSource([maltRecovered]),
            new BrewSessionActualForecastQuery(sessionId),
            this.calculator
        );
        Assert.Equal(1, maltForecast.FermentableUsageCount);
        Assert.Equal(1.04616m, maltForecast.OgAtOriginalVolumeSg);
        Assert.Equal(11.472m, maltForecast.OgAtOriginalVolumeBrix);

        // Adjunct without Mash stage is not scaled by 75% mash efficiency -> 1.06144 SG / 15.076 Brix
        var adjunctNonMash = maltRecovered with
        {
            UsageId = Guid.NewGuid(),
            CurrentCanonicalIngredientKind = "Adjunct",
            PlanStage = "Boil",
        };
        var adjunctNonMashForecast = BrewSessionActualForecastCalculator.Compute(
            Create20LSource([adjunctNonMash]),
            new BrewSessionActualForecastQuery(sessionId),
            this.calculator
        );
        Assert.Equal(1, adjunctNonMashForecast.FermentableUsageCount);
        Assert.Equal(1.06144m, adjunctNonMashForecast.OgAtOriginalVolumeSg);
        Assert.Equal(15.076m, adjunctNonMashForecast.OgAtOriginalVolumeBrix);

        // Adjunct with Mash stage IS scaled by 75% mash efficiency -> 1.04616 SG / 11.472 Brix
        var adjunctMash = adjunctNonMash with
        {
            UsageId = Guid.NewGuid(),
            PlanStage = "Mash",
        };
        var adjunctMashForecast = BrewSessionActualForecastCalculator.Compute(
            Create20LSource([adjunctMash]),
            new BrewSessionActualForecastQuery(sessionId),
            this.calculator
        );
        Assert.Equal(1, adjunctMashForecast.FermentableUsageCount);
        Assert.Equal(1.04616m, adjunctMashForecast.OgAtOriginalVolumeSg);
        Assert.Equal(11.472m, adjunctMashForecast.OgAtOriginalVolumeBrix);

        // Defense-in-depth guards: missing CurrentCanonicalIngredientId, Hop fallback, and recorded kind conflict
        var unmappedCurrent = maltRecovered with
        {
            UsageId = Guid.NewGuid(),
            CurrentCanonicalIngredientId = null,
            CurrentCanonicalIngredientKind = "Malt",
        };
        var hopFallback = maltRecovered with
        {
            UsageId = Guid.NewGuid(),
            Amount = 50m,
            AlphaAcidPercent = 7m,
            PlanStage = "Boil",
            PlannedDurationSeconds = 3600,
            CurrentCanonicalIngredientKind = "Hop",
        };
        var recordedConflict = maltRecovered with
        {
            UsageId = Guid.NewGuid(),
            IngredientKind = "Other",
            CurrentCanonicalIngredientKind = "Malt",
        };
        var guardedForecast = BrewSessionActualForecastCalculator.Compute(
            Create20LSource([unmappedCurrent, hopFallback, recordedConflict]),
            new BrewSessionActualForecastQuery(sessionId),
            this.calculator
        );
        Assert.Equal(0, guardedForecast.FermentableUsageCount);
        Assert.Equal(0, guardedForecast.HopUsageCount);
        Assert.Null(guardedForecast.OgAtOriginalVolumeSg);
    }

    [Fact]
    public void DryBasis_moisture_100_behaves_like_null_without_poisoning_or_reference_fallback_and_AsIs_ignores_moisture()
    {
        var canonicalB = Guid.Parse("bbbbbbbb-6821-0000-0000-000000000001");
        var refB = Guid.Parse("bbbbbbbb-6821-0000-0000-000000000002");

        BrewSessionForecastSourceContext Create20LSource(
            IReadOnlyList<BrewSessionForecastUsageInput> usages
        ) =>
            CreateSource(usages) with
            {
                TargetVolumeMl = 20000m,
                TargetOgBrix = 12.0m,
                PlanEfficiencyPercent = 75m,
                PlanEfficiencyBasis = "IntoFermenter",
            };

        var baseMalt = CreateMaltWithRef(
            canonicalAtUseId: null,
            currentCanonicalId: null,
            extract: 80m,
            extractBasis: "AsIs",
            moisture: null,
            color: 4m,
            refId: null,
            refRev: null,
            refExtract: null,
            refExtractBasis: null,
            refMoisture: null,
            refColor: null
        );
        var hop = CreateHopUsage("Boil", alphaAcid: 6.5m, durationSeconds: 3600);
        var queryWithGravity = new BrewSessionActualForecastQuery(sessionId, BoilGravitySg: 1.045m);

        var dryId = Guid.Parse("dddddddd-6821-0000-0000-000000000001");
        BrewSessionForecastUsageInput CreateDryMalt(
            decimal? moisture,
            decimal? refMoisture,
            decimal? lotExtract = 80m,
            string? lotBasis = "DryBasis",
            decimal? refExtract = null,
            string? refBasis = null
        ) =>
            CreateMaltWithRef(
                canonicalAtUseId: null,
                currentCanonicalId: canonicalB,
                extract: lotExtract,
                extractBasis: lotBasis,
                moisture: moisture,
                color: 20m,
                refId: refB,
                refRev: 2,
                refExtract: refExtract,
                refExtractBasis: refBasis,
                refMoisture: refMoisture,
                refColor: 20m
            ) with
            {
                UsageId = dryId,
                OriginalName = "Dry Specialty Malt",
                Amount = 100m,
            };

        var nullMoist = BrewSessionActualForecastCalculator.Compute(
            Create20LSource([baseMalt, CreateDryMalt(moisture: null, refMoisture: null), hop]),
            queryWithGravity,
            this.calculator
        );
        var observed100WithRef = BrewSessionActualForecastCalculator.Compute(
            Create20LSource([baseMalt, CreateDryMalt(moisture: 100m, refMoisture: 4m), hop]),
            queryWithGravity,
            this.calculator
        );
        var ref100 = BrewSessionActualForecastCalculator.Compute(
            Create20LSource([
                baseMalt,
                CreateDryMalt(
                    moisture: null,
                    refMoisture: 100m,
                    lotExtract: null,
                    lotBasis: null,
                    refExtract: 80m,
                    refBasis: "DryBasis"
                ),
                hop,
            ]),
            queryWithGravity,
            this.calculator
        );

        // Observed 100 (even with usable reference 4%) and reference 100 match NULL moisture identically.
        foreach (var actual in new[] { observed100WithRef, ref100 })
        {
            Assert.Equal(nullMoist.PredictedIntoFermenterMl, actual.PredictedIntoFermenterMl);
            Assert.Equal(nullMoist.PredictedPostBoilMl, actual.PredictedPostBoilMl);
            Assert.Equal(nullMoist.VolumeDeltaFromPlanMl, actual.VolumeDeltaFromPlanMl);
            Assert.Equal(nullMoist.OgAtOriginalVolumeSg, actual.OgAtOriginalVolumeSg);
            Assert.Equal(nullMoist.OgAtOriginalVolumeBrix, actual.OgAtOriginalVolumeBrix);
            Assert.Equal(nullMoist.PredictedColorEbc, actual.PredictedColorEbc);
            Assert.Equal(nullMoist.PredictedIbu, actual.PredictedIbu);
            Assert.True(actual.PredictedIbu is > 0m);
            Assert.False(actual.IsBitternessIncomplete);
            Assert.Contains(DiagnosticCodes.MissingFermentableMoisture, actual.Diagnostics);
            Assert.DoesNotContain(DiagnosticCodes.OutOfRangePercentage, actual.Diagnostics);
            Assert.Equal([dryId], actual.ExcludedUsageIds);
            Assert.DoesNotContain(actual.Assumptions, a => a.Key == $"Moisture:{dryId}");
            Assert.DoesNotContain(actual.Assumptions, a => a.Key == $"Extract:{dryId}");
        }

        // Valid DryBasis boundaries: 99.999999 and 0 (observed and reference).
        var observedNear100 = BrewSessionActualForecastCalculator.Compute(
            Create20LSource([baseMalt, CreateDryMalt(moisture: 99.999999m, refMoisture: 4m), hop]),
            queryWithGravity,
            this.calculator
        );
        var observedZero = BrewSessionActualForecastCalculator.Compute(
            Create20LSource([baseMalt, CreateDryMalt(moisture: 0m, refMoisture: 4m), hop]),
            queryWithGravity,
            this.calculator
        );
        var refValid4 = BrewSessionActualForecastCalculator.Compute(
            Create20LSource([baseMalt, CreateDryMalt(moisture: null, refMoisture: 4m), hop]),
            queryWithGravity,
            this.calculator
        );
        var refNear100 = BrewSessionActualForecastCalculator.Compute(
            Create20LSource([
                baseMalt,
                CreateDryMalt(moisture: null, refMoisture: 99.999999m),
                hop,
            ]),
            queryWithGravity,
            this.calculator
        );
        var refZero = BrewSessionActualForecastCalculator.Compute(
            Create20LSource([baseMalt, CreateDryMalt(moisture: null, refMoisture: 0m), hop]),
            queryWithGravity,
            this.calculator
        );

        foreach (
            var valid in new[] { observedNear100, observedZero, refValid4, refNear100, refZero }
        )
        {
            Assert.Empty(valid.ExcludedUsageIds);
            Assert.DoesNotContain(DiagnosticCodes.MissingFermentableMoisture, valid.Diagnostics);
            Assert.DoesNotContain(DiagnosticCodes.OutOfRangePercentage, valid.Diagnostics);
        }

        Assert.True(observedZero.PredictedIntoFermenterMl > refValid4.PredictedIntoFermenterMl);
        Assert.True(refValid4.PredictedIntoFermenterMl > observedNear100.PredictedIntoFermenterMl);
        Assert.Equal(observedZero.PredictedIntoFermenterMl, refZero.PredictedIntoFermenterMl);
        Assert.Equal(observedNear100.PredictedIntoFermenterMl, refNear100.PredictedIntoFermenterMl);
        Assert.DoesNotContain(observedZero.Assumptions, a => a.Key == $"Moisture:{dryId}");
        Assert.Single(refZero.Assumptions, a => a.Key == $"Moisture:{dryId}" && a.Value == "0%");
        Assert.Single(
            refNear100.Assumptions,
            a => a.Key == $"Moisture:{dryId}" && a.Value == "99.999999%"
        );

        // AsIs with moisture 100 must NOT poison batch recalc or summary.
        var asIsNormal = BrewSessionActualForecastCalculator.Compute(
            Create20LSource([baseMalt, hop]),
            queryWithGravity,
            this.calculator
        );
        var asIsMoisture100 = BrewSessionActualForecastCalculator.Compute(
            Create20LSource([
                baseMalt with
                {
                    MoisturePercent = 100m,
                    ReferenceMoisturePercent = 100m,
                },
                hop,
            ]),
            queryWithGravity,
            this.calculator
        );
        Assert.Equal(asIsNormal.PredictedIntoFermenterMl, asIsMoisture100.PredictedIntoFermenterMl);
        Assert.Equal(asIsNormal.OgAtOriginalVolumeSg, asIsMoisture100.OgAtOriginalVolumeSg);
        Assert.Equal(asIsNormal.PredictedColorEbc, asIsMoisture100.PredictedColorEbc);
        Assert.Equal(asIsNormal.PredictedIbu, asIsMoisture100.PredictedIbu);
        Assert.Empty(asIsMoisture100.ExcludedUsageIds);
        Assert.DoesNotContain(DiagnosticCodes.OutOfRangePercentage, asIsMoisture100.Diagnostics);
    }

    [Fact]
    public void CanonicalReference_assumptions_are_deferred_until_metric_calculation_uses_each_field()
    {
        var canonicalB = Guid.Parse("bbbbbbbb-6831-0000-0000-000000000001");
        var refB = Guid.Parse("bbbbbbbb-6831-0000-0000-000000000002");

        BrewSessionForecastSourceContext Create20LSource(
            IReadOnlyList<BrewSessionForecastUsageInput> usages
        ) =>
            CreateSource(usages) with
            {
                TargetVolumeMl = 20000m,
                TargetOgBrix = 12.0m,
                PlanEfficiencyPercent = 75m,
                PlanEfficiencyBasis = "IntoFermenter",
            };

        // 1. Reference 80% DryBasis without moisture + Reference 3.4 EBC:
        //    no Extract/Moisture assumption, but Color assumption IS preserved because color is evaluated.
        var uDryNoMoist = CreateMaltWithRef(
            canonicalAtUseId: null,
            currentCanonicalId: canonicalB,
            extract: null,
            extractBasis: null,
            moisture: null,
            color: null,
            refId: refB,
            refRev: 3,
            refExtract: 80m,
            refExtractBasis: "DryBasis",
            refMoisture: null,
            refColor: 3.4m
        );
        var resDryNoMoist = BrewSessionActualForecastCalculator.Compute(
            Create20LSource([uDryNoMoist]),
            new BrewSessionActualForecastQuery(sessionId),
            this.calculator
        );
        Assert.Contains(DiagnosticCodes.MissingFermentableMoisture, resDryNoMoist.Diagnostics);
        Assert.Equal([uDryNoMoist.UsageId], resDryNoMoist.ExcludedUsageIds);
        Assert.DoesNotContain(
            resDryNoMoist.Assumptions,
            a => a.Key == $"Extract:{uDryNoMoist.UsageId}"
        );
        Assert.DoesNotContain(
            resDryNoMoist.Assumptions,
            a => a.Key == $"Moisture:{uDryNoMoist.UsageId}"
        );
        var colorA = Assert.Single(
            resDryNoMoist.Assumptions,
            a => a.Key == $"Color:{uDryNoMoist.UsageId}"
        );
        Assert.Equal("CanonicalReference", colorA.Source);
        Assert.Equal("3.4 EBC", colorA.Value);
        Assert.Contains(
            $"CanonicalIngredientId={canonicalB:D}",
            colorA.Notes,
            StringComparison.Ordinal
        );
        Assert.Contains($"ReferenceId={refB:D}", colorA.Notes, StringComparison.Ordinal);
        Assert.Contains("ReferenceRevision=3", colorA.Notes, StringComparison.Ordinal);
        Assert.True(resDryNoMoist.PredictedColorEbc is > 0m);

        // 2. Reference 80% with missing basis + Reference 3.4 EBC:
        //    no Extract assumption, Color assumption preserved.
        var uMissingBasis = uDryNoMoist with
        {
            UsageId = Guid.NewGuid(),
            ReferenceExtractBasis = null,
        };
        var resMissingBasis = BrewSessionActualForecastCalculator.Compute(
            Create20LSource([uMissingBasis]),
            new BrewSessionActualForecastQuery(sessionId),
            this.calculator
        );
        Assert.Contains(
            DiagnosticCodes.MissingFermentableExtractBasis,
            resMissingBasis.Diagnostics
        );
        Assert.DoesNotContain(
            resMissingBasis.Assumptions,
            a => a.Key == $"Extract:{uMissingBasis.UsageId}"
        );
        Assert.Single(
            resMissingBasis.Assumptions,
            a => a.Key == $"Color:{uMissingBasis.UsageId}" && a.Source == "CanonicalReference"
        );

        // 3. MashExtraction without KettleLossMl, valid lot extract, reference 3.4 EBC:
        //    summary cannot run so color is not evaluated -> NO Color assumption.
        var uLotExtractRefColor = CreateMaltWithRef(
            canonicalAtUseId: null,
            currentCanonicalId: canonicalB,
            extract: 80m,
            extractBasis: "AsIs",
            moisture: null,
            color: null,
            refId: refB,
            refRev: 4,
            refExtract: null,
            refExtractBasis: null,
            refMoisture: null,
            refColor: 3.4m
        );
        var resMashNoLoss = BrewSessionActualForecastCalculator.Compute(
            Create20LSource([uLotExtractRefColor]) with
            {
                PlanEfficiencyBasis = "MashExtraction",
                PlanKettleLossMl = null,
            },
            new BrewSessionActualForecastQuery(sessionId),
            this.calculator
        );
        Assert.True(resMashNoLoss.PredictedPostBoilMl is > 0m);
        Assert.Null(resMashNoLoss.PredictedColorEbc);
        Assert.Contains(
            "MashExtractionRequiresKettleLossForFermenterVolume",
            resMashNoLoss.Diagnostics
        );
        Assert.DoesNotContain(resMashNoLoss.Assumptions, a => a.Source == "CanonicalReference");

        // 4. Legitimately used zero reference values (0% AsIs, 0 EBC) keep exact provenance when summary runs.
        var baseZeroColorMalt = CreateMaltWithRef(
            canonicalAtUseId: null,
            currentCanonicalId: null,
            extract: 80m,
            extractBasis: "AsIs",
            moisture: null,
            color: 0m,
            refId: null,
            refRev: null,
            refExtract: null,
            refExtractBasis: null,
            refMoisture: null,
            refColor: null
        );
        var uZeroRefAsIs = CreateMaltWithRef(
            canonicalAtUseId: null,
            currentCanonicalId: canonicalB,
            extract: null,
            extractBasis: null,
            moisture: null,
            color: null,
            refId: refB,
            refRev: 5,
            refExtract: 0m,
            refExtractBasis: "AsIs",
            refMoisture: null,
            refColor: 0m
        );
        var resZeroRef = BrewSessionActualForecastCalculator.Compute(
            Create20LSource([baseZeroColorMalt, uZeroRefAsIs]),
            new BrewSessionActualForecastQuery(sessionId),
            this.calculator
        );
        Assert.Equal(0m, resZeroRef.PredictedColorEbc);
        Assert.Single(
            resZeroRef.Assumptions,
            a =>
                a.Key == $"Extract:{uZeroRefAsIs.UsageId}"
                && a.Source == "CanonicalReference"
                && a.Value == "0% (AsIs)"
        );
        Assert.Single(
            resZeroRef.Assumptions,
            a =>
                a.Key == $"Color:{uZeroRefAsIs.UsageId}"
                && a.Source == "CanonicalReference"
                && a.Value == "0 EBC"
        );
    }

    [Fact]
    public void Color_only_adjunct_contributes_independent_color_without_inventing_extract_or_density_and_preserves_provenance()
    {
        var canonicalAdj = Guid.Parse("cccccccc-6841-0000-0000-000000000001");
        var refAdj = Guid.Parse("cccccccc-6841-0000-0000-000000000002");

        BrewSessionForecastSourceContext Create20LSource(
            IReadOnlyList<BrewSessionForecastUsageInput> usages
        ) =>
            CreateSource(usages) with
            {
                TargetVolumeMl = 20000m,
                TargetOgBrix = 12.0m,
                PlanEfficiencyPercent = 75m,
                PlanEfficiencyBasis = "IntoFermenter",
            };

        var baseMalt = CreateMaltWithRef(
            canonicalAtUseId: null,
            currentCanonicalId: null,
            extract: 80m,
            extractBasis: "AsIs",
            moisture: null,
            color: 4m,
            refId: null,
            refRev: null,
            refExtract: null,
            refExtractBasis: null,
            refMoisture: null,
            refColor: null
        );

        BrewSessionForecastUsageInput CreateAdjunct(
            Guid id,
            decimal? color,
            decimal? refColor,
            decimal? extract = null,
            string? extractBasis = null,
            string unit = "g",
            decimal? density = null,
            string? recordedKind = "Adjunct",
            string? currentCanonicalKind = null
        ) =>
            new(
                id,
                Guid.NewGuid(),
                null,
                "Dark Caramel Coloring",
                CanonicalAtUseId: null,
                Amount: 500m,
                Unit: unit,
                IngredientKind: recordedKind,
                Form: null,
                AlphaAcidPercent: null,
                ColorEbc: color,
                ExtractPercent: extract,
                ExtractBasis: extractBasis,
                MoisturePercent: null,
                DensityGPerMl: density,
                ReferenceExtractPercent: null,
                ReferenceExtractBasis: null,
                ReferenceColorEbc: refColor,
                PlanStage: "Boil",
                PlannedDurationSeconds: 600,
                PlannedRelativeOffsetSeconds: null,
                PlannedWhirlpoolTemperatureC: null,
                PlannedTotalBoilDurationSeconds: 3600,
                CurrentCanonicalIngredientId: canonicalAdj,
                ReferenceId: refAdj,
                ReferenceRevisionNumber: 7,
                ReferenceMoisturePercent: null,
                CurrentCanonicalIngredientKind: currentCanonicalKind
            );

        var baseOnly = BrewSessionActualForecastCalculator.Compute(
            Create20LSource([baseMalt]),
            new BrewSessionActualForecastQuery(sessionId),
            this.calculator
        );
        var baseOnlyAt20L = BrewSessionActualForecastCalculator.Compute(
            Create20LSource([baseMalt]) with
            {
                TargetOgBrix = null,
            },
            new BrewSessionActualForecastQuery(sessionId),
            this.calculator
        );

        var controlAdjId = Guid.NewGuid();
        var explicitColorControl = BrewSessionActualForecastCalculator.Compute(
            Create20LSource([
                baseMalt,
                CreateAdjunct(
                    controlAdjId,
                    color: 250m,
                    refColor: null,
                    extract: 0m,
                    extractBasis: "AsIs"
                ),
            ]) with
            {
                TargetOgBrix = null,
            },
            new BrewSessionActualForecastQuery(sessionId),
            this.calculator
        );

        // 1. Color-only Adjunct using ReferenceColorEbc = 250 (no invented complete gravity; color evaluated at 20 L target)
        var refAdjId = Guid.NewGuid();
        var withRefColorAdjunct = BrewSessionActualForecastCalculator.Compute(
            Create20LSource([baseMalt, CreateAdjunct(refAdjId, color: null, refColor: 250m)]),
            new BrewSessionActualForecastQuery(sessionId),
            this.calculator
        );
        Assert.Equal(2, withRefColorAdjunct.FermentableUsageCount);
        Assert.Null(withRefColorAdjunct.PredictedIntoFermenterMl);
        Assert.Null(withRefColorAdjunct.OgAtOriginalVolumeSg);
        Assert.Null(withRefColorAdjunct.OgAtOriginalVolumeBrix);
        Assert.Null(withRefColorAdjunct.PredictedFgSg);
        Assert.Null(withRefColorAdjunct.PredictedAbvPercent);
        Assert.Contains(DiagnosticCodes.MissingFermentableExtract, withRefColorAdjunct.Diagnostics);
        Assert.Equal([refAdjId], withRefColorAdjunct.ExcludedUsageIds);
        Assert.True(withRefColorAdjunct.PredictedColorEbc > baseOnly.PredictedColorEbc);
        Assert.Equal(explicitColorControl.PredictedColorEbc, withRefColorAdjunct.PredictedColorEbc);
        var refColorA = Assert.Single(
            withRefColorAdjunct.Assumptions,
            a => a.Key == $"Color:{refAdjId}"
        );
        Assert.Equal("CanonicalReference", refColorA.Source);
        Assert.Equal("250 EBC", refColorA.Value);
        Assert.Contains(
            $"CanonicalIngredientId={canonicalAdj:D}",
            refColorA.Notes,
            StringComparison.Ordinal
        );
        Assert.Contains($"ReferenceId={refAdj:D}", refColorA.Notes, StringComparison.Ordinal);
        Assert.Contains("ReferenceRevision=7", refColorA.Notes, StringComparison.Ordinal);
        Assert.DoesNotContain(withRefColorAdjunct.Assumptions, a => a.Key == $"Extract:{refAdjId}");

        // 2. Color-only Adjunct using lot ColorEbc = 250 (no reference provenance)
        var lotAdjId = Guid.NewGuid();
        var withLotColorAdjunct = BrewSessionActualForecastCalculator.Compute(
            Create20LSource([baseMalt, CreateAdjunct(lotAdjId, color: 250m, refColor: 500m)]),
            new BrewSessionActualForecastQuery(sessionId),
            this.calculator
        );
        Assert.Equal(explicitColorControl.PredictedColorEbc, withLotColorAdjunct.PredictedColorEbc);
        Assert.Null(withLotColorAdjunct.OgAtOriginalVolumeSg);
        Assert.Null(withLotColorAdjunct.PredictedFgSg);
        Assert.Contains(DiagnosticCodes.MissingFermentableExtract, withLotColorAdjunct.Diagnostics);
        Assert.Equal([lotAdjId], withLotColorAdjunct.ExcludedUsageIds);
        Assert.DoesNotContain(
            withLotColorAdjunct.Assumptions,
            a => a.Source == "CanonicalReference"
        );

        // 3. Lot color 0 beats reference color 250
        var zeroLotAdjId = Guid.NewGuid();
        var withZeroLotColor = BrewSessionActualForecastCalculator.Compute(
            Create20LSource([baseMalt, CreateAdjunct(zeroLotAdjId, color: 0m, refColor: 250m)]),
            new BrewSessionActualForecastQuery(sessionId),
            this.calculator
        );
        Assert.Equal(baseOnlyAt20L.PredictedColorEbc, withZeroLotColor.PredictedColorEbc);
        Assert.DoesNotContain(withZeroLotColor.Assumptions, a => a.Source == "CanonicalReference");
        Assert.Equal([zeroLotAdjId], withZeroLotColor.ExcludedUsageIds);

        // 4. Liquid color-only Adjunct without density never invents mass/density
        var mlAdjId = Guid.NewGuid();
        var withMlNoDensity = BrewSessionActualForecastCalculator.Compute(
            Create20LSource([
                baseMalt,
                CreateAdjunct(mlAdjId, color: 250m, refColor: null, unit: "ml", density: null),
            ]),
            new BrewSessionActualForecastQuery(sessionId),
            this.calculator
        );
        Assert.Equal(1, withMlNoDensity.FermentableUsageCount);
        Assert.Equal([mlAdjId], withMlNoDensity.ExcludedUsageIds);
        Assert.Equal(baseOnlyAt20L.PredictedColorEbc, withMlNoDensity.PredictedColorEbc);

        // 5. No blanket classification of Adjunct lacking BOTH extract and color
        var neutralAdjId = Guid.NewGuid();
        var withNeutralAdjunct = BrewSessionActualForecastCalculator.Compute(
            Create20LSource([baseMalt, CreateAdjunct(neutralAdjId, color: null, refColor: null)]),
            new BrewSessionActualForecastQuery(sessionId),
            this.calculator
        );
        Assert.Equal(1, withNeutralAdjunct.FermentableUsageCount);
        Assert.Empty(withNeutralAdjunct.ExcludedUsageIds);
        Assert.DoesNotContain(
            DiagnosticCodes.MissingFermentableExtract,
            withNeutralAdjunct.Diagnostics
        );
        Assert.Equal(baseOnly.PredictedColorEbc, withNeutralAdjunct.PredictedColorEbc);

        // 6. Preserves #68.1 effective kind (null revision kind recovered as Adjunct)
        var recoveredAdjId = Guid.NewGuid();
        var withRecoveredKindAdjunct = BrewSessionActualForecastCalculator.Compute(
            Create20LSource([
                baseMalt,
                CreateAdjunct(
                    recoveredAdjId,
                    color: null,
                    refColor: 250m,
                    recordedKind: null,
                    currentCanonicalKind: "Adjunct"
                ),
            ]),
            new BrewSessionActualForecastQuery(sessionId),
            this.calculator
        );
        Assert.Equal(2, withRecoveredKindAdjunct.FermentableUsageCount);
        Assert.Equal(
            explicitColorControl.PredictedColorEbc,
            withRecoveredKindAdjunct.PredictedColorEbc
        );
        Assert.Equal([recoveredAdjId], withRecoveredKindAdjunct.ExcludedUsageIds);
        Assert.Single(
            withRecoveredKindAdjunct.Assumptions,
            a => a.Key == $"Color:{recoveredAdjId}" && a.Source == "CanonicalReference"
        );
    }

    [Theory]
    [InlineData("Adjunct", true)]
    [InlineData("adjunct", false)]
    [InlineData(" Adjunct", false)]
    [InlineData("Unrecognized", false)]
    [InlineData(null, false)]
    public void Non_hop_classification_is_ordinal_on_non_cold_stage(
        string? ingredientKind,
        bool isKnownNonHop
    )
    {
        var malt = CreateMaltUsage();
        var unknownBoil = new BrewSessionForecastUsageInput(
            Guid.NewGuid(),
            Guid.NewGuid(),
            null,
            "Cascade",
            null,
            25m,
            "g",
            IngredientKind: ingredientKind,
            Form: null,
            AlphaAcidPercent: 7m,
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
            PlannedRelativeOffsetSeconds: null,
            PlannedWhirlpoolTemperatureC: null,
            PlannedTotalBoilDurationSeconds: 3600
        );

        var baseline = BrewSessionActualForecastCalculator.Compute(
            CreateSource([malt]),
            new BrewSessionActualForecastQuery(sessionId, BoilGravitySg: 1.050m),
            this.calculator
        );
        var classified = BrewSessionActualForecastCalculator.Compute(
            CreateSource([malt, unknownBoil]),
            new BrewSessionActualForecastQuery(sessionId, BoilGravitySg: 1.050m),
            this.calculator
        );

        Assert.Equal(0m, baseline.PredictedIbu);
        Assert.False(baseline.IsBitternessIncomplete);

        if (isKnownNonHop)
        {
            Assert.Equal(baseline.PredictedIbu, classified.PredictedIbu);
            Assert.False(classified.IsBitternessIncomplete);
            Assert.Equal(0, classified.HopUsageCount);
            Assert.Empty(classified.ExcludedUsageIds);
            Assert.DoesNotContain(
                classified.Diagnostics,
                diagnostic =>
                    diagnostic.StartsWith("UnknownIngredientKind:", StringComparison.Ordinal)
            );
        }
        else
        {
            Assert.Null(classified.PredictedIbu);
            Assert.True(classified.IsBitternessIncomplete);
            Assert.Equal(0, classified.HopUsageCount);
            Assert.Equal([unknownBoil.UsageId], classified.ExcludedUsageIds);
            Assert.Contains($"UnknownIngredientKind:{unknownBoil.UsageId}", classified.Diagnostics);
            Assert.Equal(baseline.OgAtOriginalVolumeSg, classified.OgAtOriginalVolumeSg);
            Assert.Equal(baseline.PredictedColorEbc, classified.PredictedColorEbc);
            Assert.DoesNotContain(DiagnosticCodes.MissingBoilGravity, classified.Diagnostics);
        }
    }

    [Fact]
    public void Invalid_only_whirlpool_hop_preserves_missing_gravity_and_summary_volume_diagnostics_without_false_positives()
    {
        var malt = CreateMaltUsage();
        var invalidWp = new BrewSessionForecastUsageInput(
            Guid.NewGuid(),
            Guid.NewGuid(),
            Guid.NewGuid(),
            "Citra Whirlpool",
            Guid.NewGuid(),
            Amount: 20m,
            Unit: "g",
            IngredientKind: "Hop",
            Form: "Pellet",
            AlphaAcidPercent: 10m,
            ColorEbc: null,
            ExtractPercent: null,
            ExtractBasis: null,
            MoisturePercent: null,
            DensityGPerMl: null,
            ReferenceExtractPercent: null,
            ReferenceExtractBasis: null,
            ReferenceColorEbc: null,
            PlanStage: "Whirlpool",
            PlannedDurationSeconds: 1200,
            PlannedRelativeOffsetSeconds: null,
            PlannedWhirlpoolTemperatureC: 101m,
            PlannedTotalBoilDurationSeconds: 3600
        );

        // 1. Invalid whirlpool + valid malt, no boil SG/Brix or pre-boil volume:
        //    both OutOfRangeTemperature and MissingBoilGravity, invalid hop excluded from formulas.
        var spyMixed = new BrewSessionForecastCalculatorSpy();
        var mixed = BrewSessionActualForecastCalculator.Compute(
            CreateSource([malt, invalidWp]),
            new BrewSessionActualForecastQuery(sessionId),
            spyMixed
        );
        Assert.Equal(1, spyMixed.SummaryCallCount);
        Assert.Empty(spyMixed.LastSummaryRequest!.HopAdditions);
        Assert.Null(mixed.PredictedIbu);
        Assert.True(mixed.IsBitternessIncomplete);
        Assert.Equal([invalidWp.UsageId], mixed.ExcludedUsageIds);
        Assert.Contains(DiagnosticCodes.OutOfRangeTemperature, mixed.Diagnostics);
        Assert.Contains(DiagnosticCodes.MissingBoilGravity, mixed.Diagnostics);
        Assert.NotNull(mixed.PredictedColorEbc);
        Assert.NotNull(mixed.PredictedFgSg);
        Assert.NotNull(mixed.PredictedAbvPercent);

        // 2. Same invalid whirlpool alone with null target IntoFermenter:
        //    TargetVolumeMissing + SummaryVolumeUnavailable + OutOfRangeTemperature, 0 calculator calls.
        var spyAloneNullVol = new BrewSessionForecastCalculatorSpy();
        var aloneNullVol = BrewSessionActualForecastCalculator.Compute(
            CreateSource([invalidWp]) with
            {
                TargetVolumeMl = null,
            },
            new BrewSessionActualForecastQuery(sessionId),
            spyAloneNullVol
        );
        Assert.Equal(0, spyAloneNullVol.BatchCallCount);
        Assert.Equal(0, spyAloneNullVol.SummaryCallCount);
        Assert.Equal(0, spyAloneNullVol.BitternessCallCount);
        Assert.Null(aloneNullVol.PredictedIbu);
        Assert.True(aloneNullVol.IsBitternessIncomplete);
        Assert.Equal([invalidWp.UsageId], aloneNullVol.ExcludedUsageIds);
        Assert.Contains("TargetVolumeMissing", aloneNullVol.Diagnostics);
        Assert.Contains("SummaryVolumeUnavailable", aloneNullVol.Diagnostics);
        Assert.Contains(DiagnosticCodes.OutOfRangeTemperature, aloneNullVol.Diagnostics);

        // 3. No false MissingBoilGravity when explicit SG or derivable pre-boil volume is supplied,
        //    or for cold-side only / explicit flameout / unknown kind alone.
        var withExplicitSg = BrewSessionActualForecastCalculator.Compute(
            CreateSource([malt, invalidWp]),
            new BrewSessionActualForecastQuery(sessionId, BoilGravitySg: 1.050m),
            this.calculator
        );
        Assert.DoesNotContain(DiagnosticCodes.MissingBoilGravity, withExplicitSg.Diagnostics);

        var withDerivableVol = BrewSessionActualForecastCalculator.Compute(
            CreateSource([malt, invalidWp]),
            new BrewSessionActualForecastQuery(sessionId, PreBoilVolumeMl: 25000m),
            this.calculator
        );
        Assert.DoesNotContain(DiagnosticCodes.MissingBoilGravity, withDerivableVol.Diagnostics);

        var coldSideOnly = BrewSessionActualForecastCalculator.Compute(
            CreateSource([CreateHopUsage("Fermentation", alphaAcid: 7m, durationSeconds: null)]),
            new BrewSessionActualForecastQuery(sessionId),
            this.calculator
        );
        Assert.DoesNotContain(DiagnosticCodes.MissingBoilGravity, coldSideOnly.Diagnostics);

        var explicitFlameout = BrewSessionActualForecastCalculator.Compute(
            CreateSource([CreateHopUsage("Boil", alphaAcid: 7m, durationSeconds: 0)]),
            new BrewSessionActualForecastQuery(sessionId),
            this.calculator
        );
        Assert.DoesNotContain(DiagnosticCodes.MissingBoilGravity, explicitFlameout.Diagnostics);
    }
}
