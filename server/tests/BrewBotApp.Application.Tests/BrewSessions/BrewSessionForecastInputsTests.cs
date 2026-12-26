using System.Globalization;
using BrewBotApp.Application.BrewSessions;
using BrewBotApp.Application.BrewSessions.Models.Queries;
using BrewBotApp.Application.BrewSessions.Models.Results;
using BrewBotApp.Application.BrewSessions.Queries;
using BrewBotApp.Application.Common.Identity;
using BrewBotApp.Application.Common.Queries;
using BrewBotApp.BrewingCalculations.Common;
using BrewBotApp.BrewingCalculations.Recipes;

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
            var spyCalc = new SpyRecipeCalculator();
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
        var spyCalc = new SpyRecipeCalculator();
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
        var spyCalc = new SpyRecipeCalculator();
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
        var spyCalc = new SpyRecipeCalculator();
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
        var calc = new SpyRecipeCalculator();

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
        var viewerSut = CreateSut(ownerId, repo, calc, canMutateDomain: false);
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
        bool canMutateDomain = false
    ) => new(new QueryAccessService(new ActorFake(userId, canMutateDomain)), repo, calculator);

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
            throw new NotSupportedException();

        public CalculationResult<ColorData> CalculateColor(ColorRequest request) =>
            throw new NotSupportedException();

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
