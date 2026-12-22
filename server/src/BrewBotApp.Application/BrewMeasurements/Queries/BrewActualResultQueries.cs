using BrewBotApp.Application.BrewMeasurements.Models.Queries;
using BrewBotApp.Application.BrewMeasurements.Models.Results;
using BrewBotApp.Application.Common.Identity;
using BrewBotApp.Application.Common.Queries;
using BrewBotApp.Application.Common.Validation;

namespace BrewBotApp.Application.BrewMeasurements.Queries;

public sealed class BrewActualResultQueries : IBrewActualResultQueries
{
    private readonly IBrewActualResultReadRepository repository;
    private readonly IQueryAccessService accessService;
    private readonly IQueryRequestValidator requestValidator;

    public BrewActualResultQueries(
        IBrewActualResultReadRepository repository,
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

    public async Task<QueryResult<BrewActualResultCurrent>> GetCurrentAsync(
        BrewActualResultCurrentQuery query,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();

        var access = this.accessService.CheckAccess(cancellationToken);
        if (access.Error is not null)
        {
            return QueryResult<BrewActualResultCurrent>.Failure(access.Error);
        }

        if (query is null)
        {
            return QueryResult<BrewActualResultCurrent>.Failure(
                new QueryError(QueryFailureKind.InvalidRequest, "query")
            );
        }

        if (query.BrewSessionId == Guid.Empty)
        {
            return QueryResult<BrewActualResultCurrent>.Failure(
                new QueryError(QueryFailureKind.InvalidRequest, "BrewSessionId")
            );
        }

        return await this.repository.GetCurrentAsync(access.UserId, query, cancellationToken);
    }

    public async Task<QueryResult<BrewActualResultPage>> ListHistoryAsync(
        BrewActualResultHistoryQuery query,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();

        var access = this.accessService.CheckAccess(cancellationToken);
        if (access.Error is not null)
        {
            return QueryResult<BrewActualResultPage>.Failure(access.Error);
        }

        if (query is null)
        {
            return QueryResult<BrewActualResultPage>.Failure(
                new QueryError(QueryFailureKind.InvalidRequest, "query")
            );
        }

        if (query.BrewSessionId == Guid.Empty)
        {
            return QueryResult<BrewActualResultPage>.Failure(
                new QueryError(QueryFailureKind.InvalidRequest, "BrewSessionId")
            );
        }

        var paginationError = this.requestValidator.ValidatePagination(query.Offset, query.Limit);
        if (paginationError is not null)
        {
            return QueryResult<BrewActualResultPage>.Failure(paginationError);
        }

        return await this.repository.ListHistoryAsync(access.UserId, query, cancellationToken);
    }

    public async Task<QueryResult<BrewActualResultDetails>> GetDetailsAsync(
        BrewActualResultDetailsQuery query,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();

        var access = this.accessService.CheckAccess(cancellationToken);
        if (access.Error is not null)
        {
            return QueryResult<BrewActualResultDetails>.Failure(access.Error);
        }

        if (query is null)
        {
            return QueryResult<BrewActualResultDetails>.Failure(
                new QueryError(QueryFailureKind.InvalidRequest, "query")
            );
        }

        if (query.BrewSessionId == Guid.Empty)
        {
            return QueryResult<BrewActualResultDetails>.Failure(
                new QueryError(QueryFailureKind.InvalidRequest, "BrewSessionId")
            );
        }

        if (query.CalculationId == Guid.Empty)
        {
            return QueryResult<BrewActualResultDetails>.Failure(
                new QueryError(QueryFailureKind.InvalidRequest, "CalculationId")
            );
        }

        return await this.repository.GetDetailsAsync(access.UserId, query, cancellationToken);
    }
}
