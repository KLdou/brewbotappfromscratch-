using BrewBotApp.Application.BrewSessions.Models.Queries;
using BrewBotApp.Application.BrewSessions.Models.Results;
using BrewBotApp.Application.Common.Identity;
using BrewBotApp.Application.Common.Queries;

namespace BrewBotApp.Application.BrewSessions.Queries;

public sealed class BrewSessionProgressQueries : IBrewSessionProgressQueries
{
    private readonly IBrewSessionProgressReadRepository readRepository;
    private readonly IQueryAccessService accessService;

    public BrewSessionProgressQueries(
        IBrewSessionProgressReadRepository readRepository,
        IQueryAccessService accessService
    )
    {
        this.readRepository =
            readRepository ?? throw new ArgumentNullException(nameof(readRepository));
        this.accessService =
            accessService ?? throw new ArgumentNullException(nameof(accessService));
    }

    public Task<QueryResult<BrewSessionProgress>> GetSessionProgressAsync(
        BrewSessionProgressQuery query,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();

        var access = this.accessService.CheckAccess(cancellationToken);
        if (access.Error is not null)
        {
            return Task.FromResult(QueryResult<BrewSessionProgress>.Failure(access.Error));
        }

        if (query is null)
        {
            return Task.FromResult(
                QueryResult<BrewSessionProgress>.Failure(
                    new QueryError(QueryFailureKind.InvalidRequest, "query")
                )
            );
        }

        if (query.BrewSessionId == Guid.Empty)
        {
            return Task.FromResult(
                QueryResult<BrewSessionProgress>.Failure(
                    new QueryError(QueryFailureKind.InvalidRequest, "BrewSessionId")
                )
            );
        }

        if (
            !BrewSessionValidation.TryNormalizeOptionalQueryTimestamp(
                query.AsOf,
                "AsOf",
                out var normalizedAsOf,
                out var asOfError
            )
        )
        {
            return Task.FromResult(QueryResult<BrewSessionProgress>.Failure(asOfError!));
        }

        var normalizedQuery = query with { AsOf = normalizedAsOf };

        return this.readRepository.GetSessionProgressAsync(
            access.UserId,
            normalizedQuery,
            cancellationToken
        );
    }
}
