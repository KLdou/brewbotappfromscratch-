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
        var repo = new SpyAnalysisReadRepo(CreateValidSource(planEfficiencyBasis: "IntoFermenter"));
        var spyCalc = new SpyRecipeCalculator();
        var sut = CreateSut(ownerId, repo, spyCalc);

        // Baseline unpadded call
        var baseline = await sut.ForecastActualCompositionAsync(
            new BrewSessionActualForecastQuery(
                sessionId,
                EfficiencyBasisOverride: "MashExtraction",
                IbuMethod: "Rager"
            )
        );
        Assert.True(baseline.IsSuccess);
        Assert.Equal(
            EfficiencyBasis.MashExtraction,
            spyCalc.LastBatchRecalcRequest!.EfficiencyBasis
        );
        Assert.Equal(EfficiencyBasis.MashExtraction, spyCalc.LastSummaryRequest!.EfficiencyBasis);
        Assert.Equal(IbuMethod.Rager, spyCalc.LastSummaryRequest.IbuMethod);
        Assert.Equal("MashExtraction", baseline.Value!.EffectiveEfficiencyBasis);
        Assert.Equal("Rager", baseline.Value.IbuMethod);

        // Padded with spaces and tabs -> must match baseline enums, DTO labels, and calculated values!
        var paddedQuery = new BrewSessionActualForecastQuery(
            sessionId,
            EfficiencyBasisOverride: " \tMashExtraction\t ",
            IbuMethod: "  Rager \t"
        );
        var padded = await sut.ForecastActualCompositionAsync(paddedQuery);
        Assert.True(padded.IsSuccess);
        Assert.Equal(
            EfficiencyBasis.MashExtraction,
            spyCalc.LastBatchRecalcRequest!.EfficiencyBasis
        );
        Assert.Equal(EfficiencyBasis.MashExtraction, spyCalc.LastSummaryRequest!.EfficiencyBasis);
        Assert.Equal(IbuMethod.Rager, spyCalc.LastSummaryRequest.IbuMethod);
        Assert.Equal("MashExtraction", padded.Value!.EffectiveEfficiencyBasis);
        Assert.Equal("Rager", padded.Value.IbuMethod);
        Assert.Equal(baseline.Value.TargetOgBrix, padded.Value.TargetOgBrix);
        Assert.Equal(baseline.Value.PredictedIbu, padded.Value.PredictedIbu);
        // Caller query object remains immutable
        Assert.Equal(" \tMashExtraction\t ", paddedQuery.EfficiencyBasisOverride);
        Assert.Equal("  Rager \t", paddedQuery.IbuMethod);

        // Independent overrides: padded IntoFermenter + null IbuMethod (defaults to Tinseth)
        var onlyEff = await sut.ForecastActualCompositionAsync(
            new BrewSessionActualForecastQuery(
                sessionId,
                EfficiencyBasisOverride: "\tIntoFermenter ",
                IbuMethod: null
            )
        );
        Assert.True(onlyEff.IsSuccess);
        Assert.Equal(
            EfficiencyBasis.IntoFermenter,
            spyCalc.LastBatchRecalcRequest!.EfficiencyBasis
        );
        Assert.Equal(EfficiencyBasis.IntoFermenter, spyCalc.LastSummaryRequest!.EfficiencyBasis);
        Assert.Equal(IbuMethod.Tinseth, spyCalc.LastSummaryRequest.IbuMethod);
        Assert.Equal("IntoFermenter", onlyEff.Value!.EffectiveEfficiencyBasis);
        Assert.Equal("Tinseth", onlyEff.Value.IbuMethod);

        // Independent overrides: null EfficiencyBasis (falls back to plan/default) + padded Tinseth
        var onlyIbu = await sut.ForecastActualCompositionAsync(
            new BrewSessionActualForecastQuery(
                sessionId,
                EfficiencyBasisOverride: null,
                IbuMethod: " Tinseth\t"
            )
        );
        Assert.True(onlyIbu.IsSuccess);
        Assert.Equal(
            EfficiencyBasis.IntoFermenter,
            spyCalc.LastBatchRecalcRequest!.EfficiencyBasis
        );
        Assert.Equal(EfficiencyBasis.IntoFermenter, spyCalc.LastSummaryRequest!.EfficiencyBasis);
        Assert.Equal(IbuMethod.Tinseth, spyCalc.LastSummaryRequest.IbuMethod);
        Assert.Equal("IntoFermenter", onlyIbu.Value!.EffectiveEfficiencyBasis);
        Assert.Equal("Tinseth", onlyIbu.Value.IbuMethod);
    }

    [Fact]
    public async Task Forecast_rejects_empty_whitespace_wrong_case_and_unsupported_tokens_before_repo_and_preserves_null_defaults()
    {
        var repo = new SpyAnalysisReadRepo(CreateValidSource(planEfficiencyBasis: null));
        var spyCalc = new SpyRecipeCalculator();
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

        // Null plan basis + null options fall back to IntoFermenter / Tinseth
        var defaults = await sut.ForecastActualCompositionAsync(
            new BrewSessionActualForecastQuery(sessionId)
        );
        Assert.True(defaults.IsSuccess);
        Assert.Equal(1, repo.LoadCallCount);
        Assert.Equal("IntoFermenter", defaults.Value!.EffectiveEfficiencyBasis);
        Assert.Equal("Tinseth", defaults.Value.IbuMethod);
        Assert.Equal(
            EfficiencyBasis.IntoFermenter,
            spyCalc.LastBatchRecalcRequest!.EfficiencyBasis
        );
        Assert.Equal(EfficiencyBasis.IntoFermenter, spyCalc.LastSummaryRequest!.EfficiencyBasis);
        Assert.Equal(IbuMethod.Tinseth, spyCalc.LastSummaryRequest.IbuMethod);

        // Empty usage branch with padded valid options returns canonical DTO labels
        var emptyRepo = new SpyAnalysisReadRepo(
            CreateValidSource(planEfficiencyBasis: null) with
            {
                Usages = [],
            }
        );
        var emptySut = CreateSut(ownerId, emptyRepo, new SpyRecipeCalculator());
        var emptyRes = await emptySut.ForecastActualCompositionAsync(
            new BrewSessionActualForecastQuery(
                sessionId,
                EfficiencyBasisOverride: " MashExtraction ",
                IbuMethod: " Rager "
            )
        );
        Assert.True(emptyRes.IsSuccess);
        Assert.Equal("MashExtraction", emptyRes.Value!.EffectiveEfficiencyBasis);
        Assert.Equal("Rager", emptyRes.Value.IbuMethod);
        Assert.Contains("NoActualIngredients", emptyRes.Value.Diagnostics);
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

    private sealed class SpyRecipeCalculator : IBrewRecipeAndBatchCalculator
    {
        private readonly BrewRecipeAndBatchCalculator inner = new();

        public BatchRecalculationRequest? LastBatchRecalcRequest { get; private set; }
        public RecipeSummaryRequest? LastSummaryRequest { get; private set; }

        public CalculationResult<OriginalGravityData> CalculateOriginalGravity(
            OriginalGravityRequest request
        ) => this.inner.CalculateOriginalGravity(request);

        public CalculationResult<BatchRecalculationData> RecalculateBatchForGrainBillChange(
            BatchRecalculationRequest request
        )
        {
            this.LastBatchRecalcRequest = request;
            return this.inner.RecalculateBatchForGrainBillChange(request);
        }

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
}
