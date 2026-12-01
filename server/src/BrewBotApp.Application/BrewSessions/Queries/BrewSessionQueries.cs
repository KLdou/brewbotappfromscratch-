using BrewBotApp.Application.BrewSessions.Models.Queries;
using BrewBotApp.Application.BrewSessions.Models.Results;
using BrewBotApp.Application.Common.Identity;
using BrewBotApp.Application.Common.Queries;
using BrewBotApp.Application.Common.Validation;

namespace BrewBotApp.Application.BrewSessions.Queries;

public sealed class BrewSessionQueries : IBrewSessionQueries
{
    private static readonly string[] validStatuses =
    [
        "Brewing",
        "Fermenting",
        "Packaging",
        "Completed",
        "Cancelled",
    ];

    private readonly IBrewSessionRepository repository;
    private readonly IQueryAccessService accessService;
    private readonly IQueryRequestValidator requestValidator;

    public BrewSessionQueries(
        IBrewSessionRepository repository,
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

    public async Task<QueryResult<BrewSessionPage>> ListSessionsAsync(
        BrewSessionListQuery query,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();

        var access = this.accessService.CheckAccess(cancellationToken);
        if (access.Error is not null)
        {
            return QueryResult<BrewSessionPage>.Failure(access.Error);
        }

        if (query is null)
        {
            return QueryResult<BrewSessionPage>.Failure(
                new QueryError(QueryFailureKind.InvalidRequest, "query")
            );
        }

        if (query.BrewPlanId == Guid.Empty)
        {
            return QueryResult<BrewSessionPage>.Failure(
                new QueryError(QueryFailureKind.InvalidRequest, "BrewPlanId")
            );
        }

        var paginationError = this.requestValidator.ValidatePagination(query.Offset, query.Limit);
        if (paginationError is not null)
        {
            return QueryResult<BrewSessionPage>.Failure(paginationError);
        }

        string[]? normalizedStatuses = null;
        if (query.Statuses is { Count: > 0 })
        {
            if (query.Statuses.Count > validStatuses.Length)
            {
                return QueryResult<BrewSessionPage>.Failure(
                    new QueryError(QueryFailureKind.InvalidRequest, "Statuses")
                );
            }

            var canonicalStatuses = new List<string>(query.Statuses.Count);
            foreach (var status in query.Statuses)
            {
                if (string.IsNullOrWhiteSpace(status))
                {
                    return QueryResult<BrewSessionPage>.Failure(
                        new QueryError(QueryFailureKind.InvalidRequest, "Statuses")
                    );
                }

                var trimmed = status.Trim();
                var canonical = Array.Find(
                    validStatuses,
                    value => string.Equals(value, trimmed, StringComparison.OrdinalIgnoreCase)
                );
                if (canonical is null)
                {
                    return QueryResult<BrewSessionPage>.Failure(
                        new QueryError(QueryFailureKind.InvalidRequest, "Statuses")
                    );
                }

                if (!canonicalStatuses.Contains(canonical, StringComparer.Ordinal))
                {
                    canonicalStatuses.Add(canonical);
                }
            }

            normalizedStatuses = canonicalStatuses.ToArray();
        }

        var normalizedQuery = new BrewSessionListQuery(
            query.BrewPlanId,
            normalizedStatuses,
            query.IncludeArchived,
            query.Offset,
            query.Limit
        );

        return await this.repository.ListSessionsAsync(
            access.UserId,
            normalizedQuery,
            cancellationToken
        );
    }

    public async Task<QueryResult<BrewSessionDetails>> GetSessionAsync(
        BrewSessionDetailsQuery query,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();

        var access = this.accessService.CheckAccess(cancellationToken);
        if (access.Error is not null)
        {
            return QueryResult<BrewSessionDetails>.Failure(access.Error);
        }

        if (query is null)
        {
            return QueryResult<BrewSessionDetails>.Failure(
                new QueryError(QueryFailureKind.InvalidRequest, "query")
            );
        }

        if (query.BrewSessionId == Guid.Empty)
        {
            return QueryResult<BrewSessionDetails>.Failure(
                new QueryError(QueryFailureKind.InvalidRequest, "BrewSessionId")
            );
        }

        return await this.repository.GetSessionAsync(access.UserId, query, cancellationToken);
    }
}
