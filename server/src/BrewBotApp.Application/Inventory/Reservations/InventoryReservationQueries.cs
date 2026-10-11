using BrewBotApp.Application.Common.Identity;
using BrewBotApp.Application.Common.Queries;
using BrewBotApp.Application.Inventory.Models.Filters;
using BrewBotApp.Application.Inventory.Models.Results;

namespace BrewBotApp.Application.Inventory.Reservations;

public sealed class InventoryReservationQueries : IInventoryReservationQueries
{
    private readonly IInventoryRepository inventoryRepository;
    private readonly IApplicationActorContext actorContext;

    public InventoryReservationQueries(
        IInventoryRepository inventoryRepository,
        IApplicationActorContext actorContext
    )
    {
        this.inventoryRepository =
            inventoryRepository ?? throw new ArgumentNullException(nameof(inventoryRepository));
        this.actorContext = actorContext ?? throw new ArgumentNullException(nameof(actorContext));
    }

    public async Task<QueryResult<InventoryReservationPage>> ListActiveReservationsAsync(
        InventoryReservationFilter query,
        CancellationToken cancellationToken = default
    )
    {
        var access = this.CheckAccess(cancellationToken);
        if (access.Error is not null)
        {
            return QueryResult<InventoryReservationPage>.Failure(access.Error);
        }

        var validation = ValidateReservationQuery(query);
        if (validation is not null)
        {
            return QueryResult<InventoryReservationPage>.Failure(validation);
        }

        var totalRows = await this.inventoryRepository.CountActiveReservationsAsync(
            access.UserId,
            query!,
            cancellationToken
        );

        var items = await this.inventoryRepository.ListActiveReservationsAsync(
            access.UserId,
            query!,
            cancellationToken
        );

        var hasMore = (long)query!.Offset + items.Count < totalRows;
        return QueryResult<InventoryReservationPage>.Success(
            new InventoryReservationPage(items, query, totalRows, hasMore)
        );
    }

    private (Guid UserId, QueryError? Error) CheckAccess(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var userId = this.actorContext.UserId;
        if (userId == Guid.Empty)
        {
            return (Guid.Empty, new QueryError(QueryFailureKind.AuthenticationRequired));
        }

        if (!this.actorContext.HasPermission(ApplicationPermission.InventoryRead))
        {
            return (Guid.Empty, new QueryError(QueryFailureKind.PermissionDenied));
        }

        return (userId, null);
    }

    private static QueryError? ValidateReservationQuery(InventoryReservationFilter? query)
    {
        if (query is null)
        {
            return new QueryError(QueryFailureKind.InvalidRequest, "query");
        }

        if (query.InventoryItemId == Guid.Empty)
        {
            return new QueryError(QueryFailureKind.InvalidRequest, nameof(query.InventoryItemId));
        }

        if (query.CanonicalIngredientId == Guid.Empty)
        {
            return new QueryError(
                QueryFailureKind.InvalidRequest,
                nameof(query.CanonicalIngredientId)
            );
        }

        if (query.Offset < 0)
        {
            return new QueryError(QueryFailureKind.InvalidRequest, nameof(query.Offset));
        }

        if (query.Limit is < 1 or > 200)
        {
            return new QueryError(QueryFailureKind.InvalidRequest, nameof(query.Limit));
        }

        return null;
    }
}
