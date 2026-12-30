using System.Globalization;
using BrewBotApp.Application.BrewMeasurements;
using BrewBotApp.Application.BrewMeasurements.Models.Results;
using BrewBotApp.Application.BrewSessions;
using BrewBotApp.Application.BrewSessions.Models.Queries;
using BrewBotApp.Application.BrewSessions.Models.Results;
using BrewBotApp.Application.BrewSessions.Queries;
using BrewBotApp.Application.Common.Identity;
using BrewBotApp.Application.Common.Queries;
using BrewBotApp.BrewingCalculations.Common;
using BrewBotApp.BrewingCalculations.Measurements;
using BrewBotApp.BrewingCalculations.Recipes;
using BrewBotApp.BrewingCalculations.Units;

namespace BrewBotApp.Application.Tests.BrewSessions;

public sealed class BrewSessionForecastInputsTests
{
    private static readonly Guid ownerId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid otherOwnerId = Guid.Parse("99999999-9999-9999-9999-999999999999");
    private static readonly Guid sessionId = Guid.Parse("22222222-2222-2222-2222-222222222201");
    private static readonly Guid planId = Guid.Parse("33333333-3333-3333-3333-333333333301");
    private static readonly Guid revId = Guid.Parse("44444444-4444-4444-4444-444444444401");

    [Fact]
    public async Task Forecast_with_preboil_volume_and_attenuation_derives_gravity_and_computes_ibu_fg_abv_invariantly()
    {
        var previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("ru-RU");

            var malt = CreateMaltUsage(4500m);
            var hop = CreateHopUsage();
            var repo = new SpyAnalysisReadRepo(CreateSource([malt, hop], yeastAttenuation: null));
            var spyCalc = new BrewSessionForecastCalculatorSpy();
            var sut = CreateSut(ownerId, repo, spyCalc);

            var result = await sut.ForecastActualCompositionAsync(
                new BrewSessionActualForecastQuery(
                    sessionId,
                    PreBoilVolumeMl: 25000.5m,
                    YeastApparentAttenuationPercent: 76.5m
                )
            );

            Assert.True(result.IsSuccess);
            var forecast = result.Value!;
            Assert.Equal(1, spyCalc.SummaryCallCount);
            Assert.Equal(0, spyCalc.BitternessCallCount);
            Assert.Equal(25000.5m, spyCalc.LastSummaryRequest!.PreBoilVolumeMl);
            Assert.Null(spyCalc.LastSummaryRequest.BoilGravitySg);
            Assert.Null(spyCalc.LastSummaryRequest.BoilGravityBrix);
            Assert.Equal(76.5m, spyCalc.LastSummaryRequest.YeastApparentAttenuationPercent);

            Assert.True(forecast.PredictedIbu is > 0m);
            Assert.False(forecast.IsBitternessIncomplete);
            Assert.Empty(forecast.ExcludedUsageIds);
            Assert.True(forecast.PredictedFgSg is > 0m);
            Assert.True(forecast.PredictedFgBrix is > 0m);
            Assert.True(forecast.PredictedAbvPercent is > 0m);
            Assert.True(forecast.PredictedColorEbc is > 0m);
            Assert.True(forecast.PredictedIntoFermenterMl is > 0m);

            Assert.DoesNotContain("MissingBoilGravity", forecast.Diagnostics);
            Assert.DoesNotContain("MissingYeastAttenuation", forecast.Diagnostics);

            var derivedAssumption = Assert.Single(
                forecast.Assumptions,
                a => a.Key == "DerivedBoilGravitySg"
            );
            Assert.Equal("Derived", derivedAssumption.Source);

            var preBoilAssumption = Assert.Single(
                forecast.Assumptions,
                a => a.Key == "PreBoilVolumeMl"
            );
            Assert.Equal("ExplicitInput", preBoilAssumption.Source);
            Assert.Contains("25000.5", preBoilAssumption.Value, StringComparison.Ordinal);
            Assert.DoesNotContain(",", preBoilAssumption.Value, StringComparison.Ordinal);

            var attenAssumption = Assert.Single(
                forecast.Assumptions,
                a => a.Key == "YeastApparentAttenuationPercent"
            );
            Assert.Equal("ExplicitInput", attenAssumption.Source);
            Assert.Contains("76.5", attenAssumption.Value, StringComparison.Ordinal);
            Assert.DoesNotContain(",", attenAssumption.Value, StringComparison.Ordinal);
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    [Fact]
    public async Task Forecast_omitting_boil_gravity_and_preboil_volume_reports_MissingBoilGravity_and_keeps_fg_abv()
    {
        var malt = CreateMaltUsage(4500m);
        var hopPlanLineId = Guid.Parse("77777777-7777-7777-7777-777777777701");
        var hop = CreateHopUsage(planIngredientId: hopPlanLineId);
        var repo = new SpyAnalysisReadRepo(CreateSource([malt, hop], yeastAttenuation: null));
        var sut = CreateSut(ownerId, repo, new BrewRecipeAndBatchCalculator());

        var result = await sut.ForecastActualCompositionAsync(
            new BrewSessionActualForecastQuery(sessionId, YeastApparentAttenuationPercent: 76m)
        );

        Assert.True(result.IsSuccess);
        var forecast = result.Value!;
        Assert.Contains("MissingBoilGravity", forecast.Diagnostics);
        Assert.DoesNotContain("MissingYeastAttenuation", forecast.Diagnostics);

        Assert.Null(forecast.PredictedIbu);
        Assert.True(forecast.IsBitternessIncomplete);
        var excluded = Assert.Single(forecast.ExcludedUsageIds);
        Assert.Equal(hop.UsageId, excluded);
        Assert.NotEqual(hopPlanLineId, excluded);

        Assert.True(forecast.PredictedIntoFermenterMl is > 0m);
        Assert.True(forecast.TargetOgSg is > 0m);
        Assert.True(forecast.TargetOgBrix is > 0m);
        Assert.True(forecast.PredictedColorEbc is > 0m);
        Assert.True(forecast.PredictedFgSg is > 0m);
        Assert.True(forecast.PredictedFgBrix is > 0m);
        Assert.True(forecast.PredictedAbvPercent is > 0m);
        Assert.DoesNotContain(forecast.Assumptions, a => a.Key == "DerivedBoilGravitySg");
        Assert.DoesNotContain(forecast.Assumptions, a => a.Key == "PreBoilVolumeMl");
    }

    [Fact]
    public async Task Forecast_omitting_attenuation_reports_MissingYeastAttenuation_without_marking_bitterness_incomplete()
    {
        var malt = CreateMaltUsage(4500m);
        var hop = CreateHopUsage();
        var repo = new SpyAnalysisReadRepo(CreateSource([malt, hop], yeastAttenuation: null));
        var sut = CreateSut(ownerId, repo, new BrewRecipeAndBatchCalculator());

        var result = await sut.ForecastActualCompositionAsync(
            new BrewSessionActualForecastQuery(sessionId, PreBoilVolumeMl: 25000m)
        );

        Assert.True(result.IsSuccess);
        var forecast = result.Value!;
        Assert.Contains("MissingYeastAttenuation", forecast.Diagnostics);
        Assert.DoesNotContain("MissingBoilGravity", forecast.Diagnostics);

        Assert.Null(forecast.PredictedFgSg);
        Assert.Null(forecast.PredictedFgBrix);
        Assert.Null(forecast.PredictedAbvPercent);

        Assert.False(forecast.IsBitternessIncomplete);
        Assert.True(forecast.PredictedIbu is > 0m);
        Assert.Empty(forecast.ExcludedUsageIds);
        Assert.Contains(forecast.Assumptions, a => a.Key == "DerivedBoilGravitySg");
        Assert.DoesNotContain(
            forecast.Assumptions,
            a => a.Key == "YeastApparentAttenuationPercent"
        );
        Assert.True(forecast.PredictedIntoFermenterMl is > 0m);
        Assert.True(forecast.TargetOgSg is > 0m);
        Assert.True(forecast.PredictedColorEbc is > 0m);
    }

    [Fact]
    public async Task Forecast_explicit_boil_gravity_sg_and_brix_take_precedence_over_preboil_derivation()
    {
        var malt = CreateMaltUsage(4500m);
        var hop = CreateHopUsage();
        var repo = new SpyAnalysisReadRepo(CreateSource([malt, hop], yeastAttenuation: 76m));
        var spyCalc = new BrewSessionForecastCalculatorSpy();
        var sut = CreateSut(ownerId, repo, spyCalc);

        var derivedOnly = await sut.ForecastActualCompositionAsync(
            new BrewSessionActualForecastQuery(sessionId, PreBoilVolumeMl: 25000m)
        );
        Assert.True(derivedOnly.IsSuccess);
        Assert.Contains(derivedOnly.Value!.Assumptions, a => a.Key == "DerivedBoilGravitySg");

        // High explicit SG supersedes PreBoilVolumeMl derivation and reduces hop utilization (lower IBU).
        var explicitSgWithPreBoil = await sut.ForecastActualCompositionAsync(
            new BrewSessionActualForecastQuery(
                sessionId,
                PreBoilVolumeMl: 25000m,
                BoilGravitySg: 1.090m
            )
        );
        Assert.True(explicitSgWithPreBoil.IsSuccess);
        Assert.Equal(1.090m, spyCalc.LastSummaryRequest!.BoilGravitySg);
        Assert.Null(spyCalc.LastSummaryRequest.BoilGravityBrix);
        Assert.DoesNotContain(
            explicitSgWithPreBoil.Value!.Assumptions,
            a => a.Key == "DerivedBoilGravitySg"
        );
        Assert.Contains(
            explicitSgWithPreBoil.Value.Assumptions,
            a => a.Key == "BoilGravitySg" && a.Source == "ExplicitInput"
        );
        Assert.True(explicitSgWithPreBoil.Value.PredictedIbu < derivedOnly.Value.PredictedIbu);

        // Explicit SG without PreBoilVolumeMl gives identical IBU.
        var explicitSgOnly = await sut.ForecastActualCompositionAsync(
            new BrewSessionActualForecastQuery(sessionId, BoilGravitySg: 1.090m)
        );
        Assert.True(explicitSgOnly.IsSuccess);
        Assert.Equal(explicitSgOnly.Value!.PredictedIbu, explicitSgWithPreBoil.Value.PredictedIbu);

        // Explicit Brix supersedes PreBoilVolumeMl derivation.
        var explicitBrix = await sut.ForecastActualCompositionAsync(
            new BrewSessionActualForecastQuery(
                sessionId,
                PreBoilVolumeMl: 25000m,
                BoilGravityBrix: 21.5m
            )
        );
        Assert.True(explicitBrix.IsSuccess);
        Assert.Null(spyCalc.LastSummaryRequest!.BoilGravitySg);
        Assert.Equal(21.5m, spyCalc.LastSummaryRequest.BoilGravityBrix);
        Assert.DoesNotContain(
            explicitBrix.Value!.Assumptions,
            a => a.Key == "DerivedBoilGravitySg"
        );
        Assert.Contains(
            explicitBrix.Value.Assumptions,
            a => a.Key == "BoilGravityBrix" && a.Source == "ExplicitInput"
        );
        Assert.False(explicitBrix.Value.IsBitternessIncomplete);
        Assert.True(explicitBrix.Value.PredictedIbu < derivedOnly.Value.PredictedIbu);
    }

    [Fact]
    public async Task Forecast_explicit_attenuation_including_zero_overrides_source_attenuation()
    {
        var malt = CreateMaltUsage(4500m);
        var hop = CreateHopUsage();
        var repo = new SpyAnalysisReadRepo(CreateSource([malt, hop], yeastAttenuation: 76m));
        var spyCalc = new BrewSessionForecastCalculatorSpy();
        var sut = CreateSut(ownerId, repo, spyCalc);

        var fromSource = await sut.ForecastActualCompositionAsync(
            new BrewSessionActualForecastQuery(sessionId, PreBoilVolumeMl: 25000m)
        );
        Assert.True(fromSource.IsSuccess);
        Assert.Equal(76m, spyCalc.LastSummaryRequest!.YeastApparentAttenuationPercent);
        var sourceAssumption = Assert.Single(
            fromSource.Value!.Assumptions,
            a => a.Key == "YeastApparentAttenuationPercent"
        );
        Assert.Equal("BrewPlanSnapshot", sourceAssumption.Source);
        Assert.Equal("76%", sourceAssumption.Value);

        var explicitZero = await sut.ForecastActualCompositionAsync(
            new BrewSessionActualForecastQuery(
                sessionId,
                PreBoilVolumeMl: 25000m,
                YeastApparentAttenuationPercent: 0m
            )
        );
        Assert.True(explicitZero.IsSuccess);
        Assert.Equal(0m, spyCalc.LastSummaryRequest!.YeastApparentAttenuationPercent);
        var zeroAssumption = Assert.Single(
            explicitZero.Value!.Assumptions,
            a => a.Key == "YeastApparentAttenuationPercent"
        );
        Assert.Equal("ExplicitInput", zeroAssumption.Source);
        Assert.Equal("0%", zeroAssumption.Value);
        Assert.Equal(0m, explicitZero.Value.PredictedAbvPercent);
        Assert.True(explicitZero.Value.PredictedFgSg > fromSource.Value.PredictedFgSg);
    }

    [Fact]
    public async Task Forecast_without_hops_and_without_attenuation_does_not_flag_bitterness_incomplete()
    {
        var malt = CreateMaltUsage(4500m);
        var repo = new SpyAnalysisReadRepo(CreateSource([malt], yeastAttenuation: null));
        var sut = CreateSut(ownerId, repo, new BrewRecipeAndBatchCalculator());

        var result = await sut.ForecastActualCompositionAsync(
            new BrewSessionActualForecastQuery(sessionId)
        );

        Assert.True(result.IsSuccess);
        var forecast = result.Value!;
        Assert.Equal(0, forecast.HopUsageCount);
        Assert.False(forecast.IsBitternessIncomplete);
        Assert.Equal(0m, forecast.PredictedIbu);
        Assert.Empty(forecast.ExcludedUsageIds);
        Assert.Contains("MissingYeastAttenuation", forecast.Diagnostics);
        Assert.DoesNotContain("MissingBoilGravity", forecast.Diagnostics);
        Assert.Null(forecast.PredictedFgSg);
        Assert.Null(forecast.PredictedAbvPercent);
    }

    [Fact]
    public async Task Forecast_missing_hop_data_marks_incomplete_withholds_partial_ibu_and_reports_actual_usage_ids_once()
    {
        var malt = CreateMaltUsage(4500m);
        var validHop = CreateHopUsage();
        var missingMassPlanLineId = Guid.Parse("77777777-7777-7777-7777-777777777702");
        var missingMassHop = CreateHopUsage(planIngredientId: missingMassPlanLineId) with
        {
            Amount = 10m,
            Unit = "ml",
            DensityGPerMl = null,
        };
        var missingFormPlanLineId = Guid.Parse("77777777-7777-7777-7777-777777777703");
        var missingFormHop = CreateHopUsage(planIngredientId: missingFormPlanLineId) with
        {
            Form = null,
        };
        var missingAaHop = CreateHopUsage() with { AlphaAcidPercent = null };
        var missingTimingHop = CreateHopUsage() with
        {
            PlannedDurationSeconds = null,
            PlannedRelativeOffsetSeconds = null,
            PlannedTotalBoilDurationSeconds = null,
        };

        var calc = new BrewRecipeAndBatchCalculator();
        var sutFactory = (IReadOnlyList<BrewSessionForecastUsageInput> usages) =>
            CreateSut(
                ownerId,
                new SpyAnalysisReadRepo(CreateSource(usages, yeastAttenuation: 76m)),
                calc
            );

        // Missing mass (ml without density)
        var massRes = await sutFactory([malt, validHop, missingMassHop])
            .ForecastActualCompositionAsync(
                new BrewSessionActualForecastQuery(sessionId, PreBoilVolumeMl: 25000m)
            );
        Assert.True(massRes.IsSuccess);
        Assert.True(massRes.Value!.IsBitternessIncomplete);
        Assert.Null(massRes.Value.PredictedIbu);
        Assert.Equal([missingMassHop.UsageId], massRes.Value.ExcludedUsageIds);
        Assert.DoesNotContain(missingMassPlanLineId, massRes.Value.ExcludedUsageIds);

        // Missing hop form
        var formRes = await sutFactory([malt, validHop, missingFormHop])
            .ForecastActualCompositionAsync(
                new BrewSessionActualForecastQuery(sessionId, PreBoilVolumeMl: 25000m)
            );
        Assert.True(formRes.IsSuccess);
        Assert.True(formRes.Value!.IsBitternessIncomplete);
        Assert.Null(formRes.Value.PredictedIbu);
        Assert.Contains("MissingHopForm", formRes.Value.Diagnostics);
        Assert.Equal([missingFormHop.UsageId], formRes.Value.ExcludedUsageIds);
        Assert.DoesNotContain(missingFormPlanLineId, formRes.Value.ExcludedUsageIds);

        // Missing alpha acid
        var aaRes = await sutFactory([malt, validHop, missingAaHop])
            .ForecastActualCompositionAsync(
                new BrewSessionActualForecastQuery(sessionId, PreBoilVolumeMl: 25000m)
            );
        Assert.True(aaRes.IsSuccess);
        Assert.True(aaRes.Value!.IsBitternessIncomplete);
        Assert.Null(aaRes.Value.PredictedIbu);
        Assert.Contains("MissingHopAlphaAcid", aaRes.Value.Diagnostics);
        Assert.Equal([missingAaHop.UsageId], aaRes.Value.ExcludedUsageIds);

        // Missing timing
        var timingRes = await sutFactory([malt, validHop, missingTimingHop])
            .ForecastActualCompositionAsync(
                new BrewSessionActualForecastQuery(sessionId, PreBoilVolumeMl: 25000m)
            );
        Assert.True(timingRes.IsSuccess);
        Assert.True(timingRes.Value!.IsBitternessIncomplete);
        Assert.Null(timingRes.Value.PredictedIbu);
        Assert.Contains(
            $"MissingHopTiming:{missingTimingHop.UsageId}",
            timingRes.Value.Diagnostics
        );
        Assert.Equal([missingTimingHop.UsageId], timingRes.Value.ExcludedUsageIds);

        // Unavailable bitterness calculation (MashExtraction without KettleLossMl)
        var unavailableSource = CreateSource(
            [malt, validHop],
            yeastAttenuation: 76m,
            planEfficiencyBasis: "MashExtraction",
            planKettleLossMl: null
        );
        var unavailRes = await CreateSut(ownerId, new SpyAnalysisReadRepo(unavailableSource), calc)
            .ForecastActualCompositionAsync(
                new BrewSessionActualForecastQuery(sessionId, PreBoilVolumeMl: 25000m)
            );
        Assert.True(unavailRes.IsSuccess);
        Assert.True(unavailRes.Value!.IsBitternessIncomplete);
        Assert.Null(unavailRes.Value.PredictedIbu);
        Assert.Contains(
            "MashExtractionRequiresKettleLossForFermenterVolume",
            unavailRes.Value.Diagnostics
        );
    }

    [Fact]
    public async Task Forecast_preserves_assumptions_and_distinct_ordinal_diagnostics_when_calculator_returns_no_data()
    {
        var malt = CreateMaltUsage(4500m);
        var hop = CreateHopUsage();
        var repo = new SpyAnalysisReadRepo(CreateSource([malt, hop], yeastAttenuation: 76m));
        var stubCalc = new NullDataDiagnosticStubCalculator();
        var sut = CreateSut(ownerId, repo, stubCalc);

        var result = await sut.ForecastActualCompositionAsync(
            new BrewSessionActualForecastQuery(sessionId, PreBoilVolumeMl: 25000m)
        );

        Assert.True(result.IsSuccess);
        var forecast = result.Value!;
        Assert.True(forecast.IsBitternessIncomplete);
        Assert.Null(forecast.PredictedIbu);

        Assert.Contains(forecast.Assumptions, a => a.Key == "BatchAssumption");
        Assert.Contains(forecast.Assumptions, a => a.Key == "SummaryAssumption");

        Assert.Equal(["ErrA", "MissA", "WarnA", "ErrB", "MissB", "warnA"], forecast.Diagnostics);
    }

    [Fact]
    public void Direct_compute_preserves_real_calculator_error_codes_when_summary_data_is_null()
    {
        var malt = CreateMaltUsage(4500m);
        var hop = CreateHopUsage();
        var source = CreateSource([malt, hop], yeastAttenuation: 76m);

        // Bypass query validation to confirm calculator errors survive even when summary.Data is null.
        var forecast = BrewSessionActualForecastCalculator.Compute(
            source,
            new BrewSessionActualForecastQuery(sessionId, BoilGravitySg: 0.5m),
            new BrewRecipeAndBatchCalculator()
        );

        Assert.Contains("OutOfRangeGravity", forecast.Diagnostics);
        Assert.True(forecast.IsBitternessIncomplete);
        Assert.Null(forecast.PredictedIbu);
    }

    [Fact]
    public async Task Forecast_validates_new_input_ranges_exclusivity_and_normalization_before_repository()
    {
        var malt = CreateMaltUsage(4500m);
        var hop = CreateHopUsage();
        var repo = new SpyAnalysisReadRepo(CreateSource([malt, hop], yeastAttenuation: null));
        var spyCalc = new BrewSessionForecastCalculatorSpy();
        var sut = CreateSut(ownerId, repo, spyCalc);

        foreach (
            var badVolume in new[]
            {
                0m,
                -1m,
                0.0000009m,
                1_000_000_000_000m,
                999_999_999_999.9999994m,
            }
        )
        {
            var res = await sut.ForecastActualCompositionAsync(
                new BrewSessionActualForecastQuery(sessionId, PreBoilVolumeMl: badVolume)
            );
            Assert.False(res.IsSuccess, $"Expected PreBoilVolumeMl={badVolume} to fail");
            Assert.Equal(QueryFailureKind.InvalidRequest, res.Error!.Kind);
            Assert.Equal("PreBoilVolumeMl", res.Error.Field);
        }

        foreach (var badAtten in new[] { -1m, -0.000001m, 110.000001m, 150m })
        {
            var res = await sut.ForecastActualCompositionAsync(
                new BrewSessionActualForecastQuery(
                    sessionId,
                    YeastApparentAttenuationPercent: badAtten
                )
            );
            Assert.False(
                res.IsSuccess,
                $"Expected YeastApparentAttenuationPercent={badAtten} to fail"
            );
            Assert.Equal(QueryFailureKind.InvalidRequest, res.Error!.Kind);
            Assert.Equal("YeastApparentAttenuationPercent", res.Error.Field);
        }

        foreach (var badSg in new[] { 0.979999m, 1.250001m })
        {
            var res = await sut.ForecastActualCompositionAsync(
                new BrewSessionActualForecastQuery(sessionId, BoilGravitySg: badSg)
            );
            Assert.False(res.IsSuccess, $"Expected BoilGravitySg={badSg} to fail");
            Assert.Equal(QueryFailureKind.InvalidRequest, res.Error!.Kind);
            Assert.Equal("BoilGravitySg", res.Error.Field);
        }

        foreach (var badBrix in new[] { -5.000001m, 50.000001m })
        {
            var res = await sut.ForecastActualCompositionAsync(
                new BrewSessionActualForecastQuery(sessionId, BoilGravityBrix: badBrix)
            );
            Assert.False(res.IsSuccess, $"Expected BoilGravityBrix={badBrix} to fail");
            Assert.Equal(QueryFailureKind.InvalidRequest, res.Error!.Kind);
            Assert.Equal("BoilGravityBrix", res.Error.Field);
        }

        var bothRes = await sut.ForecastActualCompositionAsync(
            new BrewSessionActualForecastQuery(
                sessionId,
                BoilGravitySg: 1.050m,
                BoilGravityBrix: 12.5m
            )
        );
        Assert.False(bothRes.IsSuccess);
        Assert.Equal(QueryFailureKind.InvalidRequest, bothRes.Error!.Kind);
        Assert.Equal("BoilGravityBrix", bothRes.Error.Field);

        Assert.Equal(0, repo.LoadCallCount);

        // Numeric normalization matches plan adaptation (6 decimal places AwayFromZero) without mutating caller query.
        var unroundedQuery = new BrewSessionActualForecastQuery(
            sessionId,
            PreBoilVolumeMl: 25000.1234567m,
            YeastApparentAttenuationPercent: 76.1234567m
        );
        var normalizedRes = await sut.ForecastActualCompositionAsync(unroundedQuery);
        Assert.True(normalizedRes.IsSuccess);
        Assert.Equal(25000.123457m, spyCalc.LastSummaryRequest!.PreBoilVolumeMl);
        Assert.Equal(76.123457m, spyCalc.LastSummaryRequest.YeastApparentAttenuationPercent);
        Assert.Equal(25000.1234567m, unroundedQuery.PreBoilVolumeMl);
        Assert.Equal(76.1234567m, unroundedQuery.YeastApparentAttenuationPercent);

        // Valid boundaries pass validation and invoke repository.
        Assert.True(
            (
                await sut.ForecastActualCompositionAsync(
                    new BrewSessionActualForecastQuery(
                        sessionId,
                        PreBoilVolumeMl: 0.000001m,
                        YeastApparentAttenuationPercent: 0m
                    )
                )
            ).IsSuccess
        );
        Assert.True(
            (
                await sut.ForecastActualCompositionAsync(
                    new BrewSessionActualForecastQuery(
                        sessionId,
                        PreBoilVolumeMl: 999_999_999_999.999999m,
                        YeastApparentAttenuationPercent: 110m
                    )
                )
            ).IsSuccess
        );
        Assert.True(
            (
                await sut.ForecastActualCompositionAsync(
                    new BrewSessionActualForecastQuery(sessionId, BoilGravitySg: 0.980m)
                )
            ).IsSuccess
        );
        Assert.True(
            (
                await sut.ForecastActualCompositionAsync(
                    new BrewSessionActualForecastQuery(sessionId, BoilGravitySg: 1.250m)
                )
            ).IsSuccess
        );
        Assert.True(
            (
                await sut.ForecastActualCompositionAsync(
                    new BrewSessionActualForecastQuery(sessionId, BoilGravityBrix: -5m)
                )
            ).IsSuccess
        );
        Assert.True(
            (
                await sut.ForecastActualCompositionAsync(
                    new BrewSessionActualForecastQuery(sessionId, BoilGravityBrix: 50m)
                )
            ).IsSuccess
        );
    }

    [Fact]
    public async Task Forecast_enforces_auth_owner_denial_raw_plan_preservation_and_read_only_access()
    {
        var malt = CreateMaltUsage(4500m);
        var hop = CreateHopUsage();
        var repo = new SpyAnalysisReadRepo(
            CreateSource(
                [malt, hop],
                yeastAttenuation: null,
                targetVolumeMl: 22000m,
                targetVolumeBasis: "PostBoil",
                planKettleLossMl: 2000m
            )
        );
        var calc = new BrewSessionForecastCalculatorSpy();

        // Unauthenticated
        var unauthSut = CreateSut(Guid.Empty, repo, calc);
        var unauthRes = await unauthSut.ForecastActualCompositionAsync(
            new BrewSessionActualForecastQuery(sessionId, PreBoilVolumeMl: 25000m)
        );
        Assert.Equal(QueryFailureKind.AuthenticationRequired, unauthRes.Error!.Kind);
        Assert.Equal(0, repo.LoadCallCount);

        // Cross-owner denied by repository scope
        var otherSut = CreateSut(otherOwnerId, repo, calc);
        var otherRes = await otherSut.ForecastActualCompositionAsync(
            new BrewSessionActualForecastQuery(sessionId, PreBoilVolumeMl: 25000m)
        );
        Assert.Equal(QueryFailureKind.NotFound, otherRes.Error!.Kind);
        Assert.Null(calc.LastSummaryRequest);

        // Viewer read succeeds and preserves raw PostBoil planned targets (finding #11)
        var viewerSut = CreateSut(
            ownerId,
            repo,
            calc,
            correctionService: null,
            canMutateDomain: false
        );
        var viewerRes = await viewerSut.ForecastActualCompositionAsync(
            new BrewSessionActualForecastQuery(
                sessionId,
                PreBoilVolumeMl: 25000m,
                YeastApparentAttenuationPercent: 76m
            )
        );
        Assert.True(viewerRes.IsSuccess);
        Assert.Equal(22000m, viewerRes.Value!.PlannedTargets.TargetVolumeMl);
        Assert.Equal("PostBoil", viewerRes.Value.PlannedTargets.TargetVolumeBasis);
        Assert.Contains(
            viewerRes.Value.Assumptions,
            a => a.Key == "TargetVolumeNormalizedToIntoFermenter"
        );
        Assert.True(viewerRes.Value.PredictedIbu is > 0m);
        Assert.True(viewerRes.Value.PredictedFgSg is > 0m);
        Assert.True(viewerRes.Value.PredictedAbvPercent is > 0m);
    }

    [Fact]
    public async Task Forecast_uses_corrected_hydrometer_preboil_gravity_over_raw_with_selected_measurement_provenance()
    {
        var previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("ru-RU");

            var malt = CreateMaltUsage(4500m);
            var hop = CreateHopUsage();
            var measId = Guid.Parse("55555555-5555-5555-5555-555555555501");
            var mRevId = Guid.Parse("66666666-6666-6666-6666-666666666601");
            var selectedGravity = new BrewSessionForecastMeasurement(
                measId,
                mRevId,
                new BrewMeasurementCorrectionInput(
                    mRevId,
                    "Density",
                    RawValue: 1.040m,
                    RawUnit: "SG",
                    Method: "Hydrometer",
                    Stage: "PreBoil",
                    FermentationContext: "BeforeAlcohol",
                    TemperatureC: 60m,
                    InstrumentOffset: 0m,
                    InstrumentOffsetUnit: "SG",
                    CalibrationTemperatureC: 20m,
                    WortCorrectionFactor: null
                )
            );

            var calc = new BrewRecipeAndBatchCalculator();
            var spyCalc = new BrewSessionForecastCalculatorSpy();
            var corrService = new BrewMeasurementCorrectionService(
                new MeasurementCorrectionCalculator(),
                new UnitConversionCalculator()
            );
            var expectedCorrected = corrService.ComputeCorrection(selectedGravity.Input);
            Assert.Equal("Calculated", expectedCorrected.State);
            Assert.True(expectedCorrected.CorrectedValue > 1.040m);

            var source = CreateSource([malt, hop], yeastAttenuation: 76m) with
            {
                SelectedPreBoilGravity = selectedGravity,
            };
            var sut = CreateSut(ownerId, new SpyAnalysisReadRepo(source), spyCalc, corrService);
            var res = await sut.ForecastActualCompositionAsync(
                new BrewSessionActualForecastQuery(sessionId)
            );

            Assert.True(res.IsSuccess);
            var forecast = res.Value!;
            Assert.Equal(
                expectedCorrected.CorrectedValue,
                spyCalc.LastSummaryRequest!.BoilGravitySg
            );
            Assert.NotEqual(1.040m, spyCalc.LastSummaryRequest.BoilGravitySg);
            Assert.False(forecast.IsBitternessIncomplete);
            Assert.True(forecast.PredictedIbu is > 0m);
            Assert.Empty(forecast.ExcludedUsageIds);

            // Compare against raw 1.040 SG -> corrected hot sample has higher gravity, so lower IBU.
            var rawRes = await CreateSut(
                    ownerId,
                    new SpyAnalysisReadRepo(CreateSource([malt, hop], yeastAttenuation: 76m)),
                    calc
                )
                .ForecastActualCompositionAsync(
                    new BrewSessionActualForecastQuery(sessionId, BoilGravitySg: 1.040m)
                );
            Assert.True(forecast.PredictedIbu < rawRes.Value!.PredictedIbu);

            var assumption = Assert.Single(forecast.Assumptions, a => a.Key == "BoilGravitySg");
            Assert.Equal("SelectedMeasurement", assumption.Source);
            Assert.NotEqual("ExplicitInput", assumption.Source);
            Assert.DoesNotContain(",", assumption.Value, StringComparison.Ordinal);
            Assert.Contains(measId.ToString("D"), assumption.Notes, StringComparison.Ordinal);
            Assert.Contains(mRevId.ToString("D"), assumption.Notes, StringComparison.Ordinal);
            Assert.Contains("hydrometer_temp_lyons", assumption.Notes, StringComparison.Ordinal);
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    [Fact]
    public async Task Forecast_uses_corrected_refractometer_brix_and_converted_selected_volume_with_field_precedence()
    {
        var malt = CreateMaltUsage(4500m);
        var hop = CreateHopUsage();
        var gravMeasId = Guid.Parse("55555555-5555-5555-5555-555555555502");
        var gravRevId = Guid.Parse("66666666-6666-6666-6666-666666666602");
        var volMeasId = Guid.Parse("55555555-5555-5555-5555-555555555503");
        var volRevId = Guid.Parse("66666666-6666-6666-6666-666666666603");

        var refractoGravity = new BrewSessionForecastMeasurement(
            gravMeasId,
            gravRevId,
            new BrewMeasurementCorrectionInput(
                gravRevId,
                "Density",
                RawValue: 12.0m,
                RawUnit: "Brix",
                Method: "Refractometer",
                Stage: "PreBoil",
                FermentationContext: "BeforeAlcohol",
                TemperatureC: null,
                InstrumentOffset: null,
                InstrumentOffsetUnit: null,
                CalibrationTemperatureC: null,
                WortCorrectionFactor: 1.04m
            )
        );
        var litersVolume = new BrewSessionForecastMeasurement(
            volMeasId,
            volRevId,
            new BrewMeasurementCorrectionInput(
                volRevId,
                "Volume",
                RawValue: 25m,
                RawUnit: "L",
                Method: "Volumetric",
                Stage: "PreBoil",
                FermentationContext: "BeforeAlcohol",
                TemperatureC: null,
                InstrumentOffset: null,
                InstrumentOffsetUnit: null,
                CalibrationTemperatureC: null,
                WortCorrectionFactor: null
            )
        );

        var corrService = new BrewMeasurementCorrectionService(
            new MeasurementCorrectionCalculator(),
            new UnitConversionCalculator()
        );
        var expectedBrix = corrService.ComputeCorrection(refractoGravity.Input).CorrectedValue;
        Assert.NotNull(expectedBrix);

        // Selected refractometer Brix used directly when no explicit gravity
        var srcGrav = CreateSource([malt, hop], yeastAttenuation: null) with
        {
            SelectedPreBoilGravity = refractoGravity,
            SelectedPreBoilVolume = litersVolume,
        };
        var spyCalc = new BrewSessionForecastCalculatorSpy();
        var gravRes = await CreateSut(
                ownerId,
                new SpyAnalysisReadRepo(srcGrav),
                spyCalc,
                corrService
            )
            .ForecastActualCompositionAsync(
                new BrewSessionActualForecastQuery(sessionId, PreBoilVolumeMl: 30000m)
            );
        Assert.True(gravRes.IsSuccess);
        // Selected gravity overrides explicit PreBoilVolumeMl derivation!
        Assert.Equal(expectedBrix, spyCalc.LastSummaryRequest!.BoilGravityBrix);
        Assert.DoesNotContain(gravRes.Value!.Assumptions, a => a.Key == "DerivedBoilGravitySg");
        var gravAssumption = Assert.Single(
            gravRes.Value.Assumptions,
            a => a.Key == "BoilGravityBrix"
        );
        Assert.Equal("SelectedMeasurement", gravAssumption.Source);
        Assert.Contains(gravMeasId.ToString("D"), gravAssumption.Notes, StringComparison.Ordinal);
        Assert.Contains(gravRevId.ToString("D"), gravAssumption.Notes, StringComparison.Ordinal);
        // Missing attenuation does not mark bitterness incomplete
        Assert.False(gravRes.Value.IsBitternessIncomplete);
        Assert.True(gravRes.Value.PredictedIbu is > 0m);
        Assert.Contains("MissingYeastAttenuation", gravRes.Value.Diagnostics);

        // Explicit BoilGravitySg overrides selected pre-boil gravity and volume
        var explicitGravRes = await CreateSut(
                ownerId,
                new SpyAnalysisReadRepo(srcGrav),
                spyCalc,
                corrService
            )
            .ForecastActualCompositionAsync(
                new BrewSessionActualForecastQuery(sessionId, BoilGravitySg: 1.090m)
            );
        Assert.True(explicitGravRes.IsSuccess);
        Assert.Equal(1.090m, spyCalc.LastSummaryRequest!.BoilGravitySg);
        Assert.Null(spyCalc.LastSummaryRequest.BoilGravityBrix);
        var explicitAssumption = Assert.Single(
            explicitGravRes.Value!.Assumptions,
            a => a.Key == "BoilGravitySg"
        );
        Assert.Equal("ExplicitInput", explicitAssumption.Source);
        Assert.True(explicitGravRes.Value.PredictedIbu < gravRes.Value.PredictedIbu);

        // When no gravity (explicit or selected), selected volume (25 L -> 25000 ml) drives derivation
        var srcVolOnly = CreateSource([malt, hop], yeastAttenuation: 76m) with
        {
            SelectedPreBoilVolume = litersVolume,
        };
        var volRes = await CreateSut(
                ownerId,
                new SpyAnalysisReadRepo(srcVolOnly),
                spyCalc,
                corrService
            )
            .ForecastActualCompositionAsync(new BrewSessionActualForecastQuery(sessionId));
        Assert.True(volRes.IsSuccess);
        Assert.Equal(25000m, spyCalc.LastSummaryRequest!.PreBoilVolumeMl);
        Assert.Contains(volRes.Value!.Assumptions, a => a.Key == "DerivedBoilGravitySg");
        var volAssumption = Assert.Single(
            volRes.Value.Assumptions,
            a => a.Key == "PreBoilVolumeMl"
        );
        Assert.Equal("SelectedMeasurement", volAssumption.Source);
        Assert.Contains("25000", volAssumption.Value, StringComparison.Ordinal);
        Assert.Contains(volMeasId.ToString("D"), volAssumption.Notes, StringComparison.Ordinal);
        Assert.Contains(volRevId.ToString("D"), volAssumption.Notes, StringComparison.Ordinal);
        Assert.False(volRes.Value.IsBitternessIncomplete);
        Assert.True(volRes.Value.PredictedIbu is > 0m);

        // Explicit PreBoilVolumeMl overrides selected PreBoilVolume
        var explicitVolRes = await CreateSut(
                ownerId,
                new SpyAnalysisReadRepo(srcVolOnly),
                spyCalc,
                corrService
            )
            .ForecastActualCompositionAsync(
                new BrewSessionActualForecastQuery(sessionId, PreBoilVolumeMl: 30000m)
            );
        Assert.True(explicitVolRes.IsSuccess);
        Assert.Equal(30000m, spyCalc.LastSummaryRequest!.PreBoilVolumeMl);
        var expVolAssumption = Assert.Single(
            explicitVolRes.Value!.Assumptions,
            a => a.Key == "PreBoilVolumeMl"
        );
        Assert.Equal("ExplicitInput", expVolAssumption.Source);
        Assert.True(explicitVolRes.Value.PredictedIbu > volRes.Value.PredictedIbu);
    }

    [Fact]
    public async Task Forecast_never_falls_back_to_raw_unusable_measurement_and_emits_diagnostics()
    {
        var malt = CreateMaltUsage(4500m);
        var hop = CreateHopUsage();
        var measId = Guid.NewGuid();
        var mRevId = Guid.NewGuid();
        var volMeasId = Guid.NewGuid();
        var volRevId = Guid.NewGuid();

        // Refractometer missing WortCorrectionFactor -> MUST NOT fall back to raw 12.0 Brix
        var badRefracto = new BrewSessionForecastMeasurement(
            measId,
            mRevId,
            new BrewMeasurementCorrectionInput(
                mRevId,
                "Density",
                RawValue: 12.0m,
                RawUnit: "Brix",
                Method: "Refractometer",
                Stage: "PreBoil",
                FermentationContext: "BeforeAlcohol",
                TemperatureC: null,
                InstrumentOffset: null,
                InstrumentOffsetUnit: null,
                CalibrationTemperatureC: null,
                WortCorrectionFactor: null
            )
        );
        var srcNoFallback = CreateSource([malt, hop], yeastAttenuation: 76m) with
        {
            SelectedPreBoilGravity = badRefracto,
        };
        var resNoFallback = await CreateSut(
                ownerId,
                new SpyAnalysisReadRepo(srcNoFallback),
                new BrewRecipeAndBatchCalculator()
            )
            .ForecastActualCompositionAsync(new BrewSessionActualForecastQuery(sessionId));
        Assert.True(resNoFallback.IsSuccess);
        Assert.Null(resNoFallback.Value!.PredictedIbu);
        Assert.True(resNoFallback.Value.IsBitternessIncomplete);
        Assert.Contains(
            "SelectedMeasurementCorrectionUnavailable:PreBoilGravity",
            resNoFallback.Value.Diagnostics
        );
        Assert.Contains("MissingBoilGravity", resNoFallback.Value.Diagnostics);
        Assert.DoesNotContain(
            resNoFallback.Value.Assumptions,
            a => a.Key is "BoilGravityBrix" or "BoilGravitySg"
        );

        // Unavailable selected gravity falls back to valid selected volume (never raw refractometer)
        var validVol = new BrewSessionForecastMeasurement(
            volMeasId,
            volRevId,
            new BrewMeasurementCorrectionInput(
                volRevId,
                "Volume",
                RawValue: 25m,
                RawUnit: "L",
                Method: "Volumetric",
                Stage: "PreBoil",
                FermentationContext: "BeforeAlcohol",
                TemperatureC: null,
                InstrumentOffset: null,
                InstrumentOffsetUnit: null,
                CalibrationTemperatureC: null,
                WortCorrectionFactor: null
            )
        );
        var srcVolFallback = srcNoFallback with { SelectedPreBoilVolume = validVol };
        var resVolFallback = await CreateSut(
                ownerId,
                new SpyAnalysisReadRepo(srcVolFallback),
                new BrewRecipeAndBatchCalculator()
            )
            .ForecastActualCompositionAsync(new BrewSessionActualForecastQuery(sessionId));
        Assert.True(resVolFallback.IsSuccess);
        Assert.Contains(
            "SelectedMeasurementCorrectionUnavailable:PreBoilGravity",
            resVolFallback.Value!.Diagnostics
        );
        Assert.Contains(resVolFallback.Value.Assumptions, a => a.Key == "DerivedBoilGravitySg");
        Assert.Contains(
            resVolFallback.Value.Assumptions,
            a => a.Key == "PreBoilVolumeMl" && a.Source == "SelectedMeasurement"
        );
        Assert.False(resVolFallback.Value.IsBitternessIncomplete);
        Assert.True(resVolFallback.Value.PredictedIbu is > 0m);

        // Unsupported unit and out-of-range outcomes from correction service are rejected
        var unsupportedUnitStub = new StubCorrectionService(
            new BrewMeasurementCorrectionOutcome(
                mRevId,
                "custom",
                "1.0.0",
                "Calculated",
                12m,
                "Plato",
                null,
                null,
                null,
                null
            )
        );
        var resUnit = await CreateSut(
                ownerId,
                new SpyAnalysisReadRepo(srcNoFallback),
                new BrewRecipeAndBatchCalculator(),
                unsupportedUnitStub
            )
            .ForecastActualCompositionAsync(new BrewSessionActualForecastQuery(sessionId));
        Assert.Contains(
            "SelectedMeasurementUnsupportedUnit:PreBoilGravity",
            resUnit.Value!.Diagnostics
        );
        Assert.Null(resUnit.Value.PredictedIbu);
        Assert.True(resUnit.Value.IsBitternessIncomplete);

        var outOfRangeStub = new StubCorrectionService(
            new BrewMeasurementCorrectionOutcome(
                mRevId,
                "custom",
                "1.0.0",
                "Calculated",
                1.999m,
                "SG",
                null,
                null,
                null,
                null
            )
        );
        var resRange = await CreateSut(
                ownerId,
                new SpyAnalysisReadRepo(srcNoFallback),
                new BrewRecipeAndBatchCalculator(),
                outOfRangeStub
            )
            .ForecastActualCompositionAsync(new BrewSessionActualForecastQuery(sessionId));
        Assert.Contains(
            "SelectedMeasurementOutOfRange:PreBoilGravity",
            resRange.Value!.Diagnostics
        );
        Assert.Null(resRange.Value.PredictedIbu);
        Assert.True(resRange.Value.IsBitternessIncomplete);

        // Incompatible role rejected in Application defense-in-depth
        var incompatible = new BrewSessionForecastMeasurement(
            measId,
            mRevId,
            badRefracto.Input with
            {
                FermentationContext = "AlcoholPresent",
            }
        );
        var resIncompat = await CreateSut(
                ownerId,
                new SpyAnalysisReadRepo(
                    srcNoFallback with
                    {
                        SelectedPreBoilGravity = incompatible,
                    }
                ),
                new BrewRecipeAndBatchCalculator()
            )
            .ForecastActualCompositionAsync(new BrewSessionActualForecastQuery(sessionId));
        Assert.Contains(
            "SelectedMeasurementIncompatible:PreBoilGravity",
            resIncompat.Value!.Diagnostics
        );
        Assert.Null(resIncompat.Value.PredictedIbu);
        Assert.True(resIncompat.Value.IsBitternessIncomplete);

        // Direct Compute without correction service never falls back to raw
        var directNoSvc = BrewSessionActualForecastCalculator.Compute(
            srcNoFallback,
            new BrewSessionActualForecastQuery(sessionId),
            new BrewRecipeAndBatchCalculator(),
            measurementCorrectionService: null
        );
        Assert.Null(directNoSvc.PredictedIbu);
        Assert.True(directNoSvc.IsBitternessIncomplete);
        Assert.Contains(
            "SelectedMeasurementCorrectionServiceUnavailable:PreBoilGravity",
            directNoSvc.Diagnostics
        );
    }

    [Fact]
    public async Task Forecast_preserves_source_measurement_diagnostics_and_raw_postboil_plan_finding_11()
    {
        var malt = CreateMaltUsage(4500m);
        var hop = CreateHopUsage();
        var volMeasId = Guid.NewGuid();
        var volRevId = Guid.NewGuid();
        var src = CreateSource(
            [malt, hop],
            yeastAttenuation: null,
            targetVolumeMl: 22000m,
            targetVolumeBasis: "PostBoil",
            planKettleLossMl: 2000m
        ) with
        {
            SelectedPreBoilVolume = new BrewSessionForecastMeasurement(
                volMeasId,
                volRevId,
                new BrewMeasurementCorrectionInput(
                    volRevId,
                    "Volume",
                    25000m,
                    "ml",
                    "Volumetric",
                    "PreBoil",
                    "BeforeAlcohol",
                    null,
                    null,
                    null,
                    null,
                    null
                )
            ),
            MeasurementDiagnostics =
            [
                "SelectedMeasurementVoid:PreBoilGravity",
                "SelectedMeasurementVoid:PreBoilGravity",
            ],
        };

        var res = await CreateSut(
                ownerId,
                new SpyAnalysisReadRepo(src),
                new BrewRecipeAndBatchCalculator()
            )
            .ForecastActualCompositionAsync(new BrewSessionActualForecastQuery(sessionId));

        Assert.True(res.IsSuccess);
        var forecast = res.Value!;
        Assert.Equal(22000m, forecast.PlannedTargets.TargetVolumeMl);
        Assert.Equal("PostBoil", forecast.PlannedTargets.TargetVolumeBasis);
        Assert.Contains(
            forecast.Assumptions,
            a => a.Key == "TargetVolumeNormalizedToIntoFermenter"
        );
        Assert.Single(forecast.Diagnostics, d => d == "SelectedMeasurementVoid:PreBoilGravity");
        Assert.Contains("MissingYeastAttenuation", forecast.Diagnostics);
        Assert.Null(forecast.PredictedFgSg);
        Assert.Null(forecast.PredictedAbvPercent);
        Assert.False(forecast.IsBitternessIncomplete);
        Assert.True(forecast.PredictedIbu is > 0m);
    }

    [Fact]
    public async Task Forecast_captures_identical_hop_timing_for_russian_and_english_parent_outputs_and_preserves_plan_provenance()
    {
        var malt = CreateMaltUsage(4500m);
        var ruHop = CreateHopUsage() with
        {
            OriginalName = "Каскад",
            PlanStage = "Boil",
            PlannedDurationSeconds = 600,
            PlannedRelativeOffsetSeconds = null,
            PlannedTotalBoilDurationSeconds = null,
        };
        var enHop = CreateHopUsage() with
        {
            OriginalName = "Cascade",
            PlanStage = "Boil",
            PlannedDurationSeconds = 600,
            PlannedRelativeOffsetSeconds = null,
            PlannedTotalBoilDurationSeconds = null,
        };

        var spyRu = new BrewSessionForecastCalculatorSpy();
        var ruRes = await CreateSut(
                ownerId,
                new SpyAnalysisReadRepo(CreateSource([malt, ruHop], yeastAttenuation: 76m)),
                spyRu
            )
            .ForecastActualCompositionAsync(
                new BrewSessionActualForecastQuery(sessionId, PreBoilVolumeMl: 25000m)
            );

        var spyEn = new BrewSessionForecastCalculatorSpy();
        var enRes = await CreateSut(
                ownerId,
                new SpyAnalysisReadRepo(CreateSource([malt, enHop], yeastAttenuation: 76m)),
                spyEn
            )
            .ForecastActualCompositionAsync(
                new BrewSessionActualForecastQuery(sessionId, PreBoilVolumeMl: 25000m)
            );

        var ruCaptured = Assert.Single(spyRu.LastSummaryRequest!.HopAdditions);
        var enCaptured = Assert.Single(spyEn.LastSummaryRequest!.HopAdditions);
        Assert.Equal(TimeSpan.FromSeconds(600), ruCaptured.BoilTime);
        Assert.Equal(ruCaptured.BoilTime, enCaptured.BoilTime);
        Assert.Equal(ruRes.Value!.PredictedIbu, enRes.Value!.PredictedIbu);

        var ruAssumption = Assert.Single(
            ruRes.Value.Assumptions,
            a => a.Key == $"HopTiming:{ruHop.UsageId}"
        );
        Assert.Equal("BrewPlanSnapshot", ruAssumption.Source);
        Assert.Contains("600 s", ruAssumption.Value, StringComparison.Ordinal);
        var enAssumption = Assert.Single(
            enRes.Value.Assumptions,
            a => a.Key == $"HopTiming:{enHop.UsageId}"
        );
        Assert.Equal("BrewPlanSnapshot", enAssumption.Source);
        Assert.Contains("600 s", enAssumption.Value, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Forecast_with_partial_og_from_missing_malt_extract_withholds_fg_and_abv_but_keeps_direct_gravity_ibu()
    {
        var malt = CreateMaltUsage(4500m);
        var missingExtractMalt = CreateMaltUsage(500m) with
        {
            ExtractPercent = null,
            ExtractBasis = null,
            MoisturePercent = null,
            ReferenceExtractPercent = null,
            ReferenceExtractBasis = null,
            ReferenceMoisturePercent = null,
        };
        var hop = CreateHopUsage();
        var calc = new BrewRecipeAndBatchCalculator();
        var query = new BrewSessionActualForecastQuery(sessionId, BoilGravitySg: 1.050m);

        var partialRes = await CreateSut(
                ownerId,
                new SpyAnalysisReadRepo(
                    CreateSource([malt, missingExtractMalt, hop], yeastAttenuation: 76m)
                ),
                calc
            )
            .ForecastActualCompositionAsync(query);

        Assert.True(partialRes.IsSuccess);
        var partial = partialRes.Value!;
        Assert.Null(partial.PredictedFgSg);
        Assert.Null(partial.PredictedFgBrix);
        Assert.Null(partial.PredictedAbvPercent);
        Assert.Contains(DiagnosticCodes.MissingFermentableExtract, partial.Diagnostics);
        Assert.Single(partial.ExcludedUsageIds, id => id == missingExtractMalt.UsageId);
        Assert.True(partial.PredictedIbu is > 0m);
        Assert.False(partial.IsBitternessIncomplete);

        var restoredMalt = missingExtractMalt with
        {
            ExtractPercent = 80m,
            ExtractBasis = "DryBasis",
            MoisturePercent = 4m,
        };
        var completeRes = await CreateSut(
                ownerId,
                new SpyAnalysisReadRepo(
                    CreateSource([malt, restoredMalt, hop], yeastAttenuation: 76m)
                ),
                calc
            )
            .ForecastActualCompositionAsync(query);

        Assert.True(completeRes.IsSuccess);
        var complete = completeRes.Value!;
        Assert.True(complete.PredictedFgSg is > 0m);
        Assert.True(complete.PredictedFgBrix is > 0m);
        Assert.True(complete.PredictedAbvPercent is > 0m);
        Assert.Empty(complete.ExcludedUsageIds);
        Assert.True(complete.PredictedIbu is > 0m);
        Assert.False(complete.IsBitternessIncomplete);
    }

    [Fact]
    public async Task Forecast_with_skipped_fermentable_mass_withholds_derived_gravity_and_fg_abv_until_direct_gravity_or_mass_present()
    {
        var malt = CreateMaltUsage(4500m);
        var hop = CreateHopUsage();
        var skippedAdjunct = new BrewSessionForecastUsageInput(
            Guid.NewGuid(),
            Guid.NewGuid(),
            Guid.NewGuid(),
            "Liquid Malt Extract",
            Guid.NewGuid(),
            Amount: 500m,
            Unit: "ml",
            IngredientKind: "Adjunct",
            Form: "Syrup",
            AlphaAcidPercent: null,
            ColorEbc: 8m,
            ExtractPercent: 80m,
            ExtractBasis: "AsIs",
            MoisturePercent: null,
            DensityGPerMl: null,
            ReferenceExtractPercent: null,
            ReferenceExtractBasis: null,
            ReferenceColorEbc: null,
            PlanStage: "Boil",
            PlannedDurationSeconds: 900,
            PlannedRelativeOffsetSeconds: null,
            PlannedWhirlpoolTemperatureC: null,
            PlannedTotalBoilDurationSeconds: 3600
        );

        var missingMassRepo = new SpyAnalysisReadRepo(
            CreateSource([malt, hop, skippedAdjunct], yeastAttenuation: 76m)
        );
        var spyCalc = new BrewSessionForecastCalculatorSpy();
        var sut = CreateSut(ownerId, missingMassRepo, spyCalc);

        // No direct gravity: must NOT derive gravity from reduced grain bill.
        var derivedAttempt = await sut.ForecastActualCompositionAsync(
            new BrewSessionActualForecastQuery(sessionId, PreBoilVolumeMl: 25000m)
        );
        Assert.True(derivedAttempt.IsSuccess);
        var derivedForecast = derivedAttempt.Value!;
        Assert.Null(spyCalc.LastSummaryRequest!.PreBoilVolumeMl);
        Assert.Single(derivedForecast.ExcludedUsageIds, id => id == skippedAdjunct.UsageId);
        Assert.Null(derivedForecast.PredictedIbu);
        Assert.True(derivedForecast.IsBitternessIncomplete);
        Assert.DoesNotContain(derivedForecast.Assumptions, a => a.Key == "DerivedBoilGravitySg");
        Assert.Contains("MissingBoilGravity", derivedForecast.Diagnostics);
        Assert.Null(derivedForecast.PredictedFgSg);
        Assert.Null(derivedForecast.PredictedFgBrix);
        Assert.Null(derivedForecast.PredictedAbvPercent);

        // Direct SG with known volume: retains IBU and not incomplete, but still withholds FG/ABV.
        var withDirectSg = await sut.ForecastActualCompositionAsync(
            new BrewSessionActualForecastQuery(
                sessionId,
                PreBoilVolumeMl: 25000m,
                BoilGravitySg: 1.050m
            )
        );
        Assert.True(withDirectSg.IsSuccess);
        var directSgForecast = withDirectSg.Value!;
        Assert.Equal(20000m, spyCalc.LastSummaryRequest!.TargetVolumeMl);
        Assert.Single(directSgForecast.ExcludedUsageIds, id => id == skippedAdjunct.UsageId);
        Assert.True(directSgForecast.PredictedIbu is > 0m);
        Assert.False(directSgForecast.IsBitternessIncomplete);
        Assert.Null(directSgForecast.PredictedFgSg);
        Assert.Null(directSgForecast.PredictedFgBrix);
        Assert.Null(directSgForecast.PredictedAbvPercent);

        // Direct Brix with known volume: retains IBU and not incomplete, but still withholds FG/ABV.
        var withDirectBrix = await sut.ForecastActualCompositionAsync(
            new BrewSessionActualForecastQuery(
                sessionId,
                PreBoilVolumeMl: 25000m,
                BoilGravityBrix: 12.4m
            )
        );
        Assert.True(withDirectBrix.IsSuccess);
        var directBrixForecast = withDirectBrix.Value!;
        Assert.Equal(20000m, spyCalc.LastSummaryRequest!.TargetVolumeMl);
        Assert.Single(directBrixForecast.ExcludedUsageIds, id => id == skippedAdjunct.UsageId);
        Assert.True(directBrixForecast.PredictedIbu is > 0m);
        Assert.False(directBrixForecast.IsBitternessIncomplete);
        Assert.Null(directBrixForecast.PredictedFgSg);
        Assert.Null(directBrixForecast.PredictedFgBrix);
        Assert.Null(directBrixForecast.PredictedAbvPercent);

        // Restore resolvable mass => derived gravity and all metrics return.
        var resolvedAdjunct = skippedAdjunct with
        {
            DensityGPerMl = 1.2m,
        };
        var restoredSpy = new BrewSessionForecastCalculatorSpy();
        var restoredRes = await CreateSut(
                ownerId,
                new SpyAnalysisReadRepo(
                    CreateSource([malt, hop, resolvedAdjunct], yeastAttenuation: 76m)
                ),
                restoredSpy
            )
            .ForecastActualCompositionAsync(
                new BrewSessionActualForecastQuery(sessionId, PreBoilVolumeMl: 25000m)
            );
        Assert.True(restoredRes.IsSuccess);
        var restored = restoredRes.Value!;
        Assert.Equal(25000m, restoredSpy.LastSummaryRequest!.PreBoilVolumeMl);
        Assert.Contains(restored.Assumptions, a => a.Key == "DerivedBoilGravitySg");
        Assert.True(restored.PredictedIbu is > 0m);
        Assert.False(restored.IsBitternessIncomplete);
        Assert.True(restored.PredictedFgSg is > 0m);
        Assert.True(restored.PredictedFgBrix is > 0m);
        Assert.True(restored.PredictedAbvPercent is > 0m);
        Assert.Empty(restored.ExcludedUsageIds);
    }

    [Fact]
    public async Task Forecast_verified_zero_extract_AsIs_adjunct_without_density_matches_with_density_while_positive_or_unknown_blocks()
    {
        var malt = CreateMaltUsage(4500m);
        var hop = CreateHopUsage();
        var zeroAsIsNoDensity = new BrewSessionForecastUsageInput(
            Guid.NewGuid(),
            Guid.NewGuid(),
            Guid.NewGuid(),
            "Zero-Extract Flavoring",
            Guid.NewGuid(),
            Amount: 500m,
            Unit: "ml",
            IngredientKind: "Adjunct",
            Form: "Liquid",
            AlphaAcidPercent: null,
            ColorEbc: 0m,
            ExtractPercent: 0m,
            ExtractBasis: "AsIs",
            MoisturePercent: null,
            DensityGPerMl: null,
            ReferenceExtractPercent: null,
            ReferenceExtractBasis: null,
            ReferenceColorEbc: null,
            PlanStage: "Boil",
            PlannedDurationSeconds: 900,
            PlannedRelativeOffsetSeconds: null,
            PlannedWhirlpoolTemperatureC: null,
            PlannedTotalBoilDurationSeconds: 3600
        );
        var zeroAsIsWithDensity = zeroAsIsNoDensity with { DensityGPerMl = 1.2m };

        var query = new BrewSessionActualForecastQuery(sessionId, PreBoilVolumeMl: 25000m);
        var noDensityRes = await CreateSut(
                ownerId,
                new SpyAnalysisReadRepo(
                    CreateSource([malt, hop, zeroAsIsNoDensity], yeastAttenuation: 76m)
                ),
                new BrewRecipeAndBatchCalculator()
            )
            .ForecastActualCompositionAsync(query);
        var withDensityRes = await CreateSut(
                ownerId,
                new SpyAnalysisReadRepo(
                    CreateSource([malt, hop, zeroAsIsWithDensity], yeastAttenuation: 76m)
                ),
                new BrewRecipeAndBatchCalculator()
            )
            .ForecastActualCompositionAsync(query);

        Assert.True(noDensityRes.IsSuccess);
        Assert.True(withDensityRes.IsSuccess);
        var noDensity = noDensityRes.Value!;
        var withDensity = withDensityRes.Value!;

        Assert.Single(noDensity.ExcludedUsageIds, id => id == zeroAsIsNoDensity.UsageId);
        Assert.Empty(withDensity.ExcludedUsageIds);
        Assert.False(noDensity.IsBitternessIncomplete);
        Assert.True(noDensity.PredictedIbu is > 0m);
        Assert.Equal(withDensity.PredictedIbu, noDensity.PredictedIbu);
        Assert.Equal(withDensity.PredictedFgSg, noDensity.PredictedFgSg);
        Assert.Equal(withDensity.PredictedFgBrix, noDensity.PredictedFgBrix);
        Assert.Equal(withDensity.PredictedAbvPercent, noDensity.PredictedAbvPercent);

        // Pair integrity: lot 0% with null basis must NOT borrow ReferenceExtractBasis="AsIs".
        var brokenPair = zeroAsIsNoDensity with
        {
            ExtractBasis = null,
            ReferenceExtractPercent = 0m,
            ReferenceExtractBasis = "AsIs",
        };
        var brokenPairRes = await CreateSut(
                ownerId,
                new SpyAnalysisReadRepo(
                    CreateSource([malt, hop, brokenPair], yeastAttenuation: 76m)
                ),
                new BrewRecipeAndBatchCalculator()
            )
            .ForecastActualCompositionAsync(query);
        Assert.True(brokenPairRes.IsSuccess);
        Assert.Null(brokenPairRes.Value!.PredictedIbu);
        Assert.True(brokenPairRes.Value.IsBitternessIncomplete);
        Assert.Null(brokenPairRes.Value.PredictedFgSg);
        Assert.Null(brokenPairRes.Value.PredictedAbvPercent);

        // Lot over reference: lot 80% AsIs overrides reference 0% AsIs -> still blocks.
        var lotOverridesRef = zeroAsIsNoDensity with
        {
            ExtractPercent = 80m,
            ExtractBasis = "AsIs",
            ReferenceExtractPercent = 0m,
            ReferenceExtractBasis = "AsIs",
        };
        var lotOverridesRefRes = await CreateSut(
                ownerId,
                new SpyAnalysisReadRepo(
                    CreateSource([malt, hop, lotOverridesRef], yeastAttenuation: 76m)
                ),
                new BrewRecipeAndBatchCalculator()
            )
            .ForecastActualCompositionAsync(query);
        Assert.True(lotOverridesRefRes.IsSuccess);
        Assert.Null(lotOverridesRefRes.Value!.PredictedIbu);
        Assert.True(lotOverridesRefRes.Value.IsBitternessIncomplete);
        Assert.Null(lotOverridesRefRes.Value.PredictedFgSg);

        // Reference 0% AsIs when lot extract is null -> verified zero extract.
        var refZeroAsIs = zeroAsIsNoDensity with
        {
            ExtractPercent = null,
            ExtractBasis = null,
            ReferenceExtractPercent = 0m,
            ReferenceExtractBasis = "AsIs",
        };
        var refZeroRes = await CreateSut(
                ownerId,
                new SpyAnalysisReadRepo(
                    CreateSource([malt, hop, refZeroAsIs], yeastAttenuation: 76m)
                ),
                new BrewRecipeAndBatchCalculator()
            )
            .ForecastActualCompositionAsync(query);
        Assert.True(refZeroRes.IsSuccess);
        Assert.Equal(withDensity.PredictedIbu, refZeroRes.Value!.PredictedIbu);
        Assert.Equal(withDensity.PredictedAbvPercent, refZeroRes.Value.PredictedAbvPercent);

        // Unrelated incompleteness preserved: another malt missing extract still withholds FG/ABV.
        var maltMissingExtract = CreateMaltUsage(500m) with
        {
            ExtractPercent = null,
            ExtractBasis = null,
            ReferenceExtractPercent = null,
            ReferenceExtractBasis = null,
        };
        var unrelatedRes = await CreateSut(
                ownerId,
                new SpyAnalysisReadRepo(
                    CreateSource(
                        [malt, maltMissingExtract, hop, zeroAsIsNoDensity],
                        yeastAttenuation: 76m
                    )
                ),
                new BrewRecipeAndBatchCalculator()
            )
            .ForecastActualCompositionAsync(query);
        Assert.True(unrelatedRes.IsSuccess);
        Assert.Null(unrelatedRes.Value!.PredictedFgSg);
        Assert.Null(unrelatedRes.Value.PredictedAbvPercent);
    }

    [Fact]
    public async Task Forecast_incomplete_extract_uses_normalized_target_volume_for_ibu_and_withholds_when_target_missing()
    {
        var malt = CreateMaltUsage(4500m);
        var hop = CreateHopUsage();
        var missingDensitySyrup = new BrewSessionForecastUsageInput(
            Guid.NewGuid(),
            Guid.NewGuid(),
            Guid.NewGuid(),
            "Liquid Malt Extract",
            Guid.NewGuid(),
            Amount: 500m,
            Unit: "ml",
            IngredientKind: "Adjunct",
            Form: "Syrup",
            AlphaAcidPercent: null,
            ColorEbc: 8m,
            ExtractPercent: 80m,
            ExtractBasis: "AsIs",
            MoisturePercent: null,
            DensityGPerMl: null,
            ReferenceExtractPercent: null,
            ReferenceExtractBasis: null,
            ReferenceColorEbc: null,
            PlanStage: "Boil",
            PlannedDurationSeconds: 900,
            PlannedRelativeOffsetSeconds: null,
            PlannedWhirlpoolTemperatureC: null,
            PlannedTotalBoilDurationSeconds: 3600
        );

        var realCalc = new BrewRecipeAndBatchCalculator();
        var hopInput = new HopAdditionInput(
            hop.UsageId.ToString("D"),
            hop.OriginalName,
            hop.Amount,
            hop.AlphaAcidPercent,
            TimeSpan.FromSeconds(hop.PlannedDurationSeconds!.Value),
            HopForm.Pellet
        );
        var expected20LSgIbu = realCalc
            .CalculateBitterness(
                new BitternessRequest(
                    BatchVolumeMl: 20000m,
                    HopAdditions: [hopInput],
                    BoilGravitySg: 1.050m,
                    IbuMethod: IbuMethod.Tinseth
                )
            )
            .Data!.TotalIbu.Value;
        var expected20LBrixIbu = realCalc
            .CalculateBitterness(
                new BitternessRequest(
                    BatchVolumeMl: 20000m,
                    HopAdditions: [hopInput],
                    BoilGravityBrix: 12.4m,
                    IbuMethod: IbuMethod.Tinseth
                )
            )
            .Data!.TotalIbu.Value;

        var spy = new BrewSessionForecastCalculatorSpy();
        var sut = CreateSut(
            ownerId,
            new SpyAnalysisReadRepo(
                CreateSource([malt, hop, missingDensitySyrup], yeastAttenuation: 76m)
            ),
            spy
        );

        // 1. Direct SG with 20 L plan target -> uses 20000 ml (not partial-grist 20603.25 ml or 25000 ml preboil).
        var directSg = (
            await sut.ForecastActualCompositionAsync(
                new BrewSessionActualForecastQuery(
                    sessionId,
                    PreBoilVolumeMl: 25000m,
                    BoilGravitySg: 1.050m
                )
            )
        ).Value!;
        Assert.Equal(20000m, spy.LastSummaryRequest!.TargetVolumeMl);
        Assert.False(directSg.IsBitternessIncomplete);
        Assert.Equal(expected20LSgIbu, directSg.PredictedIbu);
        Assert.Contains(
            directSg.Assumptions,
            a => a.Key == "BitternessVolumeMl" && a.Source == "BrewPlanSnapshot"
        );
        Assert.Null(directSg.PredictedFgSg);
        Assert.Null(directSg.PredictedAbvPercent);

        // 2. Direct Brix with 20 L plan target -> uses 20000 ml and matches independent reference.
        var directBrix = (
            await sut.ForecastActualCompositionAsync(
                new BrewSessionActualForecastQuery(
                    sessionId,
                    PreBoilVolumeMl: 25000m,
                    BoilGravityBrix: 12.4m
                )
            )
        ).Value!;
        Assert.Equal(20000m, spy.LastSummaryRequest!.TargetVolumeMl);
        Assert.False(directBrix.IsBitternessIncomplete);
        Assert.Equal(expected20LBrixIbu, directBrix.PredictedIbu);
        Assert.Contains(
            directBrix.Assumptions,
            a => a.Key == "BitternessVolumeMl" && a.Source == "BrewPlanSnapshot"
        );

        // 3. Missing plan target (TargetVolumeMl = null) with direct SG + PreBoilVolume -> incomplete & withheld.
        var noTargetSource = CreateSource(
            [malt, hop, missingDensitySyrup],
            yeastAttenuation: 76m
        ) with
        {
            TargetVolumeMl = null,
            TargetVolumeBasis = null,
        };
        var noTarget = (
            await CreateSut(ownerId, new SpyAnalysisReadRepo(noTargetSource), realCalc)
                .ForecastActualCompositionAsync(
                    new BrewSessionActualForecastQuery(
                        sessionId,
                        PreBoilVolumeMl: 25000m,
                        BoilGravitySg: 1.050m
                    )
                )
        ).Value!;
        Assert.Null(noTarget.PredictedIbu);
        Assert.True(noTarget.IsBitternessIncomplete);
        Assert.Contains("SummaryVolumeUnavailable", noTarget.Diagnostics);

        // 4. Complete-grist control (density restored) -> uses full predicted fermenter volume, not 20000 ml.
        var restoredSpy = new BrewSessionForecastCalculatorSpy();
        var completeGrist = (
            await CreateSut(
                    ownerId,
                    new SpyAnalysisReadRepo(
                        CreateSource(
                            [malt, hop, missingDensitySyrup with { DensityGPerMl = 1.2m }],
                            yeastAttenuation: 76m
                        )
                    ),
                    restoredSpy
                )
                .ForecastActualCompositionAsync(
                    new BrewSessionActualForecastQuery(
                        sessionId,
                        PreBoilVolumeMl: 25000m,
                        BoilGravitySg: 1.050m
                    )
                )
        ).Value!;
        Assert.NotNull(completeGrist.PredictedIntoFermenterMl);
        Assert.True(completeGrist.PredictedIntoFermenterMl > 20000m);
        Assert.Equal(
            completeGrist.PredictedIntoFermenterMl,
            restoredSpy.LastSummaryRequest!.TargetVolumeMl
        );
        Assert.DoesNotContain(completeGrist.Assumptions, a => a.Key == "BitternessVolumeMl");
        var expectedFullGristIbu = realCalc
            .CalculateBitterness(
                new BitternessRequest(
                    BatchVolumeMl: completeGrist.PredictedIntoFermenterMl!.Value,
                    HopAdditions: [hopInput],
                    BoilGravitySg: 1.050m,
                    IbuMethod: IbuMethod.Tinseth
                )
            )
            .Data!.TotalIbu.Value;
        Assert.Equal(expectedFullGristIbu, completeGrist.PredictedIbu);
    }

    [Fact]
    public async Task Forecast_preserves_independent_ibu_and_color_when_modeled_partial_og_fails()
    {
        var malt = CreateMaltUsage(4500m);
        var hop = CreateHopUsage();
        var missingDensitySyrup = new BrewSessionForecastUsageInput(
            Guid.NewGuid(),
            Guid.NewGuid(),
            Guid.NewGuid(),
            "Liquid Malt Extract",
            Guid.NewGuid(),
            Amount: 500m,
            Unit: "ml",
            IngredientKind: "Adjunct",
            Form: "Syrup",
            AlphaAcidPercent: null,
            ColorEbc: 8m,
            ExtractPercent: 80m,
            ExtractBasis: "AsIs",
            MoisturePercent: null,
            DensityGPerMl: null,
            ReferenceExtractPercent: null,
            ReferenceExtractBasis: null,
            ReferenceColorEbc: null,
            PlanStage: "Boil",
            PlannedDurationSeconds: 900,
            PlannedRelativeOffsetSeconds: null,
            PlannedWhirlpoolTemperatureC: null,
            PlannedTotalBoilDurationSeconds: 3600
        );

        var realCalc = new BrewRecipeAndBatchCalculator();
        var hopInput = new HopAdditionInput(
            hop.UsageId.ToString("D"),
            hop.OriginalName,
            hop.Amount,
            hop.AlphaAcidPercent,
            TimeSpan.FromSeconds(hop.PlannedDurationSeconds!.Value),
            HopForm.Pellet
        );
        var maltInput = new FermentableInput(
            malt.UsageId.ToString("D"),
            malt.OriginalName,
            malt.Amount,
            malt.ExtractPercent,
            ExtractBasis.DryBasis,
            malt.MoisturePercent,
            malt.ColorEbc,
            AffectedByMashEfficiency: true
        );
        var expectedIbu = realCalc
            .CalculateBitterness(
                new BitternessRequest(
                    BatchVolumeMl: 3750m,
                    HopAdditions: [hopInput],
                    BoilGravitySg: 1.050m,
                    IbuMethod: IbuMethod.Tinseth
                )
            )
            .Data!.TotalIbu.Value;
        var expectedEbc = realCalc
            .CalculateColor(new ColorRequest(BatchVolumeMl: 3750m, Fermentables: [maltInput]))
            .Data!.Ebc.Value;

        // 1. Modeled partial OG fails at 3750 ml, but independent IBU and EBC still match standalone oracles.
        var spy = new BrewSessionForecastCalculatorSpy();
        var primaryRes = await CreateSut(
                ownerId,
                new SpyAnalysisReadRepo(
                    CreateSource(
                        [malt, hop, missingDensitySyrup],
                        yeastAttenuation: 76m,
                        targetVolumeMl: 3750m,
                        targetVolumeBasis: "IntoFermenter"
                    )
                ),
                spy
            )
            .ForecastActualCompositionAsync(
                new BrewSessionActualForecastQuery(sessionId, BoilGravitySg: 1.050m)
            );
        Assert.True(primaryRes.IsSuccess);
        var primary = primaryRes.Value!;
        Assert.Equal(expectedIbu, primary.PredictedIbu);
        Assert.False(primary.IsBitternessIncomplete);
        Assert.Equal(expectedEbc, primary.PredictedColorEbc);
        Assert.Contains(DiagnosticCodes.FormulaRangeExceeded, primary.Diagnostics);
        Assert.Contains(
            $"MissingFermentableMass:{missingDensitySyrup.UsageId}",
            primary.Diagnostics
        );
        Assert.Single(primary.ExcludedUsageIds, id => id == missingDensitySyrup.UsageId);
        Assert.Null(primary.PredictedFgSg);
        Assert.Null(primary.PredictedFgBrix);
        Assert.Null(primary.PredictedAbvPercent);
        var nonEfficiencyAssumptions = primary
            .Assumptions.Where(a => a.Key != "EfficiencyPercent")
            .ToArray();
        Assert.Equal(nonEfficiencyAssumptions.Distinct().Count(), nonEfficiencyAssumptions.Length);
        Assert.NotNull(spy.LastSummaryRequest);
        Assert.Equal(3750m, spy.LastSummaryRequest.TargetVolumeMl);
        Assert.NotNull(spy.LastBitternessRequest);
        Assert.Equal(3750m, spy.LastBitternessRequest.BatchVolumeMl);
        Assert.NotNull(spy.LastColorRequest);
        Assert.Equal(3750m, spy.LastColorRequest.BatchVolumeMl);

        // 2. Missing gravity independently: no fabricated IBU (and incomplete extract never derives gravity), EBC still preserved.
        var missingGravSpy = new BrewSessionForecastCalculatorSpy();
        var missingGravRes = await CreateSut(
                ownerId,
                new SpyAnalysisReadRepo(
                    CreateSource(
                        [malt, hop, missingDensitySyrup],
                        yeastAttenuation: 76m,
                        targetVolumeMl: 3750m,
                        targetVolumeBasis: "IntoFermenter"
                    )
                ),
                missingGravSpy
            )
            .ForecastActualCompositionAsync(
                new BrewSessionActualForecastQuery(sessionId, PreBoilVolumeMl: 25000m)
            );
        Assert.True(missingGravRes.IsSuccess);
        var missingGrav = missingGravRes.Value!;
        Assert.Null(missingGrav.PredictedIbu);
        Assert.True(missingGrav.IsBitternessIncomplete);
        Assert.Equal(expectedEbc, missingGrav.PredictedColorEbc);
        Assert.Contains(DiagnosticCodes.FormulaRangeExceeded, missingGrav.Diagnostics);
        Assert.Contains(
            $"MissingFermentableMass:{missingDensitySyrup.UsageId}",
            missingGrav.Diagnostics
        );
        Assert.Contains(DiagnosticCodes.MissingBoilGravity, missingGrav.Diagnostics);
        Assert.Contains(missingDensitySyrup.UsageId, missingGrav.ExcludedUsageIds);
        Assert.Contains(hop.UsageId, missingGrav.ExcludedUsageIds);
        Assert.Null(missingGrav.PredictedFgSg);
        Assert.Null(missingGrav.PredictedFgBrix);
        Assert.Null(missingGrav.PredictedAbvPercent);
        Assert.NotNull(missingGravSpy.LastColorRequest);
        Assert.Equal(3750m, missingGravSpy.LastColorRequest.BatchVolumeMl);

        // 3. Missing color independently: no fabricated color, IBU still preserved.
        var maltMissingColor = malt with
        {
            ColorEbc = null,
            ReferenceColorEbc = null,
        };
        var missingColorSpy = new BrewSessionForecastCalculatorSpy();
        var missingColorRes = await CreateSut(
                ownerId,
                new SpyAnalysisReadRepo(
                    CreateSource(
                        [maltMissingColor, hop, missingDensitySyrup],
                        yeastAttenuation: 76m,
                        targetVolumeMl: 3750m,
                        targetVolumeBasis: "IntoFermenter"
                    )
                ),
                missingColorSpy
            )
            .ForecastActualCompositionAsync(
                new BrewSessionActualForecastQuery(sessionId, BoilGravitySg: 1.050m)
            );
        Assert.True(missingColorRes.IsSuccess);
        var missingColor = missingColorRes.Value!;
        Assert.Null(missingColor.PredictedColorEbc);
        Assert.Equal(expectedIbu, missingColor.PredictedIbu);
        Assert.False(missingColor.IsBitternessIncomplete);
        Assert.Contains(DiagnosticCodes.FormulaRangeExceeded, missingColor.Diagnostics);
        Assert.Contains(
            $"MissingFermentableMass:{missingDensitySyrup.UsageId}",
            missingColor.Diagnostics
        );
        Assert.Contains(DiagnosticCodes.MissingFermentableColor, missingColor.Diagnostics);
        Assert.Single(missingColor.ExcludedUsageIds, id => id == missingDensitySyrup.UsageId);
        Assert.Null(missingColor.PredictedFgSg);
        Assert.Null(missingColor.PredictedFgBrix);
        Assert.Null(missingColor.PredictedAbvPercent);
        Assert.NotNull(missingColorSpy.LastBitternessRequest);
        Assert.Equal(3750m, missingColorSpy.LastBitternessRequest.BatchVolumeMl);

        // 4. Used reference assumptions (color, extract, moisture) remain recorded with provenance.
        var maltWithRef = malt with
        {
            ColorEbc = null,
            ExtractPercent = null,
            ExtractBasis = null,
            MoisturePercent = null,
            ReferenceColorEbc = 4m,
            ReferenceExtractPercent = 80m,
            ReferenceExtractBasis = "DryBasis",
            ReferenceMoisturePercent = 4m,
            ReferenceId = Guid.NewGuid(),
            ReferenceRevisionNumber = 2,
        };
        var refSpy = new BrewSessionForecastCalculatorSpy();
        var refRes = await CreateSut(
                ownerId,
                new SpyAnalysisReadRepo(
                    CreateSource(
                        [maltWithRef, hop, missingDensitySyrup],
                        yeastAttenuation: 76m,
                        targetVolumeMl: 3750m,
                        targetVolumeBasis: "IntoFermenter"
                    )
                ),
                refSpy
            )
            .ForecastActualCompositionAsync(
                new BrewSessionActualForecastQuery(sessionId, BoilGravitySg: 1.050m)
            );
        Assert.True(refRes.IsSuccess);
        var refForecast = refRes.Value!;
        Assert.Equal(expectedEbc, refForecast.PredictedColorEbc);
        Assert.Equal(expectedIbu, refForecast.PredictedIbu);
        Assert.False(refForecast.IsBitternessIncomplete);
        Assert.Single(
            refForecast.Assumptions,
            a => a.Key == $"Color:{maltWithRef.UsageId}" && a.Source == "CanonicalReference"
        );
        Assert.Single(
            refForecast.Assumptions,
            a => a.Key == $"Extract:{maltWithRef.UsageId}" && a.Source == "CanonicalReference"
        );
        Assert.Single(
            refForecast.Assumptions,
            a => a.Key == $"Moisture:{maltWithRef.UsageId}" && a.Source == "CanonicalReference"
        );
        var refNonEfficiencyAssumptions = refForecast
            .Assumptions.Where(a => a.Key != "EfficiencyPercent")
            .ToArray();
        Assert.Equal(
            refNonEfficiencyAssumptions.Distinct().Count(),
            refNonEfficiencyAssumptions.Length
        );
    }

    [Fact]
    public async Task Forecast_zero_extract_flavoring_and_hot_hop_uses_target_volume_for_ibu_and_keeps_zero_prediction_distinct()
    {
        var hop = CreateHopUsage();
        var flavoringNoDensity = new BrewSessionForecastUsageInput(
            Guid.NewGuid(),
            Guid.NewGuid(),
            Guid.NewGuid(),
            "Botanical Flavoring",
            Guid.NewGuid(),
            Amount: 500m,
            Unit: "ml",
            IngredientKind: "Adjunct",
            Form: "Liquid",
            AlphaAcidPercent: null,
            ColorEbc: null,
            ExtractPercent: 0m,
            ExtractBasis: "AsIs",
            MoisturePercent: null,
            DensityGPerMl: null,
            ReferenceExtractPercent: null,
            ReferenceExtractBasis: null,
            ReferenceColorEbc: null,
            PlanStage: "Boil",
            PlannedDurationSeconds: 900,
            PlannedRelativeOffsetSeconds: null,
            PlannedWhirlpoolTemperatureC: null,
            PlannedTotalBoilDurationSeconds: 3600
        );
        var flavoringWithDensity = flavoringNoDensity with { DensityGPerMl = 1.2m };
        var query = new BrewSessionActualForecastQuery(sessionId, BoilGravitySg: 1.050m);

        // 1. With 1.2 g/ml density: PredictedIntoFermenterMl is 0 ml, but bitterness uses 20000 ml fallback -> 24.74 IBU complete.
        var spyWithDensity = new BrewSessionForecastCalculatorSpy();
        var withDensityRes = await CreateSut(
                ownerId,
                new SpyAnalysisReadRepo(
                    CreateSource(
                        [flavoringWithDensity, hop],
                        yeastAttenuation: 76m,
                        targetVolumeMl: 20000m,
                        targetVolumeBasis: "IntoFermenter"
                    )
                ),
                spyWithDensity
            )
            .ForecastActualCompositionAsync(query);
        Assert.True(withDensityRes.IsSuccess);
        var withDensity = withDensityRes.Value!;
        Assert.Equal(0m, withDensity.PredictedIntoFermenterMl);
        Assert.Equal(24.74m, withDensity.PredictedIbu);
        Assert.False(withDensity.IsBitternessIncomplete);
        Assert.Empty(withDensity.ExcludedUsageIds);
        Assert.DoesNotContain("SummaryVolumeUnavailable", withDensity.Diagnostics);
        Assert.NotNull(spyWithDensity.LastSummaryRequest);
        Assert.Equal(20000m, spyWithDensity.LastSummaryRequest.TargetVolumeMl);
        Assert.NotNull(spyWithDensity.LastBitternessRequest);
        Assert.Equal(20000m, spyWithDensity.LastBitternessRequest.BatchVolumeMl);

        // 2. With absent density: flavoring is excluded for missing mass, bitterness uses 20000 ml -> 24.74 IBU complete.
        var spyNoDensity = new BrewSessionForecastCalculatorSpy();
        var noDensityRes = await CreateSut(
                ownerId,
                new SpyAnalysisReadRepo(
                    CreateSource(
                        [flavoringNoDensity, hop],
                        yeastAttenuation: 76m,
                        targetVolumeMl: 20000m,
                        targetVolumeBasis: "IntoFermenter"
                    )
                ),
                spyNoDensity
            )
            .ForecastActualCompositionAsync(query);
        Assert.True(noDensityRes.IsSuccess);
        var noDensity = noDensityRes.Value!;
        Assert.Null(noDensity.PredictedIntoFermenterMl);
        Assert.Equal(24.74m, noDensity.PredictedIbu);
        Assert.False(noDensity.IsBitternessIncomplete);
        Assert.Single(noDensity.ExcludedUsageIds, id => id == flavoringNoDensity.UsageId);
        Assert.NotNull(spyNoDensity.LastBitternessRequest);
        Assert.Equal(20000m, spyNoDensity.LastBitternessRequest.BatchVolumeMl);

        // 3. Positive predicted volume precedence: with malt added, positive PredictedIntoFermenterMl takes precedence over 20000 ml target.
        var malt = CreateMaltUsage(4500m);
        var spyPositive = new BrewSessionForecastCalculatorSpy();
        var positiveRes = await CreateSut(
                ownerId,
                new SpyAnalysisReadRepo(
                    CreateSource(
                        [malt, flavoringWithDensity, hop],
                        yeastAttenuation: 76m,
                        targetVolumeMl: 20000m,
                        targetVolumeBasis: "IntoFermenter"
                    )
                ),
                spyPositive
            )
            .ForecastActualCompositionAsync(query);
        Assert.True(positiveRes.IsSuccess);
        var positive = positiveRes.Value!;
        Assert.NotNull(positive.PredictedIntoFermenterMl);
        Assert.True(positive.PredictedIntoFermenterMl > 20000m);
        var realCalc = new BrewRecipeAndBatchCalculator();
        var expectedPositiveIbu = realCalc
            .CalculateBitterness(
                new BitternessRequest(
                    BatchVolumeMl: positive.PredictedIntoFermenterMl!.Value,
                    HopAdditions:
                    [
                        new HopAdditionInput(
                            hop.UsageId.ToString("D"),
                            hop.OriginalName,
                            hop.Amount,
                            hop.AlphaAcidPercent,
                            TimeSpan.FromSeconds(hop.PlannedDurationSeconds!.Value),
                            HopForm.Pellet
                        ),
                    ],
                    BoilGravitySg: 1.050m,
                    IbuMethod: IbuMethod.Tinseth
                )
            )
            .Data!.TotalIbu.Value;
        Assert.Equal(expectedPositiveIbu, positive.PredictedIbu);
        Assert.NotEqual(24.74m, positive.PredictedIbu);
        Assert.False(positive.IsBitternessIncomplete);
        Assert.NotNull(spyPositive.LastSummaryRequest);
        Assert.Equal(
            positive.PredictedIntoFermenterMl,
            spyPositive.LastSummaryRequest.TargetVolumeMl
        );
    }

    [Fact]
    public async Task Forecast_failed_summary_without_eligible_hops_preserves_color_and_does_not_invent_zero_ibu()
    {
        var malt = CreateMaltUsage(4500m);
        var missingDensitySyrup = new BrewSessionForecastUsageInput(
            Guid.NewGuid(),
            Guid.NewGuid(),
            Guid.NewGuid(),
            "Liquid Malt Extract",
            Guid.NewGuid(),
            Amount: 500m,
            Unit: "ml",
            IngredientKind: "Adjunct",
            Form: "Syrup",
            AlphaAcidPercent: null,
            ColorEbc: 8m,
            ExtractPercent: 80m,
            ExtractBasis: "AsIs",
            MoisturePercent: null,
            DensityGPerMl: null,
            ReferenceExtractPercent: null,
            ReferenceExtractBasis: null,
            ReferenceColorEbc: null,
            PlanStage: "Boil",
            PlannedDurationSeconds: 900,
            PlannedRelativeOffsetSeconds: null,
            PlannedWhirlpoolTemperatureC: null,
            PlannedTotalBoilDurationSeconds: 3600
        );

        var realCalc = new BrewRecipeAndBatchCalculator();
        var maltInput = new FermentableInput(
            malt.UsageId.ToString("D"),
            malt.OriginalName,
            malt.Amount,
            malt.ExtractPercent,
            ExtractBasis.DryBasis,
            malt.MoisturePercent,
            malt.ColorEbc,
            AffectedByMashEfficiency: true
        );
        var expectedEbc = realCalc
            .CalculateColor(new ColorRequest(BatchVolumeMl: 3750m, Fermentables: [maltInput]))
            .Data!.Ebc.Value;

        // 1. No hops at all when modeled partial OG fails at 3750 ml: preserve EBC, keep IBU null and not incomplete, never call bitterness.
        var noHopSpy = new BrewSessionForecastCalculatorSpy();
        var noHopRes = await CreateSut(
                ownerId,
                new SpyAnalysisReadRepo(
                    CreateSource(
                        [malt, missingDensitySyrup],
                        yeastAttenuation: 76m,
                        targetVolumeMl: 3750m,
                        targetVolumeBasis: "IntoFermenter"
                    )
                ),
                noHopSpy
            )
            .ForecastActualCompositionAsync(
                new BrewSessionActualForecastQuery(sessionId, BoilGravitySg: 1.050m)
            );
        Assert.True(noHopRes.IsSuccess);
        var noHop = noHopRes.Value!;
        Assert.Equal(expectedEbc, noHop.PredictedColorEbc);
        Assert.Null(noHop.PredictedIbu);
        Assert.False(noHop.IsBitternessIncomplete);
        Assert.Contains(DiagnosticCodes.FormulaRangeExceeded, noHop.Diagnostics);
        Assert.Contains($"MissingFermentableMass:{missingDensitySyrup.UsageId}", noHop.Diagnostics);
        Assert.Single(noHop.ExcludedUsageIds, id => id == missingDensitySyrup.UsageId);
        Assert.Null(noHop.PredictedFgSg);
        Assert.Null(noHop.PredictedFgBrix);
        Assert.Null(noHop.PredictedAbvPercent);
        Assert.NotNull(noHopSpy.LastSummaryRequest);
        Assert.Equal(3750m, noHopSpy.LastSummaryRequest.TargetVolumeMl);
        Assert.NotNull(noHopSpy.LastColorRequest);
        Assert.Equal(3750m, noHopSpy.LastColorRequest.BatchVolumeMl);
        Assert.Equal(0, noHopSpy.BitternessCallCount);
        Assert.Null(noHopSpy.LastBitternessRequest);

        // 2. All relevant hops excluded when modeled partial OG fails: preserve EBC, keep IBU null, flag incomplete, never call bitterness.
        var excludedHotHop = CreateHopUsage() with
        {
            PlannedDurationSeconds = null,
            PlannedRelativeOffsetSeconds = null,
            PlannedTotalBoilDurationSeconds = null,
        };
        var excludedHopSpy = new BrewSessionForecastCalculatorSpy();
        var excludedHopRes = await CreateSut(
                ownerId,
                new SpyAnalysisReadRepo(
                    CreateSource(
                        [malt, missingDensitySyrup, excludedHotHop],
                        yeastAttenuation: 76m,
                        targetVolumeMl: 3750m,
                        targetVolumeBasis: "IntoFermenter"
                    )
                ),
                excludedHopSpy
            )
            .ForecastActualCompositionAsync(
                new BrewSessionActualForecastQuery(sessionId, BoilGravitySg: 1.050m)
            );
        Assert.True(excludedHopRes.IsSuccess);
        var excludedHop = excludedHopRes.Value!;
        Assert.Equal(expectedEbc, excludedHop.PredictedColorEbc);
        Assert.Null(excludedHop.PredictedIbu);
        Assert.True(excludedHop.IsBitternessIncomplete);
        Assert.Contains(DiagnosticCodes.FormulaRangeExceeded, excludedHop.Diagnostics);
        Assert.Contains(
            $"MissingFermentableMass:{missingDensitySyrup.UsageId}",
            excludedHop.Diagnostics
        );
        Assert.Contains(missingDensitySyrup.UsageId, excludedHop.ExcludedUsageIds);
        Assert.Contains(excludedHotHop.UsageId, excludedHop.ExcludedUsageIds);
        Assert.Null(excludedHop.PredictedFgSg);
        Assert.Null(excludedHop.PredictedFgBrix);
        Assert.Null(excludedHop.PredictedAbvPercent);
        Assert.NotNull(excludedHopSpy.LastColorRequest);
        Assert.Equal(3750m, excludedHopSpy.LastColorRequest.BatchVolumeMl);
        Assert.Equal(0, excludedHopSpy.BitternessCallCount);
        Assert.Null(excludedHopSpy.LastBitternessRequest);
    }

    [Fact]
    public async Task Forecast_explicit_query_attenuation_vs_none_keeps_ibu_independent_while_toggling_fg_abv()
    {
        var malt = CreateMaltUsage(4500m);
        var hop = CreateHopUsage();
        var repo = new SpyAnalysisReadRepo(CreateSource([malt, hop], yeastAttenuation: null));
        var sut = CreateSut(ownerId, repo, new BrewRecipeAndBatchCalculator());

        var withAtten = (
            await sut.ForecastActualCompositionAsync(
                new BrewSessionActualForecastQuery(
                    sessionId,
                    PreBoilVolumeMl: 25000m,
                    YeastApparentAttenuationPercent: 76m
                )
            )
        ).Value!;
        var withoutAtten = (
            await sut.ForecastActualCompositionAsync(
                new BrewSessionActualForecastQuery(sessionId, PreBoilVolumeMl: 25000m)
            )
        ).Value!;

        Assert.False(withAtten.IsBitternessIncomplete);
        Assert.False(withoutAtten.IsBitternessIncomplete);
        Assert.True(withAtten.PredictedIbu is > 0m);
        Assert.Equal(withAtten.PredictedIbu, withoutAtten.PredictedIbu);

        Assert.True(withAtten.PredictedFgSg is > 0m);
        Assert.True(withAtten.PredictedFgBrix is > 0m);
        Assert.True(withAtten.PredictedAbvPercent is > 0m);
        Assert.DoesNotContain("MissingYeastAttenuation", withAtten.Diagnostics);
        Assert.Contains(
            withAtten.Assumptions,
            a => a.Key == "YeastApparentAttenuationPercent" && a.Source == "ExplicitInput"
        );

        Assert.Null(withoutAtten.PredictedFgSg);
        Assert.Null(withoutAtten.PredictedFgBrix);
        Assert.Null(withoutAtten.PredictedAbvPercent);
        Assert.Contains("MissingYeastAttenuation", withoutAtten.Diagnostics);
        Assert.DoesNotContain(
            withoutAtten.Assumptions,
            a => a.Key == "YeastApparentAttenuationPercent"
        );
    }

    [Fact]
    public async Task Hops_only_forecast_calculates_independent_bitterness_for_sg_brix_and_rager()
    {
        var hop = CreateHopUsage();
        var independentCalc = new BrewRecipeAndBatchCalculator();
        var expectedHopInput = new HopAdditionInput(
            hop.UsageId.ToString("D"),
            hop.OriginalName,
            MassG: 30m,
            AlphaAcidPercent: 6.5m,
            BoilTime: TimeSpan.FromMinutes(60),
            HopForm: HopForm.Pellet
        );

        var expectedSgTinseth = independentCalc
            .CalculateBitterness(
                new BitternessRequest(
                    BatchVolumeMl: 20000m,
                    HopAdditions: [expectedHopInput],
                    BoilGravitySg: 1.050m,
                    IbuMethod: IbuMethod.Tinseth
                )
            )
            .Data!.TotalIbu.Value;
        var expectedBrixTinseth = independentCalc
            .CalculateBitterness(
                new BitternessRequest(
                    BatchVolumeMl: 20000m,
                    HopAdditions: [expectedHopInput],
                    BoilGravityBrix: 12.4m,
                    IbuMethod: IbuMethod.Tinseth
                )
            )
            .Data!.TotalIbu.Value;
        var expectedSgRager = independentCalc
            .CalculateBitterness(
                new BitternessRequest(
                    BatchVolumeMl: 20000m,
                    HopAdditions: [expectedHopInput],
                    BoilGravitySg: 1.050m,
                    IbuMethod: IbuMethod.Rager
                )
            )
            .Data!.TotalIbu.Value;

        var cases = new (
            BrewSessionActualForecastQuery Query,
            decimal ExpectedIbu,
            string ExpectedMethod
        )[]
        {
            (
                new BrewSessionActualForecastQuery(sessionId, BoilGravitySg: 1.050m),
                expectedSgTinseth!.Value,
                "Tinseth"
            ),
            (
                new BrewSessionActualForecastQuery(sessionId, BoilGravityBrix: 12.4m),
                expectedBrixTinseth!.Value,
                "Tinseth"
            ),
            (
                new BrewSessionActualForecastQuery(
                    sessionId,
                    BoilGravitySg: 1.050m,
                    IbuMethod: "Rager"
                ),
                expectedSgRager!.Value,
                "Rager"
            ),
        };

        foreach (var (query, expectedIbu, expectedMethod) in cases)
        {
            var spy = new BrewSessionForecastCalculatorSpy();
            var sut = CreateSut(
                ownerId,
                new SpyAnalysisReadRepo(CreateSource([hop], yeastAttenuation: 76m)),
                spy
            );

            var res = await sut.ForecastActualCompositionAsync(query);
            Assert.True(res.IsSuccess);
            var forecast = res.Value!;

            Assert.True(expectedIbu > 0m);
            Assert.Equal(expectedIbu, forecast.PredictedIbu);
            Assert.Equal(expectedMethod, forecast.IbuMethod);
            Assert.False(forecast.IsBitternessIncomplete);
            Assert.Empty(forecast.ExcludedUsageIds);
            Assert.DoesNotContain(DiagnosticCodes.EmptyCollection, forecast.Diagnostics);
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
            Assert.Contains(
                forecast.Assumptions,
                a => a.Key == $"HopTiming:{hop.UsageId}" && a.Value == "Boil 3600 s"
            );
            Assert.Equal(0, spy.SummaryCallCount);
            Assert.Equal(1, spy.BitternessCallCount);
            Assert.Equal(20000m, spy.LastBitternessRequest!.BatchVolumeMl);
        }
    }

    [Fact]
    public async Task Hops_only_forecast_preserves_selected_gravity_and_explicit_override_precedence()
    {
        var hop = CreateHopUsage();
        var measId = Guid.Parse("55555555-5555-5555-5555-555555555571");
        var mRevId = Guid.Parse("66666666-6666-6666-6666-666666666671");
        var selectedGravity = new BrewSessionForecastMeasurement(
            measId,
            mRevId,
            new BrewMeasurementCorrectionInput(
                mRevId,
                "Density",
                RawValue: 1.040m,
                RawUnit: "SG",
                Method: "Hydrometer",
                Stage: "PreBoil",
                FermentationContext: "BeforeAlcohol",
                TemperatureC: 60m,
                InstrumentOffset: 0m,
                InstrumentOffsetUnit: "SG",
                CalibrationTemperatureC: 20m,
                WortCorrectionFactor: null
            )
        );
        var corrService = new BrewMeasurementCorrectionService(
            new MeasurementCorrectionCalculator(),
            new UnitConversionCalculator()
        );
        var correctedSg = corrService
            .ComputeCorrection(selectedGravity.Input)
            .CorrectedValue!.Value;
        Assert.True(correctedSg > 1.040m);

        var independentCalc = new BrewRecipeAndBatchCalculator();
        var expectedHop = new HopAdditionInput(
            hop.UsageId.ToString("D"),
            hop.OriginalName,
            30m,
            6.5m,
            TimeSpan.FromMinutes(60),
            HopForm.Pellet
        );
        var expectedSelectedIbu = independentCalc
            .CalculateBitterness(
                new BitternessRequest(20000m, [expectedHop], BoilGravitySg: correctedSg)
            )
            .Data!.TotalIbu.Value;
        var expectedExplicitIbu = independentCalc
            .CalculateBitterness(
                new BitternessRequest(20000m, [expectedHop], BoilGravitySg: 1.060m)
            )
            .Data!.TotalIbu.Value;

        var source = CreateSource([hop], yeastAttenuation: 76m) with
        {
            SelectedPreBoilGravity = selectedGravity,
        };

        var selectedSpy = new BrewSessionForecastCalculatorSpy();
        var selectedRes = await CreateSut(
                ownerId,
                new SpyAnalysisReadRepo(source),
                selectedSpy,
                corrService
            )
            .ForecastActualCompositionAsync(new BrewSessionActualForecastQuery(sessionId));
        Assert.True(selectedRes.IsSuccess);
        Assert.Equal(expectedSelectedIbu, selectedRes.Value!.PredictedIbu);
        Assert.False(selectedRes.Value.IsBitternessIncomplete);
        Assert.DoesNotContain(DiagnosticCodes.EmptyCollection, selectedRes.Value.Diagnostics);
        Assert.Contains(
            selectedRes.Value.Assumptions,
            a => a.Key == "BoilGravitySg" && a.Source == "SelectedMeasurement"
        );
        Assert.Equal(0, selectedSpy.SummaryCallCount);
        Assert.Equal(1, selectedSpy.BitternessCallCount);
        Assert.Equal(correctedSg, selectedSpy.LastBitternessRequest!.BoilGravitySg);

        var explicitSpy = new BrewSessionForecastCalculatorSpy();
        var explicitRes = await CreateSut(
                ownerId,
                new SpyAnalysisReadRepo(source),
                explicitSpy,
                corrService
            )
            .ForecastActualCompositionAsync(
                new BrewSessionActualForecastQuery(sessionId, BoilGravitySg: 1.060m)
            );
        Assert.True(explicitRes.IsSuccess);
        Assert.Equal(expectedExplicitIbu, explicitRes.Value!.PredictedIbu);
        Assert.False(explicitRes.Value.IsBitternessIncomplete);
        Assert.DoesNotContain(DiagnosticCodes.EmptyCollection, explicitRes.Value.Diagnostics);
        Assert.Contains(
            explicitRes.Value.Assumptions,
            a => a.Key == "BoilGravitySg" && a.Source == "ExplicitInput"
        );
        Assert.Equal(0, explicitSpy.SummaryCallCount);
        Assert.Equal(1, explicitSpy.BitternessCallCount);
        Assert.Equal(1.060m, explicitSpy.LastBitternessRequest!.BoilGravitySg);
    }

    [Fact]
    public async Task Hops_only_forecast_without_gravity_or_with_only_pre_boil_volume_reports_missing_boil_gravity()
    {
        var hop = CreateHopUsage();
        var queries = new[]
        {
            new BrewSessionActualForecastQuery(sessionId),
            new BrewSessionActualForecastQuery(sessionId, PreBoilVolumeMl: 25000m),
        };

        foreach (var query in queries)
        {
            var spy = new BrewSessionForecastCalculatorSpy();
            var res = await CreateSut(
                    ownerId,
                    new SpyAnalysisReadRepo(CreateSource([hop], yeastAttenuation: 76m)),
                    spy
                )
                .ForecastActualCompositionAsync(query);

            Assert.True(res.IsSuccess);
            var forecast = res.Value!;
            Assert.Null(forecast.PredictedIbu);
            Assert.True(forecast.IsBitternessIncomplete);
            Assert.Contains(DiagnosticCodes.MissingBoilGravity, forecast.Diagnostics);
            Assert.DoesNotContain(DiagnosticCodes.EmptyCollection, forecast.Diagnostics);
            Assert.DoesNotContain(forecast.Assumptions, a => a.Key == "DerivedBoilGravitySg");
            Assert.Equal(0, spy.SummaryCallCount);
            Assert.Equal(1, spy.BitternessCallCount);
        }
    }

    [Fact]
    public async Task Hops_only_forecast_with_missing_alpha_acid_alongside_good_hop_withholds_partial_ibu()
    {
        var goodHop = CreateHopUsage();
        var missingAaHop = CreateHopUsage() with { AlphaAcidPercent = null };

        var spy = new BrewSessionForecastCalculatorSpy();
        var res = await CreateSut(
                ownerId,
                new SpyAnalysisReadRepo(
                    CreateSource([goodHop, missingAaHop], yeastAttenuation: 76m)
                ),
                spy
            )
            .ForecastActualCompositionAsync(
                new BrewSessionActualForecastQuery(sessionId, BoilGravitySg: 1.050m)
            );

        Assert.True(res.IsSuccess);
        var forecast = res.Value!;
        Assert.Null(forecast.PredictedIbu);
        Assert.True(forecast.IsBitternessIncomplete);
        Assert.Equal([missingAaHop.UsageId], forecast.ExcludedUsageIds);
        Assert.Contains($"UnknownHopAlphaAcid:{missingAaHop.UsageId}", forecast.Diagnostics);
        Assert.DoesNotContain(DiagnosticCodes.EmptyCollection, forecast.Diagnostics);
        Assert.Equal(0, spy.SummaryCallCount);
        Assert.Equal(1, spy.BitternessCallCount);
    }

    [Fact]
    public async Task Forecast_with_unknown_or_unrecognized_ingredient_kind_marks_bitterness_incomplete_and_preserves_independent_metrics()
    {
        var realCalc = new BrewRecipeAndBatchCalculator();
        var boilHop = CreateHopUsage() with { Amount = 30m, AlphaAcidPercent = 6.5m };
        var malt = CreateMaltUsage(4500m);

        BrewSessionForecastUsageInput CreateUsageWithKind(
            string? kind,
            string? stage,
            string name = "Cascade",
            Guid? currentCanonicalId = null,
            string? currentCanonicalKind = null
        ) =>
            new(
                Guid.NewGuid(),
                Guid.NewGuid(),
                null,
                name,
                null,
                25m,
                "g",
                kind,
                null,
                6.5m,
                null,
                null,
                null,
                null,
                null,
                null,
                null,
                null,
                stage,
                3600,
                null,
                null,
                3600,
                CurrentCanonicalIngredientId: currentCanonicalId,
                CurrentCanonicalIngredientKind: currentCanonicalKind
            );

        // 1. Valid boil hop A + unknown/unrecognized B at Boil, Whirlpool, or unknown (null) stage:
        //    must NOT present partial IBU as complete; exclude ONLY B; do not infer Hop by name.
        foreach (
            var unknownB in new[]
            {
                CreateUsageWithKind(null, "Boil", name: "Cascade"),
                CreateUsageWithKind(null, "Whirlpool", name: "Citra"),
                CreateUsageWithKind("UnrecognizedSpice", "Boil", name: "Mystery"),
                CreateUsageWithKind(null, null, name: "UnknownStageItem"),
            }
        )
        {
            var res = await CreateSut(
                    ownerId,
                    new SpyAnalysisReadRepo(
                        CreateSource([boilHop, unknownB], yeastAttenuation: 76m) with
                        {
                            TargetVolumeMl = 20000m,
                        }
                    ),
                    realCalc
                )
                .ForecastActualCompositionAsync(
                    new BrewSessionActualForecastQuery(sessionId, BoilGravitySg: 1.050m)
                );

            Assert.True(res.IsSuccess);
            var f = res.Value!;
            Assert.Null(f.PredictedIbu);
            Assert.True(f.IsBitternessIncomplete);
            Assert.Equal(1, f.HopUsageCount);
            Assert.Equal([unknownB.UsageId], f.ExcludedUsageIds);
            Assert.Contains(
                f.Diagnostics,
                d => d.Contains(unknownB.UsageId.ToString("D"), StringComparison.Ordinal)
            );
        }

        // 2. Unknown-kind B alone: null IBU, incomplete, 0 hops, excludes B.
        var unknownAlone = CreateUsageWithKind(null, "Boil", name: "Cascade");
        var aloneRes = await CreateSut(
                ownerId,
                new SpyAnalysisReadRepo(
                    CreateSource([unknownAlone], yeastAttenuation: 76m) with
                    {
                        TargetVolumeMl = 20000m,
                    }
                ),
                realCalc
            )
            .ForecastActualCompositionAsync(
                new BrewSessionActualForecastQuery(sessionId, BoilGravitySg: 1.050m)
            );
        Assert.True(aloneRes.IsSuccess);
        Assert.Null(aloneRes.Value!.PredictedIbu);
        Assert.True(aloneRes.Value.IsBitternessIncomplete);
        Assert.Equal(0, aloneRes.Value.HopUsageCount);
        Assert.Equal([unknownAlone.UsageId], aloneRes.Value.ExcludedUsageIds);
        Assert.Contains(
            aloneRes.Value.Diagnostics,
            d => d.Contains(unknownAlone.UsageId.ToString("D"), StringComparison.Ordinal)
        );

        // 3. Summary path: valid malt + valid boil hop + unknown B preserves independent metrics (OG, FG, ABV, Color, Volume)
        //    while withholding IBU and excluding ONLY B.
        var baselineMaltRes = await CreateSut(
                ownerId,
                new SpyAnalysisReadRepo(
                    CreateSource([malt, boilHop], yeastAttenuation: 76m) with
                    {
                        TargetVolumeMl = 20000m,
                    }
                ),
                realCalc
            )
            .ForecastActualCompositionAsync(
                new BrewSessionActualForecastQuery(sessionId, BoilGravitySg: 1.050m)
            );
        var unknownWithMalt = CreateUsageWithKind(null, "Boil", name: "Cascade");
        var summaryRes = await CreateSut(
                ownerId,
                new SpyAnalysisReadRepo(
                    CreateSource([malt, boilHop, unknownWithMalt], yeastAttenuation: 76m) with
                    {
                        TargetVolumeMl = 20000m,
                    }
                ),
                realCalc
            )
            .ForecastActualCompositionAsync(
                new BrewSessionActualForecastQuery(sessionId, BoilGravitySg: 1.050m)
            );
        Assert.True(baselineMaltRes.IsSuccess && summaryRes.IsSuccess);
        Assert.True(baselineMaltRes.Value!.PredictedIbu is > 0m);
        Assert.Equal(
            baselineMaltRes.Value.PredictedIntoFermenterMl,
            summaryRes.Value!.PredictedIntoFermenterMl
        );
        Assert.Equal(
            baselineMaltRes.Value.OgAtOriginalVolumeSg,
            summaryRes.Value.OgAtOriginalVolumeSg
        );
        Assert.Equal(baselineMaltRes.Value.PredictedFgSg, summaryRes.Value.PredictedFgSg);
        Assert.Equal(
            baselineMaltRes.Value.PredictedAbvPercent,
            summaryRes.Value.PredictedAbvPercent
        );
        Assert.Equal(baselineMaltRes.Value.PredictedColorEbc, summaryRes.Value.PredictedColorEbc);
        Assert.Null(summaryRes.Value.PredictedIbu);
        Assert.True(summaryRes.Value.IsBitternessIncomplete);
        Assert.Equal([unknownWithMalt.UsageId], summaryRes.Value.ExcludedUsageIds);

        // 4. Known non-hops (Yeast, WaterAddition, Adjunct, FiningOrProcessingAid, Other, and #68.1 recovered Malt/Adjunct)
        //    and explicit cold-side (Fermentation/Packaging) do NOT cause incomplete IBU.
        var recoveredCanonicalId = Guid.NewGuid();
        var knownNonHopsAndColdSide = new[]
        {
            CreateUsageWithKind("Yeast", "Fermentation", "US-05"),
            CreateUsageWithKind("WaterAddition", "Mash", "Gypsum"),
            CreateUsageWithKind("Adjunct", "Boil", "Irish Moss"),
            CreateUsageWithKind("FiningOrProcessingAid", "Boil", "Whirlfloc"),
            CreateUsageWithKind("Other", "Boil", "Coriander"),
            CreateUsageWithKind(
                null,
                "Boil",
                "Recovered Neutral Adjunct",
                currentCanonicalId: recoveredCanonicalId,
                currentCanonicalKind: "Adjunct"
            ),
            CreateUsageWithKind(null, "Fermentation", "Cold-Side Unknown"),
            CreateUsageWithKind("Unrecognized", "Packaging", "Packaging Unknown"),
        };
        var okRes = await CreateSut(
                ownerId,
                new SpyAnalysisReadRepo(
                    CreateSource([boilHop, .. knownNonHopsAndColdSide], yeastAttenuation: 76m) with
                    {
                        TargetVolumeMl = 20000m,
                    }
                ),
                realCalc
            )
            .ForecastActualCompositionAsync(
                new BrewSessionActualForecastQuery(sessionId, BoilGravitySg: 1.050m)
            );
        Assert.True(okRes.IsSuccess);
        Assert.True(okRes.Value!.PredictedIbu is > 0m);
        Assert.False(okRes.Value.IsBitternessIncomplete);
        Assert.Empty(okRes.Value.ExcludedUsageIds);
    }

    [Fact]
    public async Task Forecast_hops_only_without_gravity_with_flameout_and_boil_excludes_only_boil_hop_and_keeps_flameout_warning()
    {
        var realCalc = new BrewRecipeAndBatchCalculator();
        var flameoutA = CreateHopUsage() with
        {
            OriginalName = "Citra Flameout",
            Amount = 50m,
            AlphaAcidPercent = 13m,
            PlannedDurationSeconds = 0,
        };
        var boilB = CreateHopUsage() with
        {
            OriginalName = "Magnum Boil",
            Amount = 30m,
            AlphaAcidPercent = 12m,
            PlannedDurationSeconds = 3600,
        };

        var res = await CreateSut(
                ownerId,
                new SpyAnalysisReadRepo(
                    CreateSource([flameoutA, boilB], yeastAttenuation: 76m) with
                    {
                        TargetVolumeMl = 20000m,
                    }
                ),
                realCalc
            )
            .ForecastActualCompositionAsync(new BrewSessionActualForecastQuery(sessionId));

        Assert.True(res.IsSuccess);
        var forecast = res.Value!;
        Assert.Null(forecast.PredictedIbu);
        Assert.True(forecast.IsBitternessIncomplete);
        Assert.Equal([boilB.UsageId], forecast.ExcludedUsageIds);
        Assert.Contains(DiagnosticCodes.FlameoutHopNotModeledWarning, forecast.Diagnostics);
        Assert.Contains(DiagnosticCodes.MissingBoilGravity, forecast.Diagnostics);
    }

    [Fact]
    public async Task Explicit_gravity_assumptions_preserve_full_decimal_precision_and_compact_zeros_invariantly()
    {
        var previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("ru-RU");

            var malt = CreateMaltUsage(4500m);
            var hop = CreateHopUsage();
            var source = CreateSource([malt, hop], yeastAttenuation: 76m);

            var sgCases = new (decimal InputSg, string ExpectedValue)[]
            {
                (1.0500001m, "1.0500001 SG"),
                (1.0500004m, "1.0500004 SG"),
                (1.0500m, "1.05 SG"),
            };

            string? firstSgText = null;
            string? secondSgText = null;
            foreach (var (inputSg, expectedValue) in sgCases)
            {
                var spy = new BrewSessionForecastCalculatorSpy();
                var res = await CreateSut(ownerId, new SpyAnalysisReadRepo(source), spy)
                    .ForecastActualCompositionAsync(
                        new BrewSessionActualForecastQuery(
                            sessionId,
                            BoilGravitySg: inputSg,
                            PreBoilVolumeMl: 25000m
                        )
                    );

                Assert.True(res.IsSuccess);
                Assert.Equal(1, spy.SummaryCallCount);
                Assert.Equal(0, spy.BitternessCallCount);
                Assert.Equal(inputSg, spy.LastSummaryRequest!.BoilGravitySg);
                Assert.Null(spy.LastSummaryRequest.BoilGravityBrix);

                var sgAssumption = Assert.Single(
                    res.Value!.Assumptions,
                    a => a.Key == "BoilGravitySg"
                );
                Assert.Equal(expectedValue, sgAssumption.Value);
                Assert.Equal("ExplicitInput", sgAssumption.Source);
                Assert.Equal(
                    "Explicit boil gravity takes precedence over PreBoilVolumeMl derivation",
                    sgAssumption.Notes
                );
                Assert.DoesNotContain(",", sgAssumption.Value, StringComparison.Ordinal);

                if (inputSg == 1.0500001m)
                {
                    firstSgText = sgAssumption.Value;
                }
                else if (inputSg == 1.0500004m)
                {
                    secondSgText = sgAssumption.Value;
                }
            }

            Assert.NotEqual(firstSgText, secondSgText);

            var brixCases = new (decimal InputBrix, string ExpectedValue)[]
            {
                (12.3456789m, "12.3456789 °Brix"),
                (12.5000m, "12.5 °Brix"),
            };

            foreach (var (inputBrix, expectedValue) in brixCases)
            {
                var spy = new BrewSessionForecastCalculatorSpy();
                var res = await CreateSut(ownerId, new SpyAnalysisReadRepo(source), spy)
                    .ForecastActualCompositionAsync(
                        new BrewSessionActualForecastQuery(
                            sessionId,
                            BoilGravityBrix: inputBrix,
                            PreBoilVolumeMl: 25000m
                        )
                    );

                Assert.True(res.IsSuccess);
                Assert.Equal(1, spy.SummaryCallCount);
                Assert.Equal(0, spy.BitternessCallCount);
                Assert.Equal(inputBrix, spy.LastSummaryRequest!.BoilGravityBrix);
                Assert.Null(spy.LastSummaryRequest.BoilGravitySg);

                var brixAssumption = Assert.Single(
                    res.Value!.Assumptions,
                    a => a.Key == "BoilGravityBrix"
                );
                Assert.Equal(expectedValue, brixAssumption.Value);
                Assert.Equal("ExplicitInput", brixAssumption.Source);
                Assert.Equal(
                    "Explicit boil gravity takes precedence over PreBoilVolumeMl derivation",
                    brixAssumption.Notes
                );
                Assert.DoesNotContain(",", brixAssumption.Value, StringComparison.Ordinal);
            }
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    [Fact]
    public async Task Excluded_usage_ids_preserve_first_seen_order_across_local_and_calculator_exclusions_without_plan_ids()
    {
        var validMalt = CreateMaltUsage(4000m) with
        {
            UsageId = Guid.Parse("f0000000-0000-0000-0000-000000000001"),
            PlanIngredientId = Guid.Parse("a0000000-0000-0000-0000-000000000001"),
        };
        var skippedMassMalt = CreateMaltUsage(500m) with
        {
            UsageId = Guid.Parse("d0000000-0000-0000-0000-000000000002"),
            PlanIngredientId = Guid.Parse("a0000000-0000-0000-0000-000000000002"),
            Unit = "ml",
            DensityGPerMl = null,
        };
        var validBoilHop = CreateHopUsage() with
        {
            UsageId = Guid.Parse("c0000000-0000-0000-0000-000000000003"),
            PlanIngredientId = Guid.Parse("a0000000-0000-0000-0000-000000000003"),
        };
        var missingTimingHop = CreateHopUsage() with
        {
            UsageId = Guid.Parse("e0000000-0000-0000-0000-000000000004"),
            PlanIngredientId = Guid.Parse("a0000000-0000-0000-0000-000000000004"),
            PlannedDurationSeconds = null,
            PlannedRelativeOffsetSeconds = null,
            PlannedTotalBoilDurationSeconds = null,
        };
        var missingWpTempHop = CreateHopUsage() with
        {
            UsageId = Guid.Parse("b0000000-0000-0000-0000-000000000005"),
            PlanIngredientId = Guid.Parse("a0000000-0000-0000-0000-000000000005"),
            PlanStage = "Whirlpool",
            PlannedDurationSeconds = 900,
            PlannedRelativeOffsetSeconds = null,
            PlannedWhirlpoolTemperatureC = null,
        };
        var missingAaHop = CreateHopUsage() with
        {
            UsageId = Guid.Parse("90000000-0000-0000-0000-000000000006"),
            PlanIngredientId = Guid.Parse("a0000000-0000-0000-0000-000000000006"),
            AlphaAcidPercent = null,
        };
        var missingMassHop = CreateHopUsage() with
        {
            UsageId = Guid.Parse("70000000-0000-0000-0000-000000000007"),
            PlanIngredientId = Guid.Parse("a0000000-0000-0000-0000-000000000007"),
            Unit = "ml",
            DensityGPerMl = null,
        };
        var missingExtractMalt = CreateMaltUsage(500m) with
        {
            UsageId = Guid.Parse("80000000-0000-0000-0000-000000000008"),
            PlanIngredientId = Guid.Parse("a0000000-0000-0000-0000-000000000008"),
            ExtractPercent = null,
            ReferenceExtractPercent = null,
        };

        var usages = new[]
        {
            validMalt,
            skippedMassMalt,
            validBoilHop,
            missingTimingHop,
            missingWpTempHop,
            missingAaHop,
            missingMassHop,
            missingExtractMalt,
        };
        var source = CreateSource(usages, yeastAttenuation: 76m);
        var spy = new BrewSessionForecastCalculatorSpy();
        var res = await CreateSut(ownerId, new SpyAnalysisReadRepo(source), spy)
            .ForecastActualCompositionAsync(
                new BrewSessionActualForecastQuery(sessionId, BoilGravitySg: 1.050m)
            );

        Assert.True(res.IsSuccess);
        var forecast = res.Value!;

        // Local loop exclusions in input order, then batch exclusions, then summary bitterness
        // exclusions; missingWpTempHop is also returned by summary bitterness and must stay once
        // at its first-seen local position.
        var expectedExcluded = new[]
        {
            skippedMassMalt.UsageId,
            missingTimingHop.UsageId,
            missingWpTempHop.UsageId,
            missingMassHop.UsageId,
            missingExtractMalt.UsageId,
            missingAaHop.UsageId,
        };

        Assert.Equal(expectedExcluded, forecast.ExcludedUsageIds);
        Assert.DoesNotContain(validMalt.UsageId, forecast.ExcludedUsageIds);
        Assert.DoesNotContain(validBoilHop.UsageId, forecast.ExcludedUsageIds);
        foreach (var usage in usages)
        {
            Assert.DoesNotContain(usage.PlanIngredientId!.Value, forecast.ExcludedUsageIds);
        }

        Assert.True(forecast.IsBitternessIncomplete);
        Assert.Null(forecast.PredictedIbu);
        Assert.Contains($"MissingHopTiming:{missingTimingHop.UsageId}", forecast.Diagnostics);
        Assert.Contains(DiagnosticCodes.MissingWhirlpoolTemperature, forecast.Diagnostics);
        Assert.Contains($"MissingHopMass:{missingMassHop.UsageId}", forecast.Diagnostics);
        Assert.Contains($"UnknownHopAlphaAcid:{missingAaHop.UsageId}", forecast.Diagnostics);
        Assert.Equal(1, spy.SummaryCallCount);
        Assert.Equal(0, spy.BitternessCallCount);
        Assert.Single(
            spy.LastSummaryRequest!.Fermentables,
            f => f.Id == validMalt.UsageId.ToString("D")
        );
        Assert.Single(
            spy.LastSummaryRequest.HopAdditions,
            h => h.Id == validBoilHop.UsageId.ToString("D")
        );
    }

    [Fact]
    public async Task Excluded_usage_ids_for_10k_distinct_missing_mass_usages_preserve_exact_order()
    {
        const int count = 10_000;
        var usages = new BrewSessionForecastUsageInput[count];
        var expectedIds = new Guid[count];
        var rng = new Random(42);
        var guidBytes = new byte[16];

        for (var i = 0; i < count; i++)
        {
            rng.NextBytes(guidBytes);
            var usageId = new Guid(guidBytes);
            expectedIds[i] = usageId;
            usages[i] = CreateMaltUsage(500m) with
            {
                UsageId = usageId,
                PlanIngredientId = Guid.NewGuid(),
                Unit = "ml",
                DensityGPerMl = null,
            };
        }

        var spy = new BrewSessionForecastCalculatorSpy();
        var res = await CreateSut(
                ownerId,
                new SpyAnalysisReadRepo(CreateSource(usages, yeastAttenuation: 76m)),
                spy
            )
            .ForecastActualCompositionAsync(new BrewSessionActualForecastQuery(sessionId));

        Assert.True(res.IsSuccess);
        var forecast = res.Value!;
        Assert.Equal(count, forecast.ExcludedUsageIds.Count);
        Assert.Equal(expectedIds, forecast.ExcludedUsageIds);
        Assert.Equal(0, forecast.FermentableUsageCount);
        Assert.Equal(0, forecast.HopUsageCount);
        Assert.Equal(0, spy.SummaryCallCount);
        Assert.Equal(0, spy.BitternessCallCount);
    }

    [Fact]
    public async Task Selected_gravity_notes_preserve_full_raw_decimal_precision_without_trailing_zeros_invariantly()
    {
        var previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("ru-RU");

            var malt = CreateMaltUsage(4500m);
            var hop = CreateHopUsage();
            var measId = Guid.Parse("77777777-7777-7777-7777-777777777701");
            var mRevId = Guid.Parse("88888888-8888-8888-8888-888888888801");
            var corrService = new BrewMeasurementCorrectionService(
                new MeasurementCorrectionCalculator(),
                new UnitConversionCalculator()
            );

            var cases = new (decimal RawSg, string ExpectedRawFragment)[]
            {
                (1.0450004m, "Raw=1.0450004 SG (Hydrometer)"),
                (1.0450000m, "Raw=1.045 SG (Hydrometer)"),
            };

            var notes = new List<string>(2);
            foreach (var (rawSg, expectedRawFragment) in cases)
            {
                var selected = new BrewSessionForecastMeasurement(
                    measId,
                    mRevId,
                    new BrewMeasurementCorrectionInput(
                        mRevId,
                        "Density",
                        RawValue: rawSg,
                        RawUnit: "SG",
                        Method: "Hydrometer",
                        Stage: "PreBoil",
                        FermentationContext: "BeforeAlcohol",
                        TemperatureC: 60m,
                        InstrumentOffset: 0m,
                        InstrumentOffsetUnit: "SG",
                        CalibrationTemperatureC: 20m,
                        WortCorrectionFactor: null
                    )
                );
                var expectedOutcome = corrService.ComputeCorrection(selected.Input);
                Assert.Equal("Calculated", expectedOutcome.State);
                Assert.NotNull(expectedOutcome.CorrectedValue);

                var source = CreateSource([malt, hop], yeastAttenuation: 76m) with
                {
                    SelectedPreBoilGravity = selected,
                };
                var spy = new BrewSessionForecastCalculatorSpy();
                var res = await CreateSut(
                        ownerId,
                        new SpyAnalysisReadRepo(source),
                        spy,
                        corrService
                    )
                    .ForecastActualCompositionAsync(new BrewSessionActualForecastQuery(sessionId));

                Assert.True(res.IsSuccess);
                Assert.Equal(1, spy.SummaryCallCount);
                Assert.Equal(0, spy.BitternessCallCount);
                Assert.Equal(expectedOutcome.CorrectedValue, spy.LastSummaryRequest!.BoilGravitySg);

                var gravAssumption = Assert.Single(
                    res.Value!.Assumptions,
                    a => a.Key == "BoilGravitySg"
                );
                Assert.Equal("SelectedMeasurement", gravAssumption.Source);
                var expectedNotes =
                    $"MeasurementId={measId:D}; RevisionId={mRevId:D}; Formula={expectedOutcome.FormulaKey}@{expectedOutcome.FormulaVersion}; {expectedRawFragment}";
                Assert.Equal(expectedNotes, gravAssumption.Notes);
                Assert.DoesNotContain(",", gravAssumption.Notes!, StringComparison.Ordinal);
                notes.Add(gravAssumption.Notes!);
            }

            Assert.NotEqual(notes[0], notes[1]);
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    [Fact]
    public async Task Selected_preboil_volume_with_skipped_fermentable_mass_withholds_derived_bitterness_until_selected_gravity_present()
    {
        var malt = CreateMaltUsage(4500m);
        var hop = CreateHopUsage();
        var skippedAdjunct = new BrewSessionForecastUsageInput(
            Guid.NewGuid(),
            Guid.NewGuid(),
            Guid.NewGuid(),
            "Liquid Malt Extract",
            Guid.NewGuid(),
            Amount: 1000m,
            Unit: "ml",
            IngredientKind: "Adjunct",
            Form: "Syrup",
            AlphaAcidPercent: null,
            ColorEbc: 8m,
            ExtractPercent: 80m,
            ExtractBasis: "AsIs",
            MoisturePercent: null,
            DensityGPerMl: null,
            ReferenceExtractPercent: null,
            ReferenceExtractBasis: null,
            ReferenceColorEbc: null,
            PlanStage: "Boil",
            PlannedDurationSeconds: 900,
            PlannedRelativeOffsetSeconds: null,
            PlannedWhirlpoolTemperatureC: null,
            PlannedTotalBoilDurationSeconds: 3600
        );

        var volMeasId = Guid.Parse("77777777-7777-7777-7777-777777777711");
        var volRevId = Guid.Parse("88888888-8888-8888-8888-888888888811");
        var selectedVolume = new BrewSessionForecastMeasurement(
            volMeasId,
            volRevId,
            new BrewMeasurementCorrectionInput(
                volRevId,
                "Volume",
                RawValue: 25m,
                RawUnit: "L",
                Method: "Volumetric",
                Stage: "PreBoil",
                FermentationContext: "BeforeAlcohol",
                TemperatureC: null,
                InstrumentOffset: null,
                InstrumentOffsetUnit: null,
                CalibrationTemperatureC: null,
                WortCorrectionFactor: null
            )
        );

        var gravMeasId = Guid.Parse("77777777-7777-7777-7777-777777777712");
        var gravRevId = Guid.Parse("88888888-8888-8888-8888-888888888812");
        var selectedGravity = new BrewSessionForecastMeasurement(
            gravMeasId,
            gravRevId,
            new BrewMeasurementCorrectionInput(
                gravRevId,
                "Density",
                RawValue: 1.045m,
                RawUnit: "SG",
                Method: "Hydrometer",
                Stage: "PreBoil",
                FermentationContext: "BeforeAlcohol",
                TemperatureC: 60m,
                InstrumentOffset: 0m,
                InstrumentOffsetUnit: "SG",
                CalibrationTemperatureC: 20m,
                WortCorrectionFactor: null
            )
        );

        var corrService = new BrewMeasurementCorrectionService(
            new MeasurementCorrectionCalculator(),
            new UnitConversionCalculator()
        );
        var volOutcome = corrService.ComputeCorrection(selectedVolume.Input);
        var gravOutcome = corrService.ComputeCorrection(selectedGravity.Input);
        Assert.Equal("Calculated", volOutcome.State);
        Assert.Equal("Calculated", gravOutcome.State);

        // Selected pre-boil volume only: must NOT derive boil gravity from reduced grist.
        var volOnlySource = CreateSource([malt, hop, skippedAdjunct], yeastAttenuation: 76m) with
        {
            SelectedPreBoilVolume = selectedVolume,
        };
        var volOnlySpy = new BrewSessionForecastCalculatorSpy();
        var volOnlyRes = await CreateSut(
                ownerId,
                new SpyAnalysisReadRepo(volOnlySource),
                volOnlySpy,
                corrService
            )
            .ForecastActualCompositionAsync(new BrewSessionActualForecastQuery(sessionId));

        Assert.True(volOnlyRes.IsSuccess);
        var volOnlyForecast = volOnlyRes.Value!;
        Assert.Equal(1, volOnlySpy.SummaryCallCount);
        Assert.Equal(0, volOnlySpy.BitternessCallCount);
        Assert.Null(volOnlySpy.LastSummaryRequest!.PreBoilVolumeMl);
        Assert.Null(volOnlyForecast.PredictedIbu);
        Assert.True(volOnlyForecast.IsBitternessIncomplete);
        Assert.Single(volOnlyForecast.ExcludedUsageIds, id => id == skippedAdjunct.UsageId);
        Assert.DoesNotContain(volOnlyForecast.Assumptions, a => a.Key == "DerivedBoilGravitySg");
        Assert.Contains(DiagnosticCodes.MissingBoilGravity, volOnlyForecast.Diagnostics);
        Assert.Contains(
            volOnlyForecast.Assumptions,
            a => a.Key == "PreBoilVolumeMl" && a.Source == "SelectedMeasurement"
        );
        Assert.Null(volOnlyForecast.PredictedFgSg);
        Assert.Null(volOnlyForecast.PredictedFgBrix);
        Assert.Null(volOnlyForecast.PredictedAbvPercent);

        // Add selected valid corrected SG: IBU completes with provenance, FG/ABV stay withheld.
        var withGravSource = volOnlySource with
        {
            SelectedPreBoilGravity = selectedGravity,
        };
        var withGravSpy = new BrewSessionForecastCalculatorSpy();
        var withGravRes = await CreateSut(
                ownerId,
                new SpyAnalysisReadRepo(withGravSource),
                withGravSpy,
                corrService
            )
            .ForecastActualCompositionAsync(new BrewSessionActualForecastQuery(sessionId));

        Assert.True(withGravRes.IsSuccess);
        var withGravForecast = withGravRes.Value!;
        Assert.Equal(1, withGravSpy.SummaryCallCount);
        Assert.Equal(0, withGravSpy.BitternessCallCount);
        Assert.Equal(20000m, withGravSpy.LastSummaryRequest!.TargetVolumeMl);
        Assert.Equal(gravOutcome.CorrectedValue, withGravSpy.LastSummaryRequest!.BoilGravitySg);
        Assert.True(withGravForecast.PredictedIbu is > 0m);
        Assert.False(withGravForecast.IsBitternessIncomplete);
        Assert.Single(withGravForecast.ExcludedUsageIds, id => id == skippedAdjunct.UsageId);
        var gravAssumption = Assert.Single(
            withGravForecast.Assumptions,
            a => a.Key == "BoilGravitySg"
        );
        Assert.Equal("SelectedMeasurement", gravAssumption.Source);
        Assert.Equal(
            $"MeasurementId={gravMeasId:D}; RevisionId={gravRevId:D}; Formula={gravOutcome.FormulaKey}@{gravOutcome.FormulaVersion}; Raw=1.045 SG (Hydrometer)",
            gravAssumption.Notes
        );
        Assert.Null(withGravForecast.PredictedFgSg);
        Assert.Null(withGravForecast.PredictedFgBrix);
        Assert.Null(withGravForecast.PredictedAbvPercent);
    }

    [Fact]
    public async Task Forecast_with_out_of_range_derived_boil_gravity_retains_independent_metrics_and_provenance()
    {
        var malt = CreateMaltUsage(4500m);
        var hop = CreateHopUsage();
        var corrService = new BrewMeasurementCorrectionService(
            new MeasurementCorrectionCalculator(),
            new UnitConversionCalculator()
        );

        var smallVolMeasId = Guid.Parse("77777777-7777-7777-7777-777777777721");
        var smallVolRevId = Guid.Parse("88888888-8888-8888-8888-888888888821");
        var selectedSmallVolume = new BrewSessionForecastMeasurement(
            smallVolMeasId,
            smallVolRevId,
            new BrewMeasurementCorrectionInput(
                smallVolRevId,
                "Volume",
                RawValue: 3.75m,
                RawUnit: "L",
                Method: "Volumetric",
                Stage: "PreBoil",
                FermentationContext: "BeforeAlcohol",
                TemperatureC: null,
                InstrumentOffset: null,
                InstrumentOffsetUnit: null,
                CalibrationTemperatureC: null,
                WortCorrectionFactor: null
            )
        );
        Assert.Equal("Calculated", corrService.ComputeCorrection(selectedSmallVolume.Input).State);

        // Baseline: no pre-boil measurement.
        var spyNone = new BrewSessionForecastCalculatorSpy();
        var noMeasRes = await CreateSut(
                ownerId,
                new SpyAnalysisReadRepo(CreateSource([malt, hop], yeastAttenuation: 76m)),
                spyNone,
                corrService
            )
            .ForecastActualCompositionAsync(new BrewSessionActualForecastQuery(sessionId));
        Assert.True(noMeasRes.IsSuccess);
        var noMeas = noMeasRes.Value!;
        Assert.Equal(1, spyNone.SummaryCallCount);
        Assert.NotNull(noMeas.PredictedFgSg);
        Assert.NotNull(noMeas.PredictedFgBrix);
        Assert.NotNull(noMeas.PredictedAbvPercent);
        Assert.NotNull(noMeas.PredictedColorEbc);

        // Selected 3.75 L Volumetric pre-boil only: derived boil SG exceeds limit, not bad OG.
        var spySelected = new BrewSessionForecastCalculatorSpy();
        var selectedRes = await CreateSut(
                ownerId,
                new SpyAnalysisReadRepo(
                    CreateSource([malt, hop], yeastAttenuation: 76m) with
                    {
                        SelectedPreBoilVolume = selectedSmallVolume,
                    }
                ),
                spySelected,
                corrService
            )
            .ForecastActualCompositionAsync(new BrewSessionActualForecastQuery(sessionId));
        Assert.True(selectedRes.IsSuccess);
        var selected = selectedRes.Value!;
        Assert.Equal(2, spySelected.SummaryCallCount);
        Assert.Equal(3750m, spySelected.SummaryRequests[0].PreBoilVolumeMl);
        Assert.Null(spySelected.SummaryRequests[1].PreBoilVolumeMl);
        Assert.Equal(
            spySelected.SummaryRequests[0] with
            {
                PreBoilVolumeMl = null,
            },
            spySelected.SummaryRequests[1]
        );
        Assert.Equal(noMeas.PredictedFgSg, selected.PredictedFgSg);
        Assert.Equal(noMeas.PredictedFgBrix, selected.PredictedFgBrix);
        Assert.Equal(noMeas.PredictedAbvPercent, selected.PredictedAbvPercent);
        Assert.Equal(noMeas.PredictedColorEbc, selected.PredictedColorEbc);
        Assert.Null(selected.PredictedIbu);
        Assert.True(selected.IsBitternessIncomplete);
        Assert.Equal([hop.UsageId], selected.ExcludedUsageIds);
        Assert.Contains(DiagnosticCodes.OutOfRangeGravity, selected.Diagnostics);
        Assert.Contains(DiagnosticCodes.MissingBoilGravity, selected.Diagnostics);
        Assert.DoesNotContain(selected.Assumptions, a => a.Key == "DerivedBoilGravitySg");
        var selectedVolAssumption = Assert.Single(
            selected.Assumptions,
            a => a.Key == "PreBoilVolumeMl"
        );
        Assert.Equal("SelectedMeasurement", selectedVolAssumption.Source);
        Assert.Contains(
            smallVolMeasId.ToString(),
            selectedVolAssumption.Notes ?? string.Empty,
            StringComparison.Ordinal
        );
        Assert.Equal(
            noMeas.Assumptions,
            selected.Assumptions.Where(a => a.Key != "PreBoilVolumeMl")
        );

        // Explicit 3750 ml pre-boil volume follows the same single retry contract.
        var spyExplicit = new BrewSessionForecastCalculatorSpy();
        var explicitRes = await CreateSut(
                ownerId,
                new SpyAnalysisReadRepo(CreateSource([malt, hop], yeastAttenuation: 76m)),
                spyExplicit,
                corrService
            )
            .ForecastActualCompositionAsync(
                new BrewSessionActualForecastQuery(sessionId, PreBoilVolumeMl: 3750m)
            );
        Assert.True(explicitRes.IsSuccess);
        var explicitForecast = explicitRes.Value!;
        Assert.Equal(2, spyExplicit.SummaryCallCount);
        Assert.Equal(3750m, spyExplicit.SummaryRequests[0].PreBoilVolumeMl);
        Assert.Null(spyExplicit.SummaryRequests[1].PreBoilVolumeMl);
        Assert.Equal(
            spyExplicit.SummaryRequests[0] with
            {
                PreBoilVolumeMl = null,
            },
            spyExplicit.SummaryRequests[1]
        );
        Assert.Equal(noMeas.PredictedFgSg, explicitForecast.PredictedFgSg);
        Assert.Equal(noMeas.PredictedFgBrix, explicitForecast.PredictedFgBrix);
        Assert.Equal(noMeas.PredictedAbvPercent, explicitForecast.PredictedAbvPercent);
        Assert.Equal(noMeas.PredictedColorEbc, explicitForecast.PredictedColorEbc);
        Assert.Null(explicitForecast.PredictedIbu);
        Assert.True(explicitForecast.IsBitternessIncomplete);
        Assert.Equal([hop.UsageId], explicitForecast.ExcludedUsageIds);
        Assert.Contains(DiagnosticCodes.OutOfRangeGravity, explicitForecast.Diagnostics);
        Assert.Contains(DiagnosticCodes.MissingBoilGravity, explicitForecast.Diagnostics);
        Assert.DoesNotContain(explicitForecast.Assumptions, a => a.Key == "DerivedBoilGravitySg");
        var explicitVolAssumption = Assert.Single(
            explicitForecast.Assumptions,
            a => a.Key == "PreBoilVolumeMl"
        );
        Assert.Equal("ExplicitInput", explicitVolAssumption.Source);
        Assert.Equal(
            noMeas.Assumptions,
            explicitForecast.Assumptions.Where(a => a.Key != "PreBoilVolumeMl")
        );

        // #110.1: 3750 ml derived-gravity retry with H1 (3600 s) + H0 (0 s no whirlpool) excludes ONLY H1 with warning for H0.
        var flameoutH0 = CreateHopUsage() with
        {
            OriginalName = "Citra Flameout",
            Amount = 40m,
            AlphaAcidPercent = 12.5m,
            PlannedDurationSeconds = 0,
        };
        var spyRetryMixed = new BrewSessionForecastCalculatorSpy();
        var retryMixedRes = await CreateSut(
                ownerId,
                new SpyAnalysisReadRepo(
                    CreateSource([malt, hop, flameoutH0], yeastAttenuation: 76m)
                ),
                spyRetryMixed,
                corrService
            )
            .ForecastActualCompositionAsync(
                new BrewSessionActualForecastQuery(sessionId, PreBoilVolumeMl: 3750m)
            );
        Assert.True(retryMixedRes.IsSuccess);
        var retryMixed = retryMixedRes.Value!;
        Assert.Equal(2, spyRetryMixed.SummaryCallCount);
        Assert.Equal(3750m, spyRetryMixed.SummaryRequests[0].PreBoilVolumeMl);
        Assert.Null(spyRetryMixed.SummaryRequests[1].PreBoilVolumeMl);
        Assert.Equal(noMeas.PredictedFgSg, retryMixed.PredictedFgSg);
        Assert.Equal(noMeas.PredictedColorEbc, retryMixed.PredictedColorEbc);
        Assert.Null(retryMixed.PredictedIbu);
        Assert.True(retryMixed.IsBitternessIncomplete);
        Assert.Equal([hop.UsageId], retryMixed.ExcludedUsageIds);
        Assert.Contains(DiagnosticCodes.OutOfRangeGravity, retryMixed.Diagnostics);
        Assert.Contains(DiagnosticCodes.MissingBoilGravity, retryMixed.Diagnostics);
        Assert.Contains(DiagnosticCodes.FlameoutHopNotModeledWarning, retryMixed.Diagnostics);

        // Positive control: selected 25 L computes IBU in a single call.
        var okVolMeasId = Guid.Parse("77777777-7777-7777-7777-777777777722");
        var okVolRevId = Guid.Parse("88888888-8888-8888-8888-888888888822");
        var selectedOkVolume = selectedSmallVolume with
        {
            MeasurementId = okVolMeasId,
            RevisionId = okVolRevId,
            Input = selectedSmallVolume.Input with { RevisionId = okVolRevId, RawValue = 25m },
        };
        var spyOk = new BrewSessionForecastCalculatorSpy();
        var okRes = await CreateSut(
                ownerId,
                new SpyAnalysisReadRepo(
                    CreateSource([malt, hop], yeastAttenuation: 76m) with
                    {
                        SelectedPreBoilVolume = selectedOkVolume,
                    }
                ),
                spyOk,
                corrService
            )
            .ForecastActualCompositionAsync(new BrewSessionActualForecastQuery(sessionId));
        Assert.True(okRes.IsSuccess);
        var okForecast = okRes.Value!;
        Assert.Equal(1, spyOk.SummaryCallCount);
        Assert.True(okForecast.PredictedIbu is > 0m);
        Assert.False(okForecast.IsBitternessIncomplete);
        Assert.DoesNotContain(DiagnosticCodes.OutOfRangeGravity, okForecast.Diagnostics);
        Assert.Contains(okForecast.Assumptions, a => a.Key == "DerivedBoilGravitySg");

        // Direct SG wins over small selected volume without retry.
        var spyDirectSg = new BrewSessionForecastCalculatorSpy();
        var directSgRes = await CreateSut(
                ownerId,
                new SpyAnalysisReadRepo(
                    CreateSource([malt, hop], yeastAttenuation: 76m) with
                    {
                        SelectedPreBoilVolume = selectedSmallVolume,
                    }
                ),
                spyDirectSg,
                corrService
            )
            .ForecastActualCompositionAsync(
                new BrewSessionActualForecastQuery(sessionId, BoilGravitySg: 1.050m)
            );
        Assert.True(directSgRes.IsSuccess);
        var directSg = directSgRes.Value!;
        Assert.Equal(1, spyDirectSg.SummaryCallCount);
        Assert.Equal(1.050m, spyDirectSg.SummaryRequests[0].BoilGravitySg);
        Assert.True(directSg.PredictedIbu is > 0m);
        Assert.False(directSg.IsBitternessIncomplete);
        Assert.DoesNotContain(DiagnosticCodes.OutOfRangeGravity, directSg.Diagnostics);

        // No-hop status preserved with out-of-range derived boil gravity.
        var spyNoHopsBaseline = new BrewSessionForecastCalculatorSpy();
        var noHopsBaselineRes = await CreateSut(
                ownerId,
                new SpyAnalysisReadRepo(CreateSource([malt], yeastAttenuation: 76m)),
                spyNoHopsBaseline,
                corrService
            )
            .ForecastActualCompositionAsync(new BrewSessionActualForecastQuery(sessionId));
        Assert.True(noHopsBaselineRes.IsSuccess);
        var noHopsBaseline = noHopsBaselineRes.Value!;

        var spyNoHopsSmall = new BrewSessionForecastCalculatorSpy();
        var noHopsSmallRes = await CreateSut(
                ownerId,
                new SpyAnalysisReadRepo(CreateSource([malt], yeastAttenuation: 76m)),
                spyNoHopsSmall,
                corrService
            )
            .ForecastActualCompositionAsync(
                new BrewSessionActualForecastQuery(sessionId, PreBoilVolumeMl: 3750m)
            );
        Assert.True(noHopsSmallRes.IsSuccess);
        var noHopsSmall = noHopsSmallRes.Value!;
        Assert.Equal(2, spyNoHopsSmall.SummaryCallCount);
        Assert.Equal(noHopsBaseline.PredictedFgSg, noHopsSmall.PredictedFgSg);
        Assert.Equal(noHopsBaseline.PredictedFgBrix, noHopsSmall.PredictedFgBrix);
        Assert.Equal(noHopsBaseline.PredictedAbvPercent, noHopsSmall.PredictedAbvPercent);
        Assert.Equal(noHopsBaseline.PredictedColorEbc, noHopsSmall.PredictedColorEbc);
        Assert.Equal(noHopsBaseline.PredictedIbu, noHopsSmall.PredictedIbu);
        Assert.Equal(noHopsBaseline.IsBitternessIncomplete, noHopsSmall.IsBitternessIncomplete);
        Assert.Contains(DiagnosticCodes.OutOfRangeGravity, noHopsSmall.Diagnostics);
        Assert.DoesNotContain(noHopsSmall.Assumptions, a => a.Key == "DerivedBoilGravitySg");
    }

    [Fact]
    public async Task Forecast_does_not_retry_unrelated_or_explicit_invalid_gravity()
    {
        var malt = CreateMaltUsage(4500m);
        var hop = CreateHopUsage();

        // Explicit out-of-range BoilGravitySg is rejected at query validation without calling summary.
        var spyInvalidDirect = new BrewSessionForecastCalculatorSpy();
        var invalidDirectRes = await CreateSut(
                ownerId,
                new SpyAnalysisReadRepo(CreateSource([malt, hop], yeastAttenuation: 76m)),
                spyInvalidDirect
            )
            .ForecastActualCompositionAsync(
                new BrewSessionActualForecastQuery(
                    sessionId,
                    BoilGravitySg: 1.300m,
                    PreBoilVolumeMl: 3750m
                )
            );
        Assert.False(invalidDirectRes.IsSuccess);
        Assert.Equal(QueryFailureKind.InvalidRequest, invalidDirectRes.Error!.Kind);
        Assert.Equal("BoilGravitySg", invalidDirectRes.Error.Field);
        Assert.Equal(0, spyInvalidDirect.SummaryCallCount);

        // Even via direct Compute, explicit out-of-range BoilGravitySg must NOT retry.
        var directOutOfRange = BrewSessionActualForecastCalculator.Compute(
            CreateSource([malt, hop], yeastAttenuation: 76m),
            new BrewSessionActualForecastQuery(
                sessionId,
                BoilGravitySg: 1.300m,
                PreBoilVolumeMl: 3750m
            ),
            spyInvalidDirect
        );
        Assert.Equal(1, spyInvalidDirect.SummaryCallCount);
        Assert.Contains(DiagnosticCodes.OutOfRangeGravity, directOutOfRange.Diagnostics);
        Assert.Null(directOutOfRange.PredictedFgSg);
        Assert.Null(directOutOfRange.PredictedIbu);
        Assert.True(directOutOfRange.IsBitternessIncomplete);

        // OutOfRangeGravity on BoilGravitySg with direct SG supplied must NOT retry.
        var directSgErrorStub = new SummaryErrorStubCalculator(
            new CalculationDiagnostic(
                DiagnosticCodes.OutOfRangeGravity,
                DiagnosticSeverity.Error,
                nameof(RecipeSummaryRequest.BoilGravitySg),
                "bad direct boil sg"
            )
        );
        var directSgErrorRes = await CreateSut(
                ownerId,
                new SpyAnalysisReadRepo(CreateSource([malt, hop], yeastAttenuation: 76m)),
                directSgErrorStub
            )
            .ForecastActualCompositionAsync(
                new BrewSessionActualForecastQuery(
                    sessionId,
                    BoilGravitySg: 1.050m,
                    PreBoilVolumeMl: 3750m
                )
            );
        Assert.True(directSgErrorRes.IsSuccess);
        Assert.Equal(1, directSgErrorStub.SummaryCallCount);
        Assert.Contains(DiagnosticCodes.OutOfRangeGravity, directSgErrorRes.Value!.Diagnostics);

        // OutOfRangeGravity on a different field must NOT retry.
        var otherFieldStub = new SummaryErrorStubCalculator(
            new CalculationDiagnostic(
                DiagnosticCodes.OutOfRangeGravity,
                DiagnosticSeverity.Error,
                "OriginalGravitySg",
                "bad og"
            )
        );
        var otherFieldRes = await CreateSut(
                ownerId,
                new SpyAnalysisReadRepo(CreateSource([malt, hop], yeastAttenuation: 76m)),
                otherFieldStub
            )
            .ForecastActualCompositionAsync(
                new BrewSessionActualForecastQuery(sessionId, PreBoilVolumeMl: 3750m)
            );
        Assert.True(otherFieldRes.IsSuccess);
        Assert.Equal(1, otherFieldStub.SummaryCallCount);
        Assert.Contains(DiagnosticCodes.OutOfRangeGravity, otherFieldRes.Value!.Diagnostics);

        // Mixed errors (OutOfRangeGravity on BoilGravitySg + another error) must NOT retry.
        var mixedErrorsStub = new SummaryErrorStubCalculator(
            new CalculationDiagnostic(
                DiagnosticCodes.OutOfRangeGravity,
                DiagnosticSeverity.Error,
                nameof(RecipeSummaryRequest.BoilGravitySg),
                "bad derived boil sg"
            ),
            new CalculationDiagnostic(
                DiagnosticCodes.NonPositiveVolume,
                DiagnosticSeverity.Error,
                nameof(RecipeSummaryRequest.TargetVolumeMl),
                "other error"
            )
        );
        var mixedErrorsRes = await CreateSut(
                ownerId,
                new SpyAnalysisReadRepo(CreateSource([malt, hop], yeastAttenuation: 76m)),
                mixedErrorsStub
            )
            .ForecastActualCompositionAsync(
                new BrewSessionActualForecastQuery(sessionId, PreBoilVolumeMl: 3750m)
            );
        Assert.True(mixedErrorsRes.IsSuccess);
        Assert.Equal(1, mixedErrorsStub.SummaryCallCount);
        Assert.Contains(DiagnosticCodes.OutOfRangeGravity, mixedErrorsRes.Value!.Diagnostics);
        Assert.Contains(DiagnosticCodes.NonPositiveVolume, mixedErrorsRes.Value.Diagnostics);

        // #110.3: NumericOverflow precisely on BoilGravitySg must NOT retry.
        var overflowSpy = new BrewSessionForecastCalculatorSpy(
            summaryOverride: (_, _) =>
                new CalculationResult<RecipeSummaryData>(
                    CalculationStatus.InvalidInput,
                    Data: null,
                    FormulasUsed: [],
                    Assumptions: [],
                    Errors:
                    [
                        new CalculationDiagnostic(
                            DiagnosticCodes.NumericOverflow,
                            DiagnosticSeverity.Error,
                            nameof(RecipeSummaryRequest.BoilGravitySg),
                            "overflow on boil sg"
                        ),
                    ],
                    MissingInputs: [],
                    Warnings: []
                )
        );
        var overflowRes = await CreateSut(
                ownerId,
                new SpyAnalysisReadRepo(CreateSource([malt, hop], yeastAttenuation: 76m)),
                overflowSpy
            )
            .ForecastActualCompositionAsync(
                new BrewSessionActualForecastQuery(sessionId, PreBoilVolumeMl: 3750m)
            );
        Assert.True(overflowRes.IsSuccess);
        Assert.Equal(1, overflowSpy.SummaryCallCount);
        Assert.Contains(DiagnosticCodes.NumericOverflow, overflowRes.Value!.Diagnostics);
    }

    [Fact]
    public async Task Forecast_retry_preserves_first_attempt_missing_inputs_and_warnings_across_both_attempts_with_dedup()
    {
        var malt = CreateMaltUsage(4500m);
        var hop = CreateHopUsage();
        var spy = new BrewSessionForecastCalculatorSpy(
            summaryOverride: (_, callIndex) =>
                callIndex == 1
                    ? new CalculationResult<RecipeSummaryData>(
                        CalculationStatus.InvalidInput,
                        Data: null,
                        FormulasUsed: [],
                        Assumptions:
                        [
                            new CalculationAssumption(
                                "DerivedBoilGravitySg",
                                "1.30000 SG (rejected)",
                                AssumptionSource.Derived
                            ),
                        ],
                        Errors:
                        [
                            new CalculationDiagnostic(
                                DiagnosticCodes.OutOfRangeGravity,
                                DiagnosticSeverity.Error,
                                nameof(RecipeSummaryRequest.BoilGravitySg),
                                "derived boil sg out of range"
                            ),
                        ],
                        MissingInputs:
                        [
                            new CalculationDiagnostic(
                                "FirstAttemptUniqueMissing",
                                DiagnosticSeverity.MissingInput,
                                "FieldA",
                                "unique missing from attempt 1"
                            ),
                            new CalculationDiagnostic(
                                DiagnosticCodes.MissingBoilGravity,
                                DiagnosticSeverity.MissingInput,
                                nameof(RecipeSummaryRequest.BoilGravitySg),
                                "duplicate missing across attempts"
                            ),
                        ],
                        Warnings:
                        [
                            new CalculationDiagnostic(
                                "FirstAttemptUniqueWarning",
                                DiagnosticSeverity.Warning,
                                "FieldB",
                                "unique warning from attempt 1"
                            ),
                            new CalculationDiagnostic(
                                DiagnosticCodes.FormulaRangeExceeded,
                                DiagnosticSeverity.Warning,
                                "FieldC",
                                "warning from attempt 1"
                            ),
                        ]
                    )
                    : null
        );

        var res = await CreateSut(
                ownerId,
                new SpyAnalysisReadRepo(CreateSource([malt, hop], yeastAttenuation: 76m)),
                spy
            )
            .ForecastActualCompositionAsync(
                new BrewSessionActualForecastQuery(sessionId, PreBoilVolumeMl: 3750m)
            );

        Assert.True(res.IsSuccess);
        var forecast = res.Value!;
        Assert.Equal(2, spy.SummaryCallCount);
        Assert.Equal(3750m, spy.SummaryRequests[0].PreBoilVolumeMl);
        Assert.Null(spy.SummaryRequests[1].PreBoilVolumeMl);
        Assert.NotNull(forecast.PredictedFgSg);
        Assert.NotNull(forecast.PredictedColorEbc);
        Assert.Null(forecast.PredictedIbu);
        Assert.True(forecast.IsBitternessIncomplete);
        Assert.Contains(DiagnosticCodes.OutOfRangeGravity, forecast.Diagnostics);
        Assert.Contains("FirstAttemptUniqueMissing", forecast.Diagnostics);
        Assert.Contains("FirstAttemptUniqueWarning", forecast.Diagnostics);
        Assert.Contains(DiagnosticCodes.FormulaRangeExceeded, forecast.Diagnostics);
        Assert.Single(forecast.Diagnostics, d => d == DiagnosticCodes.MissingBoilGravity);
        Assert.DoesNotContain(forecast.Assumptions, a => a.Key == "DerivedBoilGravitySg");
    }

    [Fact]
    public async Task Forecast_unresolved_fermentable_mass_qualifies_explicit_and_selected_preboil_volume_notes_as_not_applied()
    {
        var malt = CreateMaltUsage(4500m);
        var hop = CreateHopUsage();
        var liquidAdjunctNoDensity = new BrewSessionForecastUsageInput(
            Guid.NewGuid(),
            Guid.NewGuid(),
            Guid.NewGuid(),
            "Liquid Syrup",
            Guid.NewGuid(),
            Amount: 500m,
            Unit: "ml",
            IngredientKind: "Adjunct",
            Form: "Syrup",
            AlphaAcidPercent: null,
            ColorEbc: 8m,
            ExtractPercent: 80m,
            ExtractBasis: "AsIs",
            MoisturePercent: null,
            DensityGPerMl: null,
            ReferenceExtractPercent: null,
            ReferenceExtractBasis: null,
            ReferenceColorEbc: null,
            PlanStage: "Boil",
            PlannedDurationSeconds: 900,
            PlannedRelativeOffsetSeconds: null,
            PlannedWhirlpoolTemperatureC: null,
            PlannedTotalBoilDurationSeconds: 3600
        );
        var volMeasId = Guid.Parse("77777777-9730-0000-0000-000000000001");
        var volRevId = Guid.Parse("88888888-9730-0000-0000-000000000001");
        var selectedVolume25L = new BrewSessionForecastMeasurement(
            volMeasId,
            volRevId,
            new BrewMeasurementCorrectionInput(
                volRevId,
                "Volume",
                RawValue: 25m,
                RawUnit: "L",
                Method: "Volumetric",
                Stage: "PreBoil",
                FermentationContext: "BeforeAlcohol",
                TemperatureC: null,
                InstrumentOffset: null,
                InstrumentOffsetUnit: null,
                CalibrationTemperatureC: null,
                WortCorrectionFactor: null
            )
        );
        var corrService = new BrewMeasurementCorrectionService(
            new MeasurementCorrectionCalculator(),
            new UnitConversionCalculator()
        );

        // 1. Explicit 25 L with unresolved mass -> PreBoilVolumeMl preserved as ExplicitInput, Notes unambiguously NOT applied,
        //    MissingFermentableMass:<id> + exact exclusion.
        var explicitSpy = new BrewSessionForecastCalculatorSpy();
        var explicitRes = await CreateSut(
                ownerId,
                new SpyAnalysisReadRepo(
                    CreateSource([malt, hop, liquidAdjunctNoDensity], yeastAttenuation: 76m)
                ),
                explicitSpy,
                corrService
            )
            .ForecastActualCompositionAsync(
                new BrewSessionActualForecastQuery(sessionId, PreBoilVolumeMl: 25000m)
            );
        Assert.True(explicitRes.IsSuccess);
        var explicitForecast = explicitRes.Value!;
        Assert.Null(explicitSpy.LastSummaryRequest!.PreBoilVolumeMl);
        Assert.Equal(
            [liquidAdjunctNoDensity.UsageId, hop.UsageId],
            explicitForecast.ExcludedUsageIds
        );
        Assert.Contains(
            $"MissingFermentableMass:{liquidAdjunctNoDensity.UsageId}",
            explicitForecast.Diagnostics
        );
        var explicitVolA = Assert.Single(
            explicitForecast.Assumptions,
            a => a.Key == "PreBoilVolumeMl"
        );
        Assert.Equal("ExplicitInput", explicitVolA.Source);
        Assert.Equal("25000 ml", explicitVolA.Value);
        Assert.Contains(
            "Not applied",
            explicitVolA.Notes ?? string.Empty,
            StringComparison.Ordinal
        );
        Assert.DoesNotContain(
            "Superseded",
            explicitVolA.Notes ?? string.Empty,
            StringComparison.Ordinal
        );

        // 2. Selected 25 L with unresolved mass -> retains MeasurementId/RevisionId provenance AND qualifies as NOT applied.
        var selectedSpy = new BrewSessionForecastCalculatorSpy();
        var selectedRes = await CreateSut(
                ownerId,
                new SpyAnalysisReadRepo(
                    CreateSource([malt, hop, liquidAdjunctNoDensity], yeastAttenuation: 76m) with
                    {
                        SelectedPreBoilVolume = selectedVolume25L,
                    }
                ),
                selectedSpy,
                corrService
            )
            .ForecastActualCompositionAsync(new BrewSessionActualForecastQuery(sessionId));
        Assert.True(selectedRes.IsSuccess);
        var selectedForecast = selectedRes.Value!;
        Assert.Null(selectedSpy.LastSummaryRequest!.PreBoilVolumeMl);
        Assert.Contains(
            $"MissingFermentableMass:{liquidAdjunctNoDensity.UsageId}",
            selectedForecast.Diagnostics
        );
        var selectedVolA = Assert.Single(
            selectedForecast.Assumptions,
            a => a.Key == "PreBoilVolumeMl"
        );
        Assert.Equal("SelectedMeasurement", selectedVolA.Source);
        Assert.Contains($"MeasurementId={volMeasId:D}", selectedVolA.Notes ?? string.Empty);
        Assert.Contains($"RevisionId={volRevId:D}", selectedVolA.Notes ?? string.Empty);
        Assert.Contains(
            "Not applied",
            selectedVolA.Notes ?? string.Empty,
            StringComparison.Ordinal
        );

        // 3. Control restoring density (1.2 g/ml * 500 ml = 600 g) -> passed once, removes Not applied & MissingFermentableMass.
        var liquidWithDensity = liquidAdjunctNoDensity with
        {
            DensityGPerMl = 1.2m,
        };
        var controlSpy = new BrewSessionForecastCalculatorSpy();
        var controlRes = await CreateSut(
                ownerId,
                new SpyAnalysisReadRepo(
                    CreateSource([malt, hop, liquidWithDensity], yeastAttenuation: 76m)
                ),
                controlSpy,
                corrService
            )
            .ForecastActualCompositionAsync(
                new BrewSessionActualForecastQuery(sessionId, PreBoilVolumeMl: 25000m)
            );
        Assert.True(controlRes.IsSuccess);
        var controlForecast = controlRes.Value!;
        Assert.Equal(1, controlSpy.SummaryCallCount);
        Assert.Equal(25000m, controlSpy.LastSummaryRequest!.PreBoilVolumeMl);
        var resolvedAdj = Assert.Single(
            controlSpy.LastSummaryRequest.Fermentables,
            f => f.Id == liquidWithDensity.UsageId.ToString("D")
        );
        Assert.Equal(600m, resolvedAdj.MassG);
        Assert.Empty(controlForecast.ExcludedUsageIds);
        Assert.DoesNotContain(
            $"MissingFermentableMass:{liquidWithDensity.UsageId}",
            controlForecast.Diagnostics
        );
        var controlVolA = Assert.Single(
            controlForecast.Assumptions,
            a => a.Key == "PreBoilVolumeMl"
        );
        Assert.DoesNotContain(
            "Not applied",
            controlVolA.Notes ?? string.Empty,
            StringComparison.Ordinal
        );
        Assert.True(controlForecast.PredictedIbu is > 0m);
        Assert.False(controlForecast.IsBitternessIncomplete);
    }

    [Fact]
    public async Task Forecast_public_query_preserves_out_of_range_whirlpool_and_missing_gravity_or_volume_diagnostics()
    {
        var malt = CreateMaltUsage(4500m);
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

        var spyMixed = new BrewSessionForecastCalculatorSpy();
        var mixedRes = await CreateSut(
                ownerId,
                new SpyAnalysisReadRepo(CreateSource([malt, invalidWp], yeastAttenuation: 76m)),
                spyMixed
            )
            .ForecastActualCompositionAsync(new BrewSessionActualForecastQuery(sessionId));
        Assert.True(mixedRes.IsSuccess);
        var mixed = mixedRes.Value!;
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

        // Same hop alone with null TargetVolumeMl -> TargetVolumeMissing + SummaryVolumeUnavailable, 0 calculator calls.
        var spyAlone = new BrewSessionForecastCalculatorSpy();
        var aloneRes = await CreateSut(
                ownerId,
                new SpyAnalysisReadRepo(
                    CreateSource([invalidWp], yeastAttenuation: 76m) with
                    {
                        TargetVolumeMl = null,
                        TargetVolumeBasis = null,
                    }
                ),
                spyAlone
            )
            .ForecastActualCompositionAsync(new BrewSessionActualForecastQuery(sessionId));
        Assert.True(aloneRes.IsSuccess);
        var alone = aloneRes.Value!;
        Assert.Equal(0, spyAlone.BatchCallCount);
        Assert.Equal(0, spyAlone.SummaryCallCount);
        Assert.Equal(0, spyAlone.BitternessCallCount);
        Assert.Null(alone.PredictedIbu);
        Assert.True(alone.IsBitternessIncomplete);
        Assert.Equal([invalidWp.UsageId], alone.ExcludedUsageIds);
        Assert.Contains("TargetVolumeMissing", alone.Diagnostics);
        Assert.Contains("SummaryVolumeUnavailable", alone.Diagnostics);
        Assert.Contains(DiagnosticCodes.OutOfRangeTemperature, alone.Diagnostics);

        // C1: Invalid 101 C whirlpool + valid explicit 0 s boil flameout (no gravity) must keep BOTH
        // MissingBoilGravity AND FlameoutHopNotModeledWarning (without grain AND with malt), excluding ONLY whirlpool.
        var flameoutZero = CreateHopUsage() with
        {
            OriginalName = "Citra Flameout",
            Amount = 30m,
            AlphaAcidPercent = 12m,
            PlannedDurationSeconds = 0,
        };

        var hopsOnlyMixedRes = await CreateSut(
                ownerId,
                new SpyAnalysisReadRepo(
                    CreateSource([invalidWp, flameoutZero], yeastAttenuation: 76m)
                ),
                new BrewRecipeAndBatchCalculator()
            )
            .ForecastActualCompositionAsync(new BrewSessionActualForecastQuery(sessionId));
        Assert.True(hopsOnlyMixedRes.IsSuccess);
        var hopsOnlyMixed = hopsOnlyMixedRes.Value!;
        Assert.Null(hopsOnlyMixed.PredictedIbu);
        Assert.True(hopsOnlyMixed.IsBitternessIncomplete);
        Assert.Equal([invalidWp.UsageId], hopsOnlyMixed.ExcludedUsageIds);
        Assert.Contains(DiagnosticCodes.OutOfRangeTemperature, hopsOnlyMixed.Diagnostics);
        Assert.Contains(DiagnosticCodes.MissingBoilGravity, hopsOnlyMixed.Diagnostics);
        Assert.Contains(DiagnosticCodes.FlameoutHopNotModeledWarning, hopsOnlyMixed.Diagnostics);

        var maltMixedRes = await CreateSut(
                ownerId,
                new SpyAnalysisReadRepo(
                    CreateSource([malt, invalidWp, flameoutZero], yeastAttenuation: 76m)
                ),
                new BrewRecipeAndBatchCalculator()
            )
            .ForecastActualCompositionAsync(new BrewSessionActualForecastQuery(sessionId));
        Assert.True(maltMixedRes.IsSuccess);
        var maltMixed = maltMixedRes.Value!;
        Assert.Null(maltMixed.PredictedIbu);
        Assert.True(maltMixed.IsBitternessIncomplete);
        Assert.Equal([invalidWp.UsageId], maltMixed.ExcludedUsageIds);
        Assert.Contains(DiagnosticCodes.OutOfRangeTemperature, maltMixed.Diagnostics);
        Assert.Contains(DiagnosticCodes.MissingBoilGravity, maltMixed.Diagnostics);
        Assert.Contains(DiagnosticCodes.FlameoutHopNotModeledWarning, maltMixed.Diagnostics);
        Assert.NotNull(maltMixed.PredictedColorEbc);
        Assert.NotNull(maltMixed.PredictedFgSg);
        Assert.NotNull(maltMixed.PredictedAbvPercent);

        // Direct SG and derivable pre-boil volume controls: no false MissingBoilGravity.
        var directControlRes = await CreateSut(
                ownerId,
                new SpyAnalysisReadRepo(
                    CreateSource([malt, invalidWp, flameoutZero], yeastAttenuation: 76m)
                ),
                new BrewRecipeAndBatchCalculator()
            )
            .ForecastActualCompositionAsync(
                new BrewSessionActualForecastQuery(sessionId, BoilGravitySg: 1.050m)
            );
        Assert.True(directControlRes.IsSuccess);
        Assert.DoesNotContain(
            DiagnosticCodes.MissingBoilGravity,
            directControlRes.Value!.Diagnostics
        );
        Assert.Contains(
            DiagnosticCodes.FlameoutHopNotModeledWarning,
            directControlRes.Value.Diagnostics
        );

        var derivableControlRes = await CreateSut(
                ownerId,
                new SpyAnalysisReadRepo(
                    CreateSource([malt, invalidWp, flameoutZero], yeastAttenuation: 76m)
                ),
                new BrewRecipeAndBatchCalculator()
            )
            .ForecastActualCompositionAsync(
                new BrewSessionActualForecastQuery(sessionId, PreBoilVolumeMl: 25000m)
            );
        Assert.True(derivableControlRes.IsSuccess);
        Assert.DoesNotContain(
            DiagnosticCodes.MissingBoilGravity,
            derivableControlRes.Value!.Diagnostics
        );
        Assert.Contains(
            DiagnosticCodes.FlameoutHopNotModeledWarning,
            derivableControlRes.Value.Diagnostics
        );

        // C1: Only invalid hot hop (no fermentable or usable hop) with explicit pre-boil volume and attenuation
        //     must NOT emit unused applied volume/attenuation assumptions while preserving independent diagnostics.
        var spyEmptyCalc = new BrewSessionForecastCalculatorSpy();
        var emptyCalcRes = await CreateSut(
                ownerId,
                new SpyAnalysisReadRepo(CreateSource([invalidWp], yeastAttenuation: 76m)),
                spyEmptyCalc
            )
            .ForecastActualCompositionAsync(
                new BrewSessionActualForecastQuery(
                    sessionId,
                    PreBoilVolumeMl: 25000m,
                    YeastApparentAttenuationPercent: 75m
                )
            );
        Assert.True(emptyCalcRes.IsSuccess);
        var emptyCalc = emptyCalcRes.Value!;
        Assert.Equal(0, spyEmptyCalc.BatchCallCount);
        Assert.Equal(0, spyEmptyCalc.SummaryCallCount);
        Assert.Equal(0, spyEmptyCalc.BitternessCallCount);
        Assert.Contains(DiagnosticCodes.OutOfRangeTemperature, emptyCalc.Diagnostics);
        Assert.Contains(DiagnosticCodes.MissingBoilGravity, emptyCalc.Diagnostics);
        Assert.DoesNotContain(emptyCalc.Assumptions, a => a.Key == "PreBoilVolumeMl");
        Assert.DoesNotContain(
            emptyCalc.Assumptions,
            a => a.Key == "YeastApparentAttenuationPercent"
        );
    }

    private sealed class SummaryErrorStubCalculator(params CalculationDiagnostic[] summaryErrors)
        : IBrewRecipeAndBatchCalculator
    {
        private readonly BrewRecipeAndBatchCalculator inner = new();

        public int SummaryCallCount { get; private set; }

        public CalculationResult<BatchRecalculationData> RecalculateBatchForGrainBillChange(
            BatchRecalculationRequest request
        ) => this.inner.RecalculateBatchForGrainBillChange(request);

        public CalculationResult<RecipeSummaryData> CalculateRecipeSummary(
            RecipeSummaryRequest request
        )
        {
            this.SummaryCallCount++;
            return new CalculationResult<RecipeSummaryData>(
                CalculationStatus.InvalidInput,
                Data: null,
                FormulasUsed: [],
                Assumptions: [],
                Errors: summaryErrors,
                MissingInputs: [],
                Warnings: []
            );
        }

        public CalculationResult<OriginalGravityData> CalculateOriginalGravity(
            OriginalGravityRequest request
        ) => throw new NotSupportedException();

        public CalculationResult<BitternessData> CalculateBitterness(BitternessRequest request) =>
            new(
                CalculationStatus.InvalidInput,
                Data: null,
                FormulasUsed: [],
                Assumptions: [],
                Errors: [],
                MissingInputs: [],
                Warnings: []
            );

        public CalculationResult<ColorData> CalculateColor(ColorRequest request) =>
            new(
                CalculationStatus.InvalidInput,
                Data: null,
                FormulasUsed: [],
                Assumptions: [],
                Errors: [],
                MissingInputs: [],
                Warnings: []
            );

        public CalculationResult<FermentationAndAlcoholData> CalculateFermentationAndAlcohol(
            FermentationAndAlcoholRequest request
        ) => throw new NotSupportedException();

        public CalculationResult<HopSubstitutionData> SubstituteHop(
            HopSubstitutionRequest request
        ) => throw new NotSupportedException();

        public CalculationResult<FermentableSubstitutionData> SubstituteFermentable(
            FermentableSubstitutionRequest request
        ) => throw new NotSupportedException();

        public CalculationResult<HopAgingData> CalculateAgedHopAlphaAcid(HopAgingRequest request) =>
            throw new NotSupportedException();

        public CalculationResult<RecipeScalingData> ScaleRecipe(RecipeScalingRequest request) =>
            throw new NotSupportedException();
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

    private static BrewSessionForecastUsageInput CreateHopUsage(Guid? planIngredientId = null) =>
        new(
            Guid.NewGuid(),
            Guid.NewGuid(),
            planIngredientId ?? Guid.NewGuid(),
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
        IReadOnlyList<BrewSessionForecastUsageInput> usages,
        decimal? yeastAttenuation,
        decimal? targetVolumeMl = 20000m,
        string? targetVolumeBasis = "IntoFermenter",
        string? planEfficiencyBasis = "IntoFermenter",
        decimal? planKettleLossMl = 1000m
    ) =>
        new(
            sessionId,
            "Brewing",
            planId,
            revId,
            "Forecast Inputs Plan",
            targetVolumeMl,
            targetVolumeBasis,
            TargetOgBrix: 12.0m,
            TargetFgBrix: 3.0m,
            TargetIbu: 30m,
            TargetColorEbc: 10m,
            TargetAbvPercent: 5.0m,
            PlanEfficiencyPercent: 75m,
            PlanEfficiencyBasis: planEfficiencyBasis,
            PlanKettleLossMl: planKettleLossMl,
            YeastApparentAttenuationPercent: yeastAttenuation,
            Usages: usages
        );

    private static BrewSessionAnalysisQueries CreateSut(
        Guid userId,
        SpyAnalysisReadRepo repo,
        IBrewRecipeAndBatchCalculator calculator,
        IBrewMeasurementCorrectionService? correctionService = null,
        bool canMutateDomain = false
    ) =>
        new(
            new QueryAccessService(new ActorFake(userId, canMutateDomain)),
            repo,
            calculator,
            correctionService
                ?? new BrewMeasurementCorrectionService(
                    new MeasurementCorrectionCalculator(),
                    new UnitConversionCalculator()
                )
        );

    private sealed class StubCorrectionService(BrewMeasurementCorrectionOutcome outcome)
        : IBrewMeasurementCorrectionService
    {
        public BrewMeasurementCorrectionOutcome ComputeCorrection(
            BrewMeasurementCorrectionInput target,
            BrewMeasurementCorrectionInput? selectedOg = null
        ) => outcome;
    }

    private sealed class ActorFake(Guid userId, bool canMutateDomain) : IApplicationActorContext
    {
        public Guid UserId { get; } = userId;
        public bool CanMutateDomain { get; } = canMutateDomain;
    }

    private sealed class SpyAnalysisReadRepo(BrewSessionForecastSourceContext source)
        : IBrewSessionAnalysisReadRepository
    {
        public int LoadCallCount { get; private set; }

        public Task<QueryResult<BrewSessionForecastSourceContext>> LoadForecastSourceAsync(
            Guid requestedOwnerId,
            Guid brewSessionId,
            bool includeArchived,
            CancellationToken cancellationToken = default
        )
        {
            this.LoadCallCount++;
            if (requestedOwnerId != ownerId)
            {
                return Task.FromResult(
                    QueryResult<BrewSessionForecastSourceContext>.Failure(
                        new QueryError(QueryFailureKind.NotFound, "BrewSessionId")
                    )
                );
            }

            return Task.FromResult(QueryResult<BrewSessionForecastSourceContext>.Success(source));
        }

        public Task<QueryResult<BrewSessionTimelinePage>> ListSessionTimelineAsync(
            Guid requestedOwnerId,
            BrewSessionTimelineQuery query,
            CancellationToken cancellationToken = default
        ) =>
            Task.FromResult(
                QueryResult<BrewSessionTimelinePage>.Success(
                    new BrewSessionTimelinePage(query.BrewSessionId, "Brewing", 0, false, [], [])
                )
            );
    }

    private sealed class NullDataDiagnosticStubCalculator : IBrewRecipeAndBatchCalculator
    {
        public CalculationResult<BatchRecalculationData> RecalculateBatchForGrainBillChange(
            BatchRecalculationRequest request
        ) =>
            new(
                CalculationStatus.InvalidInput,
                Data: null,
                FormulasUsed: [],
                Assumptions:
                [
                    new CalculationAssumption("BatchAssumption", "v1", AssumptionSource.Derived),
                ],
                Errors:
                [
                    new CalculationDiagnostic("ErrA", DiagnosticSeverity.Error, "f", "m"),
                    new CalculationDiagnostic("ErrA", DiagnosticSeverity.Error, "f", "dup"),
                ],
                MissingInputs:
                [
                    new CalculationDiagnostic("MissA", DiagnosticSeverity.MissingInput, "f", "m"),
                ],
                Warnings: [new CalculationDiagnostic("WarnA", DiagnosticSeverity.Warning, "f", "m")]
            );

        public CalculationResult<RecipeSummaryData> CalculateRecipeSummary(
            RecipeSummaryRequest request
        ) =>
            new(
                CalculationStatus.InvalidInput,
                Data: null,
                FormulasUsed: [],
                Assumptions:
                [
                    new CalculationAssumption(
                        "SummaryAssumption",
                        "v2",
                        AssumptionSource.ExplicitInput
                    ),
                ],
                Errors:
                [
                    new CalculationDiagnostic("ErrA", DiagnosticSeverity.Error, "f", "dup"),
                    new CalculationDiagnostic("ErrB", DiagnosticSeverity.Error, "f", "m"),
                ],
                MissingInputs:
                [
                    new CalculationDiagnostic("MissA", DiagnosticSeverity.MissingInput, "f", "dup"),
                    new CalculationDiagnostic("MissB", DiagnosticSeverity.MissingInput, "f", "m"),
                ],
                Warnings:
                [
                    new CalculationDiagnostic("WarnA", DiagnosticSeverity.Warning, "f", "dup"),
                    new CalculationDiagnostic("warnA", DiagnosticSeverity.Warning, "f", "case"),
                ]
            );

        public CalculationResult<OriginalGravityData> CalculateOriginalGravity(
            OriginalGravityRequest request
        ) => throw new NotSupportedException();

        public CalculationResult<BitternessData> CalculateBitterness(BitternessRequest request) =>
            new(
                CalculationStatus.InvalidInput,
                Data: null,
                FormulasUsed: [],
                Assumptions: [],
                Errors: [],
                MissingInputs: [],
                Warnings: []
            );

        public CalculationResult<ColorData> CalculateColor(ColorRequest request) =>
            new(
                CalculationStatus.InvalidInput,
                Data: null,
                FormulasUsed: [],
                Assumptions: [],
                Errors: [],
                MissingInputs: [],
                Warnings: []
            );

        public CalculationResult<FermentationAndAlcoholData> CalculateFermentationAndAlcohol(
            FermentationAndAlcoholRequest request
        ) => throw new NotSupportedException();

        public CalculationResult<HopSubstitutionData> SubstituteHop(
            HopSubstitutionRequest request
        ) => throw new NotSupportedException();

        public CalculationResult<FermentableSubstitutionData> SubstituteFermentable(
            FermentableSubstitutionRequest request
        ) => throw new NotSupportedException();

        public CalculationResult<HopAgingData> CalculateAgedHopAlphaAcid(HopAgingRequest request) =>
            throw new NotSupportedException();

        public CalculationResult<RecipeScalingData> ScaleRecipe(RecipeScalingRequest request) =>
            throw new NotSupportedException();
    }
}
