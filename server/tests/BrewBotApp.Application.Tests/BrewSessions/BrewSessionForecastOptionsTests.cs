using BrewBotApp.Application.BrewMeasurements;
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

public sealed class BrewSessionForecastOptionsTests
{
    private static readonly Guid ownerId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid sessionId = Guid.Parse("22222222-2222-2222-2222-222222222201");

    [Fact]
    public async Task Forecast_normalizes_whitespace_padded_options_for_calculator_enums_and_canonical_dto_labels()
    {
        var source = CreateValidSource(planEfficiencyBasis: "IntoFermenter");
        var maltUsageId = source.Usages[0].UsageId;
        var hopUsageId = source.Usages[1].UsageId;

        // Baseline unpadded call
        var (baseline, baselineBatch, baselineSummary) = await ExecuteWithFreshSpyAsync(
            source,
            new BrewSessionActualForecastQuery(
                sessionId,
                EfficiencyBasisOverride: "MashExtraction",
                IbuMethod: "Rager"
            )
        );
        Assert.Equal(EfficiencyBasis.MashExtraction, baselineBatch.EfficiencyBasis);
        Assert.Equal(EfficiencyBasis.MashExtraction, baselineSummary.EfficiencyBasis);
        Assert.Equal(IbuMethod.Rager, baselineSummary.IbuMethod);
        Assert.Equal("MashExtraction", baseline.EffectiveEfficiencyBasis);
        Assert.Equal("Rager", baseline.IbuMethod);
        Assert.DoesNotContain(maltUsageId, baseline.ExcludedUsageIds);
        // Hop is excluded only because CreateValidSource omits boil gravity and pre-boil volume.
        Assert.Equal([hopUsageId], baseline.ExcludedUsageIds);
        Assert.Null(baseline.PredictedIbu);
        Assert.Equal(1, baseline.FermentableUsageCount);
        Assert.Equal(1, baseline.HopUsageCount);
        Assert.NotNull(baseline.PredictedIntoFermenterMl);

        // Padded with spaces and tabs -> must match baseline enums, DTO labels, and calculated values!
        var paddedQuery = new BrewSessionActualForecastQuery(
            sessionId,
            EfficiencyBasisOverride: " \tMashExtraction\t ",
            IbuMethod: "  Rager \t"
        );
        var (padded, paddedBatch, paddedSummary) = await ExecuteWithFreshSpyAsync(
            source,
            paddedQuery
        );
        Assert.Equal(EfficiencyBasis.MashExtraction, paddedBatch.EfficiencyBasis);
        Assert.Equal(EfficiencyBasis.MashExtraction, paddedSummary.EfficiencyBasis);
        Assert.Equal(IbuMethod.Rager, paddedSummary.IbuMethod);
        Assert.Equal("MashExtraction", padded.EffectiveEfficiencyBasis);
        Assert.Equal("Rager", padded.IbuMethod);
        Assert.DoesNotContain(maltUsageId, padded.ExcludedUsageIds);
        Assert.Equal([hopUsageId], padded.ExcludedUsageIds);
        Assert.Null(padded.PredictedIbu);
        Assert.Equal(1, padded.FermentableUsageCount);
        Assert.Equal(1, padded.HopUsageCount);
        Assert.NotNull(padded.PredictedIntoFermenterMl);
        Assert.Equal(baseline.PredictedIntoFermenterMl, padded.PredictedIntoFermenterMl);
        Assert.Equal(baseline.TargetOgBrix, padded.TargetOgBrix);
        // Caller query object remains immutable
        Assert.Equal(" \tMashExtraction\t ", paddedQuery.EfficiencyBasisOverride);
        Assert.Equal("  Rager \t", paddedQuery.IbuMethod);

        // Independent overrides: padded IntoFermenter + null IbuMethod (defaults to Tinseth)
        // Same valid source with 1000 ml kettle loss predicts 1000 ml MORE into fermenter than MashExtraction.
        var (onlyEff, onlyEffBatch, onlyEffSummary) = await ExecuteWithFreshSpyAsync(
            source,
            new BrewSessionActualForecastQuery(
                sessionId,
                EfficiencyBasisOverride: "\tIntoFermenter ",
                IbuMethod: null
            )
        );
        Assert.Equal(EfficiencyBasis.IntoFermenter, onlyEffBatch.EfficiencyBasis);
        Assert.Equal(EfficiencyBasis.IntoFermenter, onlyEffSummary.EfficiencyBasis);
        Assert.Equal(IbuMethod.Tinseth, onlyEffSummary.IbuMethod);
        Assert.Equal("IntoFermenter", onlyEff.EffectiveEfficiencyBasis);
        Assert.Equal("Tinseth", onlyEff.IbuMethod);
        Assert.DoesNotContain(maltUsageId, onlyEff.ExcludedUsageIds);
        Assert.NotNull(onlyEff.PredictedIntoFermenterMl);
        Assert.Equal(
            baseline.PredictedIntoFermenterMl!.Value + 1000m,
            onlyEff.PredictedIntoFermenterMl!.Value
        );

        // Independent overrides: null EfficiencyBasis (falls back to plan/default) + padded Tinseth
        var (onlyIbu, onlyIbuBatch, onlyIbuSummary) = await ExecuteWithFreshSpyAsync(
            source,
            new BrewSessionActualForecastQuery(
                sessionId,
                EfficiencyBasisOverride: null,
                IbuMethod: " Tinseth\t"
            )
        );
        Assert.Equal(EfficiencyBasis.IntoFermenter, onlyIbuBatch.EfficiencyBasis);
        Assert.Equal(EfficiencyBasis.IntoFermenter, onlyIbuSummary.EfficiencyBasis);
        Assert.Equal(IbuMethod.Tinseth, onlyIbuSummary.IbuMethod);
        Assert.Equal("IntoFermenter", onlyIbu.EffectiveEfficiencyBasis);
        Assert.Equal("Tinseth", onlyIbu.IbuMethod);
        Assert.DoesNotContain(maltUsageId, onlyIbu.ExcludedUsageIds);
        Assert.Equal(onlyEff.PredictedIntoFermenterMl, onlyIbu.PredictedIntoFermenterMl);
    }

    [Fact]
    public async Task Forecast_distinguishes_single_option_overrides_from_plan_defaults()
    {
        var intoFermenterPlan = CreateValidSource(planEfficiencyBasis: "IntoFermenter");
        var mashPlan = CreateValidSource(planEfficiencyBasis: "MashExtraction");
        var intoFermenterMaltId = intoFermenterPlan.Usages[0].UsageId;
        var mashMaltId = mashPlan.Usages[0].UsageId;

        // Plan IntoFermenter + padded MashExtraction only -> MashExtraction / Tinseth
        var (mashOverride, mashOverrideBatch, mashOverrideSummary) = await ExecuteWithFreshSpyAsync(
            intoFermenterPlan,
            new BrewSessionActualForecastQuery(
                sessionId,
                EfficiencyBasisOverride: " MashExtraction\t",
                IbuMethod: null
            )
        );
        Assert.Equal(EfficiencyBasis.MashExtraction, mashOverrideBatch.EfficiencyBasis);
        Assert.Equal(EfficiencyBasis.MashExtraction, mashOverrideSummary.EfficiencyBasis);
        Assert.Equal(IbuMethod.Tinseth, mashOverrideSummary.IbuMethod);
        Assert.Equal("MashExtraction", mashOverride.EffectiveEfficiencyBasis);
        Assert.Equal("Tinseth", mashOverride.IbuMethod);
        Assert.DoesNotContain(intoFermenterMaltId, mashOverride.ExcludedUsageIds);
        Assert.NotNull(mashOverride.PredictedIntoFermenterMl);

        // Plan MashExtraction + padded Rager only -> MashExtraction / Rager
        var (ragerOverride, ragerOverrideBatch, ragerOverrideSummary) =
            await ExecuteWithFreshSpyAsync(
                mashPlan,
                new BrewSessionActualForecastQuery(
                    sessionId,
                    EfficiencyBasisOverride: null,
                    IbuMethod: "\tRager "
                )
            );
        Assert.Equal(EfficiencyBasis.MashExtraction, ragerOverrideBatch.EfficiencyBasis);
        Assert.Equal(EfficiencyBasis.MashExtraction, ragerOverrideSummary.EfficiencyBasis);
        Assert.Equal(IbuMethod.Rager, ragerOverrideSummary.IbuMethod);
        Assert.Equal("MashExtraction", ragerOverride.EffectiveEfficiencyBasis);
        Assert.Equal("Rager", ragerOverride.IbuMethod);
        Assert.DoesNotContain(mashMaltId, ragerOverride.ExcludedUsageIds);
        Assert.Equal(mashOverride.PredictedIntoFermenterMl, ragerOverride.PredictedIntoFermenterMl);

        // Plan MashExtraction without overrides -> MashExtraction / Tinseth
        var (planDefault, planDefaultBatch, planDefaultSummary) = await ExecuteWithFreshSpyAsync(
            mashPlan,
            new BrewSessionActualForecastQuery(sessionId)
        );
        Assert.Equal(EfficiencyBasis.MashExtraction, planDefaultBatch.EfficiencyBasis);
        Assert.Equal(EfficiencyBasis.MashExtraction, planDefaultSummary.EfficiencyBasis);
        Assert.Equal(IbuMethod.Tinseth, planDefaultSummary.IbuMethod);
        Assert.Equal("MashExtraction", planDefault.EffectiveEfficiencyBasis);
        Assert.Equal("Tinseth", planDefault.IbuMethod);
        Assert.DoesNotContain(mashMaltId, planDefault.ExcludedUsageIds);
        Assert.Equal(mashOverride.PredictedIntoFermenterMl, planDefault.PredictedIntoFermenterMl);
    }

    [Fact]
    public async Task Forecast_rejects_empty_whitespace_wrong_case_and_unsupported_tokens_before_repo_and_preserves_null_defaults()
    {
        var repo = new SpyAnalysisReadRepo(CreateValidSource(planEfficiencyBasis: null));
        var spyCalc = new BrewSessionForecastCalculatorSpy();
        var sut = CreateSut(ownerId, repo, spyCalc);

        foreach (
            var badEff in new[]
            {
                "",
                "   ",
                "\t\n",
                "mashextraction",
                "Intofermenter",
                "Brewhouse",
            }
        )
        {
            var res = await sut.ForecastActualCompositionAsync(
                new BrewSessionActualForecastQuery(sessionId, EfficiencyBasisOverride: badEff)
            );
            Assert.False(res.IsSuccess, $"Expected rejection for EfficiencyBasis '{badEff}'");
            Assert.Equal(QueryFailureKind.InvalidRequest, res.Error!.Kind);
            Assert.Equal("EfficiencyBasisOverride", res.Error.Field);
        }

        foreach (var badIbu in new[] { "", "   ", "\t", "rager", "TINSETH", "Garetz" })
        {
            var res = await sut.ForecastActualCompositionAsync(
                new BrewSessionActualForecastQuery(sessionId, IbuMethod: badIbu)
            );
            Assert.False(res.IsSuccess, $"Expected rejection for IbuMethod '{badIbu}'");
            Assert.Equal(QueryFailureKind.InvalidRequest, res.Error!.Kind);
            Assert.Equal("IbuMethod", res.Error.Field);
        }

        Assert.Equal(0, repo.LoadCallCount);
        Assert.Equal(0, spyCalc.BatchCallCount);
        Assert.Equal(0, spyCalc.SummaryCallCount);

        // Null plan basis + null options fall back to IntoFermenter / Tinseth
        var defaults = await sut.ForecastActualCompositionAsync(
            new BrewSessionActualForecastQuery(sessionId)
        );
        Assert.True(defaults.IsSuccess);
        Assert.Equal(1, repo.LoadCallCount);
        var defaultBatch = Assert.Single(spyCalc.BatchRequests);
        var defaultSummary = Assert.Single(spyCalc.SummaryRequests);
        Assert.Equal("IntoFermenter", defaults.Value!.EffectiveEfficiencyBasis);
        Assert.Equal("Tinseth", defaults.Value.IbuMethod);
        Assert.Equal(EfficiencyBasis.IntoFermenter, defaultBatch.EfficiencyBasis);
        Assert.Equal(EfficiencyBasis.IntoFermenter, defaultSummary.EfficiencyBasis);
        Assert.Equal(IbuMethod.Tinseth, defaultSummary.IbuMethod);

        // Empty usage branch with padded valid options returns canonical DTO labels with zero calculator calls
        var emptyRepo = new SpyAnalysisReadRepo(
            CreateValidSource(planEfficiencyBasis: null) with
            {
                Usages = [],
            }
        );
        var emptySpy = new BrewSessionForecastCalculatorSpy();
        var emptySut = CreateSut(ownerId, emptyRepo, emptySpy);
        var emptyRes = await emptySut.ForecastActualCompositionAsync(
            new BrewSessionActualForecastQuery(
                sessionId,
                EfficiencyBasisOverride: " MashExtraction ",
                IbuMethod: " Rager "
            )
        );
        Assert.True(emptyRes.IsSuccess);
        Assert.Equal(0, emptySpy.BatchCallCount);
        Assert.Equal(0, emptySpy.SummaryCallCount);
        Assert.Equal("MashExtraction", emptyRes.Value!.EffectiveEfficiencyBasis);
        Assert.Equal("Rager", emptyRes.Value.IbuMethod);
        Assert.Contains("NoActualIngredients", emptyRes.Value.Diagnostics);
    }

    private static async Task<(
        BrewSessionActualForecast Result,
        BatchRecalculationRequest BatchRequest,
        RecipeSummaryRequest SummaryRequest
    )> ExecuteWithFreshSpyAsync(
        BrewSessionForecastSourceContext source,
        BrewSessionActualForecastQuery query
    )
    {
        var repo = new SpyAnalysisReadRepo(source);
        var spyCalc = new BrewSessionForecastCalculatorSpy();
        var sut = CreateSut(ownerId, repo, spyCalc);
        var res = await sut.ForecastActualCompositionAsync(query);
        Assert.True(res.IsSuccess, $"Unexpected error: {res.Error}");
        Assert.Equal(1, repo.LoadCallCount);
        var batchReq = Assert.Single(spyCalc.BatchRequests);
        var summaryReq = Assert.Single(spyCalc.SummaryRequests);
        return (res.Value!, batchReq, summaryReq);
    }

    private static BrewSessionForecastSourceContext CreateValidSource(
        string? planEfficiencyBasis
    ) =>
        new(
            sessionId,
            "Brewing",
            Guid.NewGuid(),
            Guid.NewGuid(),
            "Pale Ale Plan",
            20000m,
            "IntoFermenter",
            12m,
            3m,
            35m,
            10m,
            5m,
            75m,
            planEfficiencyBasis,
            1000m,
            75m,
            [
                new BrewSessionForecastUsageInput(
                    Guid.NewGuid(),
                    Guid.NewGuid(),
                    Guid.NewGuid(),
                    "Pilsner Malt",
                    Guid.NewGuid(),
                    4500m,
                    "g",
                    "Malt",
                    "Grain",
                    null,
                    3.5m,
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
                ),
                new BrewSessionForecastUsageInput(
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
                ),
            ]
        );

    private static BrewSessionAnalysisQueries CreateSut(
        Guid userId,
        SpyAnalysisReadRepo repo,
        IBrewRecipeAndBatchCalculator calculator,
        bool canMutateDomain = false
    ) =>
        new(
            new QueryAccessService(new ActorFake(userId, canMutateDomain)),
            repo,
            calculator,
            new BrewMeasurementCorrectionService(
                new MeasurementCorrectionCalculator(),
                new UnitConversionCalculator()
            )
        );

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
            Guid ownerId,
            Guid brewSessionId,
            bool includeArchived,
            CancellationToken cancellationToken = default
        )
        {
            this.LoadCallCount++;
            return Task.FromResult(QueryResult<BrewSessionForecastSourceContext>.Success(source));
        }

        public Task<QueryResult<BrewSessionTimelinePage>> ListSessionTimelineAsync(
            Guid ownerId,
            BrewSessionTimelineQuery query,
            CancellationToken cancellationToken = default
        ) =>
            Task.FromResult(
                QueryResult<BrewSessionTimelinePage>.Success(
                    new BrewSessionTimelinePage(query.BrewSessionId, "Brewing", 0, false, [], [])
                )
            );
    }
}
