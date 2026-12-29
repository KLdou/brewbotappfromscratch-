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
}
