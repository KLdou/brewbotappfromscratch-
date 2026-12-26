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
