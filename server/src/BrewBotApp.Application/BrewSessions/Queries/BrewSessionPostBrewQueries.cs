using BrewBotApp.Application.BrewSessions.Models.Queries;
using BrewBotApp.Application.BrewSessions.Models.Results;
using BrewBotApp.Application.Common.Identity;
using BrewBotApp.Application.Common.Queries;

namespace BrewBotApp.Application.BrewSessions.Queries;

public sealed class BrewSessionPostBrewQueries : IBrewSessionPostBrewQueries
{
    private readonly IQueryAccessService queryAccessService;
    private readonly IBrewSessionPostBrewReadRepository readRepository;

    public BrewSessionPostBrewQueries(
        IQueryAccessService queryAccessService,
        IBrewSessionPostBrewReadRepository readRepository
    )
    {
        this.queryAccessService =
            queryAccessService ?? throw new ArgumentNullException(nameof(queryAccessService));
        this.readRepository =
            readRepository ?? throw new ArgumentNullException(nameof(readRepository));
    }

    public async Task<QueryResult<BrewSessionEquipmentUsesResult>> ListEquipmentUsesAsync(
        BrewSessionEquipmentUsesQuery query,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();

        var (ownerId, accessError) = this.queryAccessService.CheckAccess();
        if (accessError is not null)
        {
            return QueryResult<BrewSessionEquipmentUsesResult>.Failure(accessError);
        }

        if (query is null)
        {
            return QueryResult<BrewSessionEquipmentUsesResult>.Failure(
                new QueryError(QueryFailureKind.InvalidRequest, "query")
            );
        }

        if (query.BrewSessionId == Guid.Empty)
        {
            return QueryResult<BrewSessionEquipmentUsesResult>.Failure(
                new QueryError(QueryFailureKind.InvalidRequest, "BrewSessionId")
            );
        }

        return await this.readRepository.ListEquipmentUsesAsync(ownerId, query, cancellationToken);
    }

    public async Task<QueryResult<BrewSessionPackagingSummary>> ListPackagingEntriesAsync(
        BrewSessionPackagingQuery query,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();

        var (ownerId, accessError) = this.queryAccessService.CheckAccess();
        if (accessError is not null)
        {
            return QueryResult<BrewSessionPackagingSummary>.Failure(accessError);
        }

        if (query is null)
        {
            return QueryResult<BrewSessionPackagingSummary>.Failure(
                new QueryError(QueryFailureKind.InvalidRequest, "query")
            );
        }

        if (query.BrewSessionId == Guid.Empty)
        {
            return QueryResult<BrewSessionPackagingSummary>.Failure(
                new QueryError(QueryFailureKind.InvalidRequest, "BrewSessionId")
            );
        }

        return await this.readRepository.ListPackagingEntriesAsync(
            ownerId,
            query,
            cancellationToken
        );
    }
}
