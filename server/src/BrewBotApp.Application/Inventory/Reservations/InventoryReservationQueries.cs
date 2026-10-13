using BrewBotApp.Application.Common.Identity;
using BrewBotApp.Application.Common.Queries;
using BrewBotApp.Application.Common.Validation;
using BrewBotApp.Application.Inventory.Models.Filters;
using BrewBotApp.Application.Inventory.Models.Results;

namespace BrewBotApp.Application.Inventory.Reservations;

public sealed class InventoryReservationQueries : IInventoryReservationQueries
{
    private readonly IInventoryRepository inventoryRepository;
    private readonly IQueryAccessService accessService;
    private readonly IQueryRequestValidator requestValidator;

    public InventoryReservationQueries(
        IInventoryRepository inventoryRepository,
        IQueryAccessService accessService,
        IQueryRequestValidator requestValidator
    )
    {
        this.inventoryRepository =
            inventoryRepository ?? throw new ArgumentNullException(nameof(inventoryRepository));
        this.accessService =
            accessService ?? throw new ArgumentNullException(nameof(accessService));
        this.requestValidator =
            requestValidator ?? throw new ArgumentNullException(nameof(requestValidator));
    }

    public async Task<QueryResult<InventoryReservationPage>> ListActiveReservationsAsync(
        InventoryReservationFilter query,
        CancellationToken cancellationToken = default
    )
    {
        var access = this.accessService.CheckAccess(cancellationToken);
        if (access.Error is not null)
        {
            return QueryResult<InventoryReservationPage>.Failure(access.Error);
        }

        var (querySnapshot, validation) = this.ValidateReservationQuery(query);
        if (validation is not null)
        {
            return QueryResult<InventoryReservationPage>.Failure(validation);
        }

        var totalRows = await this.inventoryRepository.CountActiveReservationsAsync(
            access.UserId,
            querySnapshot!,
            cancellationToken
        );

        var items = await this.inventoryRepository.ListActiveReservationsAsync(
            access.UserId,
            querySnapshot!,
            cancellationToken
        );

        var hasMore = (long)querySnapshot!.Offset + items.Count < totalRows;
        return QueryResult<InventoryReservationPage>.Success(
            new InventoryReservationPage(items, querySnapshot, totalRows, hasMore)
        );
    }

    private (InventoryReservationFilter? Snapshot, QueryError? Error) ValidateReservationQuery(
        InventoryReservationFilter? query
    )
    {
        if (query is null)
        {
            return (null, new QueryError(QueryFailureKind.InvalidRequest, "query"));
        }

        if (query.InventoryItemId == Guid.Empty)
        {
            return (
                null,
                new QueryError(QueryFailureKind.InvalidRequest, nameof(query.InventoryItemId))
            );
        }

        var (snapshot, ingredientError) = this.requestValidator.SnapshotIngredients(
            query.Ingredients
        );
        if (ingredientError is not null)
        {
            return (null, ingredientError);
        }

        var pagingError = this.requestValidator.ValidatePagination(query.Offset, query.Limit);
        if (pagingError is not null)
        {
            return (null, pagingError);
        }

        return (query with { Ingredients = snapshot }, null);
    }
}
