using BrewBotApp.Application.BrewMeasurements;
using BrewBotApp.Application.BrewPlans;
using BrewBotApp.Application.BrewSessions.Models.Queries;
using BrewBotApp.Application.BrewSessions.Models.Results;
using BrewBotApp.Application.Common.Identity;
using BrewBotApp.Application.Common.Queries;
using BrewBotApp.BrewingCalculations.Recipes;

namespace BrewBotApp.Application.BrewSessions.Queries;

public sealed class BrewSessionAnalysisQueries : IBrewSessionAnalysisQueries
{
    private const int maxTimelineLimit = 200;

    private static readonly HashSet<string> allowedEfficiencyBases = new(StringComparer.Ordinal)
    {
        "IntoFermenter",
        "MashExtraction",
    };

    private static readonly HashSet<string> allowedIbuMethods = new(StringComparer.Ordinal)
    {
        "Tinseth",
        "Rager",
    };

    private readonly IQueryAccessService queryAccessService;
    private readonly IBrewSessionAnalysisReadRepository readRepository;
    private readonly IBrewRecipeAndBatchCalculator recipeCalculator;
    private readonly IBrewMeasurementCorrectionService measurementCorrectionService;

    public BrewSessionAnalysisQueries(
        IQueryAccessService queryAccessService,
        IBrewSessionAnalysisReadRepository readRepository,
        IBrewRecipeAndBatchCalculator recipeCalculator,
        IBrewMeasurementCorrectionService measurementCorrectionService
    )
    {
        this.queryAccessService =
            queryAccessService ?? throw new ArgumentNullException(nameof(queryAccessService));
        this.readRepository =
            readRepository ?? throw new ArgumentNullException(nameof(readRepository));
        this.recipeCalculator =
            recipeCalculator ?? throw new ArgumentNullException(nameof(recipeCalculator));
        this.measurementCorrectionService =
            measurementCorrectionService
            ?? throw new ArgumentNullException(nameof(measurementCorrectionService));
    }

    public async Task<QueryResult<BrewSessionActualForecast>> ForecastActualCompositionAsync(
        BrewSessionActualForecastQuery query,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();

        var (userId, accessError) = this.queryAccessService.CheckAccess(cancellationToken);
        if (accessError is not null)
        {
            return QueryResult<BrewSessionActualForecast>.Failure(accessError);
        }

        if (query is null)
        {
            return QueryResult<BrewSessionActualForecast>.Failure(
                new QueryError(QueryFailureKind.InvalidRequest, "query")
            );
        }

        if (query.BrewSessionId == Guid.Empty)
        {
            return QueryResult<BrewSessionActualForecast>.Failure(
                new QueryError(QueryFailureKind.InvalidRequest, "BrewSessionId")
            );
        }

        if (
            query.EfficiencyPercentOverride.HasValue
            && (
                query.EfficiencyPercentOverride.Value <= 0m
                || query.EfficiencyPercentOverride.Value > 100m
            )
        )
        {
            return QueryResult<BrewSessionActualForecast>.Failure(
                new QueryError(QueryFailureKind.InvalidRequest, "EfficiencyPercentOverride")
            );
        }

        string? normalizedEfficiencyBasis = null;
        if (query.EfficiencyBasisOverride is not null)
        {
            var trimmedBasis = query.EfficiencyBasisOverride.Trim();
            if (!allowedEfficiencyBases.Contains(trimmedBasis))
            {
                return QueryResult<BrewSessionActualForecast>.Failure(
                    new QueryError(QueryFailureKind.InvalidRequest, "EfficiencyBasisOverride")
                );
            }

            normalizedEfficiencyBasis = trimmedBasis;
        }

        if (query.KettleLossMlOverride is < 0m)
        {
            return QueryResult<BrewSessionActualForecast>.Failure(
                new QueryError(QueryFailureKind.InvalidRequest, "KettleLossMlOverride")
            );
        }

        string? normalizedIbuMethod = null;
        if (query.IbuMethod is not null)
        {
            var trimmedIbuMethod = query.IbuMethod.Trim();
            if (!allowedIbuMethods.Contains(trimmedIbuMethod))
            {
                return QueryResult<BrewSessionActualForecast>.Failure(
                    new QueryError(QueryFailureKind.InvalidRequest, "IbuMethod")
                );
            }

            normalizedIbuMethod = trimmedIbuMethod;
        }

        if (
            !BrewPlanValidation.TryNormalizeNumeric(
                query.PreBoilVolumeMl,
                "PreBoilVolumeMl",
                0.000001m,
                BrewPlanValidation.MaxNumeric18Scale6,
                out var normalizedPreBoilVolumeMl,
                out var numericError
            )
        )
        {
            return QueryResult<BrewSessionActualForecast>.Failure(
                new QueryError(
                    QueryFailureKind.InvalidRequest,
                    numericError?.Field ?? "PreBoilVolumeMl"
                )
            );
        }

        if (query.BoilGravitySg.HasValue && query.BoilGravityBrix.HasValue)
        {
            return QueryResult<BrewSessionActualForecast>.Failure(
                new QueryError(QueryFailureKind.InvalidRequest, "BoilGravityBrix")
            );
        }

        if (
            query.BoilGravitySg.HasValue
            && (query.BoilGravitySg.Value < 0.980m || query.BoilGravitySg.Value > 1.250m)
        )
        {
            return QueryResult<BrewSessionActualForecast>.Failure(
                new QueryError(QueryFailureKind.InvalidRequest, "BoilGravitySg")
            );
        }

        if (
            query.BoilGravityBrix.HasValue
            && (query.BoilGravityBrix.Value < -5m || query.BoilGravityBrix.Value > 50m)
        )
        {
            return QueryResult<BrewSessionActualForecast>.Failure(
                new QueryError(QueryFailureKind.InvalidRequest, "BoilGravityBrix")
            );
        }

        if (
            !BrewPlanValidation.TryNormalizeNumeric(
                query.YeastApparentAttenuationPercent,
                "YeastApparentAttenuationPercent",
                0m,
                110m,
                out var normalizedYeastAttenuationPercent,
                out numericError
            )
        )
        {
            return QueryResult<BrewSessionActualForecast>.Failure(
                new QueryError(
                    QueryFailureKind.InvalidRequest,
                    numericError?.Field ?? "YeastApparentAttenuationPercent"
                )
            );
        }

        var normalizedQuery = query with
        {
            EfficiencyBasisOverride = normalizedEfficiencyBasis,
            IbuMethod = normalizedIbuMethod,
            PreBoilVolumeMl = normalizedPreBoilVolumeMl,
            YeastApparentAttenuationPercent = normalizedYeastAttenuationPercent,
        };

        var sourceResult = await this.readRepository.LoadForecastSourceAsync(
            userId,
            normalizedQuery.BrewSessionId,
            normalizedQuery.IncludeArchived,
            cancellationToken
        );
        if (!sourceResult.IsSuccess)
        {
            return QueryResult<BrewSessionActualForecast>.Failure(sourceResult.Error!);
        }

        var forecast = BrewSessionActualForecastCalculator.Compute(
            sourceResult.Value!,
            normalizedQuery,
            this.recipeCalculator,
            this.measurementCorrectionService
        );
        return QueryResult<BrewSessionActualForecast>.Success(forecast);
    }

    public Task<QueryResult<BrewSessionTimelinePage>> ListSessionTimelineAsync(
        BrewSessionTimelineQuery query,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();

        var (userId, accessError) = this.queryAccessService.CheckAccess(cancellationToken);
        if (accessError is not null)
        {
            return Task.FromResult(QueryResult<BrewSessionTimelinePage>.Failure(accessError));
        }

        if (query is null)
        {
            return Task.FromResult(
                QueryResult<BrewSessionTimelinePage>.Failure(
                    new QueryError(QueryFailureKind.InvalidRequest, "query")
                )
            );
        }

        if (query.BrewSessionId == Guid.Empty)
        {
            return Task.FromResult(
                QueryResult<BrewSessionTimelinePage>.Failure(
                    new QueryError(QueryFailureKind.InvalidRequest, "BrewSessionId")
                )
            );
        }

        if (query.Offset < 0)
        {
            return Task.FromResult(
                QueryResult<BrewSessionTimelinePage>.Failure(
                    new QueryError(QueryFailureKind.InvalidRequest, "Offset")
                )
            );
        }

        if (query.Limit < 1 || query.Limit > maxTimelineLimit)
        {
            return Task.FromResult(
                QueryResult<BrewSessionTimelinePage>.Failure(
                    new QueryError(QueryFailureKind.InvalidRequest, "Limit")
                )
            );
        }

        if (query.UsageId == Guid.Empty)
        {
            return Task.FromResult(
                QueryResult<BrewSessionTimelinePage>.Failure(
                    new QueryError(QueryFailureKind.InvalidRequest, "UsageId")
                )
            );
        }

        if (query.StepId == Guid.Empty)
        {
            return Task.FromResult(
                QueryResult<BrewSessionTimelinePage>.Failure(
                    new QueryError(QueryFailureKind.InvalidRequest, "StepId")
                )
            );
        }

        if (query.EventKinds is not null)
        {
            foreach (var kind in query.EventKinds)
            {
                if (
                    string.IsNullOrWhiteSpace(kind) || kind.Contains('\0', StringComparison.Ordinal)
                )
                {
                    return Task.FromResult(
                        QueryResult<BrewSessionTimelinePage>.Failure(
                            new QueryError(QueryFailureKind.InvalidRequest, "EventKinds")
                        )
                    );
                }
            }
        }

        return this.readRepository.ListSessionTimelineAsync(userId, query, cancellationToken);
    }
}
