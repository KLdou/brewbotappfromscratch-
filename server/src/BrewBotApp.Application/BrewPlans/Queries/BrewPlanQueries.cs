using BrewBotApp.Application.BrewPlans.Models.Queries;
using BrewBotApp.Application.BrewPlans.Models.Results;
using BrewBotApp.Application.Common.Identity;
using BrewBotApp.Application.Common.Queries;
using BrewBotApp.Application.Common.Validation;

namespace BrewBotApp.Application.BrewPlans.Queries;

public sealed class BrewPlanQueries : IBrewPlanQueries
{
    private static readonly string[] validStatuses =
    [
        "Draft",
        "Planned",
        "Started",
        "Cancelled",
        "Completed",
    ];

    private readonly IBrewPlanRepository repository;
    private readonly IQueryAccessService accessService;
    private readonly IQueryRequestValidator requestValidator;

    public BrewPlanQueries(
        IBrewPlanRepository repository,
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

    public async Task<QueryResult<BrewPlanPage>> ListPlansAsync(
        BrewPlanListQuery query,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();

        var access = this.accessService.CheckAccess(cancellationToken);
        if (access.Error is not null)
        {
            return QueryResult<BrewPlanPage>.Failure(access.Error);
        }

        if (query is null)
        {
            return QueryResult<BrewPlanPage>.Failure(
                new QueryError(QueryFailureKind.InvalidRequest, "query")
            );
        }

        var paginationError = this.requestValidator.ValidatePagination(query.Offset, query.Limit);
        if (paginationError is not null)
        {
            return QueryResult<BrewPlanPage>.Failure(paginationError);
        }

        string? normalizedText = null;
        if (query.Text is not null)
        {
            var trimmed = query.Text.Trim();
            if (trimmed.Contains('\0', StringComparison.Ordinal) || trimmed.Length > 200)
            {
                return QueryResult<BrewPlanPage>.Failure(
                    new QueryError(QueryFailureKind.InvalidRequest, "Text")
                );
            }

            normalizedText = trimmed.Length == 0 ? null : trimmed;
        }

        var normalizedStatuses = new List<string>();
        if (query.Statuses is { Count: > 0 })
        {
            if (query.Statuses.Count > 5)
            {
                return QueryResult<BrewPlanPage>.Failure(
                    new QueryError(QueryFailureKind.InvalidRequest, "Statuses")
                );
            }

            foreach (var status in query.Statuses)
            {
                if (string.IsNullOrWhiteSpace(status))
                {
                    return QueryResult<BrewPlanPage>.Failure(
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
                    return QueryResult<BrewPlanPage>.Failure(
                        new QueryError(QueryFailureKind.InvalidRequest, "Statuses")
                    );
                }

                if (!normalizedStatuses.Contains(canonical, StringComparer.Ordinal))
                {
                    normalizedStatuses.Add(canonical);
                }
            }
        }

        var normalizedQuery = new BrewPlanListQuery(
            normalizedText,
            normalizedStatuses.Count == 0 ? null : normalizedStatuses.ToArray(),
            query.IncludeArchived,
            query.Offset,
            query.Limit
        );

        return await this.repository.ListPlansAsync(
            access.UserId,
            normalizedQuery,
            cancellationToken
        );
    }

    public async Task<QueryResult<BrewPlanDetails>> GetPlanAsync(
        BrewPlanDetailsQuery query,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();

        var access = this.accessService.CheckAccess(cancellationToken);
        if (access.Error is not null)
        {
            return QueryResult<BrewPlanDetails>.Failure(access.Error);
        }

        if (query is null)
        {
            return QueryResult<BrewPlanDetails>.Failure(
                new QueryError(QueryFailureKind.InvalidRequest, "query")
            );
        }

        if (query.BrewPlanId == Guid.Empty)
        {
            return QueryResult<BrewPlanDetails>.Failure(
                new QueryError(QueryFailureKind.InvalidRequest, "BrewPlanId")
            );
        }

        if (query.RevisionId == Guid.Empty)
        {
            return QueryResult<BrewPlanDetails>.Failure(
                new QueryError(QueryFailureKind.InvalidRequest, "RevisionId")
            );
        }

        return await this.repository.GetPlanAsync(access.UserId, query, cancellationToken);
    }
}
