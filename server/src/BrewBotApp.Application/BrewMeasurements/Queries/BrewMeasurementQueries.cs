using BrewBotApp.Application.BrewMeasurements.Models.Queries;
using BrewBotApp.Application.BrewMeasurements.Models.Results;
using BrewBotApp.Application.Common.Identity;
using BrewBotApp.Application.Common.Queries;
using BrewBotApp.Application.Common.Validation;

namespace BrewBotApp.Application.BrewMeasurements.Queries;

public sealed class BrewMeasurementQueries : IBrewMeasurementQueries
{
    private static readonly string[] validKinds =
    [
        "Density",
        "PH",
        "Temperature",
        "Volume",
        "Other",
    ];

    private static readonly string[] validStages =
    [
        "Mash",
        "PreBoil",
        "Boil",
        "PostBoil",
        "IntoFermenter",
        "Fermentation",
        "Packaging",
        "Other",
        "Unknown",
    ];

    private readonly IBrewMeasurementRepository repository;
    private readonly IQueryAccessService accessService;
    private readonly IQueryRequestValidator requestValidator;

    public BrewMeasurementQueries(
        IBrewMeasurementRepository repository,
        IQueryAccessService accessService,
        IQueryRequestValidator requestValidator
    )
    {
        this.repository = repository ?? throw new ArgumentNullException(nameof(repository));
        this.accessService =
            accessService ?? throw new ArgumentNullException(nameof(accessService));
        this.requestValidator =
            requestValidator ?? throw new ArgumentNullException(nameof(requestValidator));
    }

    public async Task<QueryResult<BrewMeasurementPage>> ListMeasurementsAsync(
        BrewMeasurementListQuery query,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();

        var access = this.accessService.CheckAccess(cancellationToken);
        if (access.Error is not null)
        {
            return QueryResult<BrewMeasurementPage>.Failure(access.Error);
        }

        if (query is null)
        {
            return QueryResult<BrewMeasurementPage>.Failure(
                new QueryError(QueryFailureKind.InvalidRequest, "query")
            );
        }

        if (query.BrewSessionId == Guid.Empty)
        {
            return QueryResult<BrewMeasurementPage>.Failure(
                new QueryError(QueryFailureKind.InvalidRequest, "BrewSessionId")
            );
        }

        var paginationError = this.requestValidator.ValidatePagination(query.Offset, query.Limit);
        if (paginationError is not null)
        {
            return QueryResult<BrewMeasurementPage>.Failure(paginationError);
        }

        if (
            !TryNormalizeToken(
                query.Kind,
                validKinds,
                "Kind",
                out var normalizedKind,
                out var error
            )
        )
        {
            return QueryResult<BrewMeasurementPage>.Failure(error!);
        }

        if (
            !TryNormalizeToken(
                query.Stage,
                validStages,
                "Stage",
                out var normalizedStage,
                out error
            )
        )
        {
            return QueryResult<BrewMeasurementPage>.Failure(error!);
        }

        if (
            query.ObservedFrom is not null
            && query.ObservedThrough is not null
            && query.ObservedFrom.Value > query.ObservedThrough.Value
        )
        {
            return QueryResult<BrewMeasurementPage>.Failure(
                new QueryError(QueryFailureKind.InvalidRequest, "ObservedThrough")
            );
        }

        var normalizedQuery = new BrewMeasurementListQuery(
            query.BrewSessionId,
            normalizedKind,
            normalizedStage,
            query.ObservedFrom,
            query.ObservedThrough,
            query.IncludeArchived,
            query.Offset,
            query.Limit
        );

        return await this.repository.ListMeasurementsAsync(
            access.UserId,
            normalizedQuery,
            cancellationToken
        );
    }

    public async Task<QueryResult<BrewMeasurementDetails>> GetMeasurementAsync(
        BrewMeasurementDetailsQuery query,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();

        var access = this.accessService.CheckAccess(cancellationToken);
        if (access.Error is not null)
        {
            return QueryResult<BrewMeasurementDetails>.Failure(access.Error);
        }

        if (query is null)
        {
            return QueryResult<BrewMeasurementDetails>.Failure(
                new QueryError(QueryFailureKind.InvalidRequest, "query")
            );
        }

        if (query.BrewSessionId == Guid.Empty)
        {
            return QueryResult<BrewMeasurementDetails>.Failure(
                new QueryError(QueryFailureKind.InvalidRequest, "BrewSessionId")
            );
        }

        if (query.MeasurementId == Guid.Empty)
        {
            return QueryResult<BrewMeasurementDetails>.Failure(
                new QueryError(QueryFailureKind.InvalidRequest, "MeasurementId")
            );
        }

        return await this.repository.GetMeasurementAsync(access.UserId, query, cancellationToken);
    }

    private static bool TryNormalizeToken(
        string? rawValue,
        string[] validValues,
        string fieldName,
        out string? normalizedValue,
        out QueryError? error
    )
    {
        if (string.IsNullOrWhiteSpace(rawValue))
        {
            normalizedValue = null;
            error = null;
            return true;
        }

        var trimmed = rawValue.Trim();
        var canonical = Array.Find(
            validValues,
            value => string.Equals(value, trimmed, StringComparison.OrdinalIgnoreCase)
        );
        if (canonical is null)
        {
            normalizedValue = null;
            error = new QueryError(QueryFailureKind.InvalidRequest, fieldName);
            return false;
        }

        normalizedValue = canonical;
        error = null;
        return true;
    }
}
