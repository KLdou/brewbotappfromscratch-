using BrewBotApp.Application.BrewMeasurements;
using BrewBotApp.Application.BrewMeasurements.Models.Results;
using BrewBotApp.Application.BrewSessions;
using BrewBotApp.Application.BrewSessions.Models.Queries;
using BrewBotApp.Application.BrewSessions.Models.Results;
using BrewBotApp.Application.BrewSessions.Queries;
using BrewBotApp.Application.Common.Identity;
using BrewBotApp.Application.Common.Queries;
using BrewBotApp.BrewingCalculations.Measurements;
using BrewBotApp.BrewingCalculations.Recipes;
using BrewBotApp.BrewingCalculations.Units;

namespace BrewBotApp.Application.Tests.BrewSessions;

public sealed class BrewSessionAnalysisQueriesTests
{
    private static readonly Guid ownerId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid sessionId = Guid.Parse("22222222-2222-2222-2222-222222222201");

    [Fact]
    public async Task Analysis_queries_allow_read_only_viewer_and_reject_empty_actor_or_invalid_paging()
    {
        var repo = new FakeAnalysisReadRepo();
        var viewer = CreateSut(ownerId, repo, canMutateDomain: false);
        var unauthed = CreateSut(Guid.Empty, repo);

        var unauthedRes = await unauthed.ListSessionTimelineAsync(
            new BrewSessionTimelineQuery(sessionId)
        );
        Assert.Equal(QueryFailureKind.AuthenticationRequired, unauthedRes.Error!.Kind);

        var badLimit = await viewer.ListSessionTimelineAsync(
            new BrewSessionTimelineQuery(sessionId, Limit: 201)
        );
        Assert.Equal(QueryFailureKind.InvalidRequest, badLimit.Error!.Kind);
        Assert.Equal("Limit", badLimit.Error.Field);

        var badNullChar = await viewer.ListSessionTimelineAsync(
            new BrewSessionTimelineQuery(sessionId, EventKinds: ["Step\0Started"])
        );
        Assert.Equal(QueryFailureKind.InvalidRequest, badNullChar.Error!.Kind);
        Assert.Equal("EventKinds", badNullChar.Error.Field);

        var okTimeline = await viewer.ListSessionTimelineAsync(
            new BrewSessionTimelineQuery(sessionId)
        );
        Assert.True(okTimeline.IsSuccess);

        var okForecast = await viewer.ForecastActualCompositionAsync(
            new BrewSessionActualForecastQuery(sessionId)
        );
        Assert.True(okForecast.IsSuccess);
        Assert.Equal(sessionId, okForecast.Value!.BrewSessionId);
    }

    [Fact]
    public async Task Forecast_requires_correction_service_and_invokes_it_without_selected_og_for_preboil_measurement()
    {
        var repo = new FakeAnalysisReadRepo();
        var access = new QueryAccessService(new ActorFake(ownerId, canMutateDomain: false));
        var calc = new BrewRecipeAndBatchCalculator();

        Assert.Throws<ArgumentNullException>(() =>
            new BrewSessionAnalysisQueries(access, repo, calc, null!)
        );

        var measId = Guid.NewGuid();
        var revId = Guid.NewGuid();
        var spyCorr = new SpyCorrectionService();
        var preBoilSource = CreateSourceWithPreBoilMeasurement(measId, revId);
        var sut = new BrewSessionAnalysisQueries(
            access,
            new FakeAnalysisReadRepo(preBoilSource),
            calc,
            spyCorr
        );

        var res = await sut.ForecastActualCompositionAsync(
            new BrewSessionActualForecastQuery(sessionId)
        );
        Assert.True(res.IsSuccess);
        Assert.Equal(1, spyCorr.CallCount);
        Assert.Equal(revId, spyCorr.LastTarget!.RevisionId);
        Assert.Null(spyCorr.LastSelectedOg);
        Assert.True(res.Value!.PredictedIbu is > 0m);
        Assert.False(res.Value.IsBitternessIncomplete);
    }

    [Fact]
    public async Task ForecastActualComposition_preserves_independent_moisture_deferred_provenance_and_color_only_adjunct()
    {
        var canonicalB = Guid.Parse("bbbbbbbb-6824-0000-0000-000000000001");
        var refB = Guid.Parse("bbbbbbbb-6824-0000-0000-000000000002");
        var measId = Guid.NewGuid();
        var revId = Guid.NewGuid();

        var baseMalt = new BrewSessionForecastUsageInput(
            Guid.NewGuid(),
            Guid.NewGuid(),
            Guid.NewGuid(),
            "Pilsner Malt",
            null,
            4000m,
            "g",
            "Malt",
            "Grain",
            null,
            4m,
            80m,
            "AsIs",
            null,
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
        var hop = new BrewSessionForecastUsageInput(
            Guid.NewGuid(),
            Guid.NewGuid(),
            Guid.NewGuid(),
            "Cascade",
            Guid.NewGuid(),
            25m,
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

        BrewSessionForecastSourceContext Build20LContext(
            IReadOnlyList<BrewSessionForecastUsageInput> usages,
            string effBasis = "IntoFermenter",
            decimal? kettleLossMl = 1000m
        ) =>
            CreateSourceWithPreBoilMeasurement(measId, revId) with
            {
                TargetVolumeMl = 20000m,
                TargetOgBrix = 12m,
                PlanEfficiencyPercent = 75m,
                PlanEfficiencyBasis = effBasis,
                PlanKettleLossMl = kettleLossMl,
                Usages = usages,
            };

        // 1. #68.2 via public query: observed moisture 100 matches NULL moisture with measured-gravity IBU preserved.
        var dryId = Guid.NewGuid();
        var dryNull = baseMalt with
        {
            UsageId = dryId,
            OriginalName = "Dry Malt",
            Amount = 100m,
            ColorEbc = 20m,
            ExtractPercent = 80m,
            ExtractBasis = "DryBasis",
            MoisturePercent = null,
            CurrentCanonicalIngredientId = canonicalB,
            ReferenceId = refB,
            ReferenceRevisionNumber = 2,
            ReferenceMoisturePercent = null,
        };
        var dry100 = dryNull with { MoisturePercent = 100m, ReferenceMoisturePercent = 4m };

        var resNull = await CreateSut(
                ownerId,
                new FakeAnalysisReadRepo(Build20LContext([baseMalt, dryNull, hop])),
                canMutateDomain: false
            )
            .ForecastActualCompositionAsync(new BrewSessionActualForecastQuery(sessionId));
        var res100 = await CreateSut(
                ownerId,
                new FakeAnalysisReadRepo(Build20LContext([baseMalt, dry100, hop])),
                canMutateDomain: false
            )
            .ForecastActualCompositionAsync(new BrewSessionActualForecastQuery(sessionId));

        Assert.True(resNull.IsSuccess && res100.IsSuccess);
        Assert.Equal(
            resNull.Value!.PredictedIntoFermenterMl,
            res100.Value!.PredictedIntoFermenterMl
        );
        Assert.Equal(resNull.Value.OgAtOriginalVolumeSg, res100.Value.OgAtOriginalVolumeSg);
        Assert.Equal(resNull.Value.PredictedColorEbc, res100.Value.PredictedColorEbc);
        Assert.Equal(resNull.Value.PredictedIbu, res100.Value.PredictedIbu);
        Assert.True(res100.Value.PredictedIbu is > 0m);
        Assert.False(res100.Value.IsBitternessIncomplete);
        Assert.Contains("MissingFermentableMoisture", res100.Value.Diagnostics);
        Assert.Equal([dryId], res100.Value.ExcludedUsageIds);
        Assert.DoesNotContain(res100.Value.Assumptions, a => a.Key == $"Moisture:{dryId}");

        // 2. #68.3 via public query: MashExtraction without loss suppresses unused reference color assumption.
        var lotExtractRefColor = baseMalt with
        {
            UsageId = Guid.NewGuid(),
            ColorEbc = null,
            CurrentCanonicalIngredientId = canonicalB,
            ReferenceId = refB,
            ReferenceRevisionNumber = 3,
            ReferenceColorEbc = 3.4m,
        };
        var resMashNoLoss = await CreateSut(
                ownerId,
                new FakeAnalysisReadRepo(
                    Build20LContext(
                        [lotExtractRefColor],
                        effBasis: "MashExtraction",
                        kettleLossMl: null
                    )
                ),
                canMutateDomain: false
            )
            .ForecastActualCompositionAsync(new BrewSessionActualForecastQuery(sessionId));
        Assert.True(resMashNoLoss.IsSuccess);
        Assert.True(resMashNoLoss.Value!.PredictedPostBoilMl is > 0m);
        Assert.Null(resMashNoLoss.Value.PredictedColorEbc);
        Assert.DoesNotContain(
            resMashNoLoss.Value.Assumptions,
            a => a.Source == "CanonicalReference"
        );

        // 3. #68.4 via public query: 500 g 250 EBC color-only Adjunct contributes independent color & exact provenance.
        var adjId = Guid.NewGuid();
        var colorOnlyAdjunct = new BrewSessionForecastUsageInput(
            adjId,
            Guid.NewGuid(),
            null,
            "Caramel Coloring",
            null,
            500m,
            "g",
            "Adjunct",
            null,
            null,
            ColorEbc: null,
            ExtractPercent: null,
            ExtractBasis: null,
            MoisturePercent: null,
            DensityGPerMl: null,
            ReferenceExtractPercent: null,
            ReferenceExtractBasis: null,
            ReferenceColorEbc: 250m,
            PlanStage: "Boil",
            PlannedDurationSeconds: 600,
            PlannedRelativeOffsetSeconds: null,
            PlannedWhirlpoolTemperatureC: null,
            PlannedTotalBoilDurationSeconds: 3600,
            CurrentCanonicalIngredientId: canonicalB,
            ReferenceId: refB,
            ReferenceRevisionNumber: 4,
            ReferenceMoisturePercent: null
        );
        var resBaseOnly = await CreateSut(
                ownerId,
                new FakeAnalysisReadRepo(Build20LContext([baseMalt])),
                canMutateDomain: false
            )
            .ForecastActualCompositionAsync(new BrewSessionActualForecastQuery(sessionId));
        var resWithAdj = await CreateSut(
                ownerId,
                new FakeAnalysisReadRepo(Build20LContext([baseMalt, colorOnlyAdjunct])),
                canMutateDomain: false
            )
            .ForecastActualCompositionAsync(new BrewSessionActualForecastQuery(sessionId));

        Assert.True(resBaseOnly.IsSuccess && resWithAdj.IsSuccess);
        Assert.Null(resWithAdj.Value!.PredictedIntoFermenterMl);
        Assert.Null(resWithAdj.Value.OgAtOriginalVolumeSg);
        Assert.Null(resWithAdj.Value.PredictedFgSg);
        Assert.Null(resWithAdj.Value.PredictedAbvPercent);
        Assert.True(resWithAdj.Value.PredictedColorEbc > resBaseOnly.Value!.PredictedColorEbc);
        Assert.Contains("MissingFermentableExtract", resWithAdj.Value.Diagnostics);
        Assert.Equal([adjId], resWithAdj.Value.ExcludedUsageIds);
        var adjColorA = Assert.Single(
            resWithAdj.Value.Assumptions,
            a => a.Key == $"Color:{adjId}" && a.Source == "CanonicalReference"
        );
        Assert.Equal("250 EBC", adjColorA.Value);
        Assert.DoesNotContain(resWithAdj.Value.Assumptions, a => a.Key == $"Extract:{adjId}");
    }

    private static BrewSessionForecastSourceContext CreateSourceWithPreBoilMeasurement(
        Guid measurementId,
        Guid revisionId
    ) =>
        new(
            sessionId,
            "Brewing",
            Guid.NewGuid(),
            Guid.NewGuid(),
            "Plan",
            20000m,
            "IntoFermenter",
            12m,
            3m,
            30m,
            10m,
            5m,
            75m,
            "IntoFermenter",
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
            ],
            SelectedPreBoilGravity: new BrewSessionForecastMeasurement(
                measurementId,
                revisionId,
                new BrewMeasurementCorrectionInput(
                    revisionId,
                    "Density",
                    1.045m,
                    "SG",
                    "Hydrometer",
                    "PreBoil",
                    "BeforeAlcohol",
                    TemperatureC: 20m,
                    InstrumentOffset: 0m,
                    InstrumentOffsetUnit: "SG",
                    CalibrationTemperatureC: 20m,
                    WortCorrectionFactor: null
                )
            )
        );

    private static BrewSessionAnalysisQueries CreateSut(
        Guid userId,
        FakeAnalysisReadRepo repo,
        bool canMutateDomain = true
    ) =>
        new(
            new QueryAccessService(new ActorFake(userId, canMutateDomain)),
            repo,
            new BrewRecipeAndBatchCalculator(),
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

    private sealed class SpyCorrectionService : IBrewMeasurementCorrectionService
    {
        private readonly BrewMeasurementCorrectionService inner = new(
            new MeasurementCorrectionCalculator(),
            new UnitConversionCalculator()
        );

        public int CallCount { get; private set; }
        public BrewMeasurementCorrectionInput? LastTarget { get; private set; }
        public BrewMeasurementCorrectionInput? LastSelectedOg { get; private set; }

        public BrewMeasurementCorrectionOutcome ComputeCorrection(
            BrewMeasurementCorrectionInput target,
            BrewMeasurementCorrectionInput? selectedOg = null
        )
        {
            this.CallCount++;
            this.LastTarget = target;
            this.LastSelectedOg = selectedOg;
            return this.inner.ComputeCorrection(target, selectedOg);
        }
    }

    private sealed class FakeAnalysisReadRepo(BrewSessionForecastSourceContext? source = null)
        : IBrewSessionAnalysisReadRepository
    {
        public Task<QueryResult<BrewSessionForecastSourceContext>> LoadForecastSourceAsync(
            Guid ownerId,
            Guid brewSessionId,
            bool includeArchived,
            CancellationToken cancellationToken = default
        ) =>
            Task.FromResult(
                QueryResult<BrewSessionForecastSourceContext>.Success(
                    source
                        ?? new BrewSessionForecastSourceContext(
                            brewSessionId,
                            "Brewing",
                            Guid.NewGuid(),
                            Guid.NewGuid(),
                            "Plan",
                            25000m,
                            "IntoFermenter",
                            12m,
                            3m,
                            30m,
                            10m,
                            5m,
                            75m,
                            "IntoFermenter",
                            1000m,
                            75m,
                            []
                        )
                )
            );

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
