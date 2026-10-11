using BrewBotApp.Application.Common.Identity;
using BrewBotApp.Application.Common.Queries;
using BrewBotApp.Application.Inventory.Models.Filters;
using BrewBotApp.Application.Inventory.Models.Queries;
using BrewBotApp.Application.Inventory.Models.Results;
using BrewBotApp.Application.Inventory.Validation;

namespace BrewBotApp.Application.Inventory.Packages;

public sealed class InventoryPackageQueries : IInventoryPackageQueries
{
    private readonly IInventoryRepository inventoryRepository;
    private readonly IApplicationActorContext actorContext;

    public InventoryPackageQueries(
        IInventoryRepository inventoryRepository,
        IApplicationActorContext actorContext
    )
    {
        this.inventoryRepository =
            inventoryRepository ?? throw new ArgumentNullException(nameof(inventoryRepository));
        this.actorContext = actorContext ?? throw new ArgumentNullException(nameof(actorContext));
    }

    public async Task<QueryResult<InventoryPackagePage>> ListPackagesAsync(
        InventoryPackageFilter query,
        CancellationToken cancellationToken = default
    )
    {
        var access = this.CheckAccess(cancellationToken);
        if (access.Error is not null)
        {
            return QueryResult<InventoryPackagePage>.Failure(access.Error);
        }

        var (querySnapshot, validation) = ValidateListPackagesQuery(query);
        if (validation is not null)
        {
            return QueryResult<InventoryPackagePage>.Failure(validation);
        }

        var totalRows = await this.inventoryRepository.CountPackagesAsync(
            access.UserId,
            querySnapshot!,
            cancellationToken
        );

        var items = await this.inventoryRepository.ListPackagesAsync(
            access.UserId,
            querySnapshot!,
            cancellationToken
        );

        var hasMore = (long)querySnapshot!.Offset + items.Count < totalRows;
        return QueryResult<InventoryPackagePage>.Success(
            new InventoryPackagePage(items, querySnapshot, totalRows, hasMore)
        );
    }

    public async Task<QueryResult<InventoryPackageDetails>> GetPackageAsync(
        InventoryPackageQuery query,
        CancellationToken cancellationToken = default
    )
    {
        var access = this.CheckAccess(cancellationToken);
        if (access.Error is not null)
        {
            return QueryResult<InventoryPackageDetails>.Failure(access.Error);
        }

        var validation = ValidateGetPackageQuery(query);
        if (validation is not null)
        {
            return QueryResult<InventoryPackageDetails>.Failure(validation);
        }

        var package = await this.inventoryRepository.GetPackageAsync(
            access.UserId,
            query!.PackageId,
            query.IncludeArchived,
            cancellationToken
        );

        if (package is null)
        {
            return QueryResult<InventoryPackageDetails>.Failure(
                new QueryError(QueryFailureKind.NotFound)
            );
        }

        return QueryResult<InventoryPackageDetails>.Success(package);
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

    private static (InventoryPackageFilter? Snapshot, QueryError? Error) ValidateListPackagesQuery(
        InventoryPackageFilter? query
    )
    {
        if (query is null)
        {
            return (null, new QueryError(QueryFailureKind.InvalidRequest, "query"));
        }

        if (query.Ingredients is not null)
        {
            if (query.Ingredients.Count > InventoryIngredientSelectionValidation.MaxSelections)
            {
                return (
                    null,
                    new QueryError(QueryFailureKind.InvalidRequest, nameof(query.Ingredients))
                );
            }

            var snapshot = query.Ingredients.ToArray();
            var selectionError = InventoryIngredientSelectionValidation.Validate(snapshot);
            if (selectionError is not null)
            {
                return (null, selectionError);
            }

            query = query with { Ingredients = snapshot };
        }

        if (query.Offset < 0)
        {
            return (null, new QueryError(QueryFailureKind.InvalidRequest, nameof(query.Offset)));
        }

        if (query.Limit is < 1 or > 200)
        {
            return (null, new QueryError(QueryFailureKind.InvalidRequest, nameof(query.Limit)));
        }

        return (query, null);
    }

    private static QueryError? ValidateGetPackageQuery(InventoryPackageQuery? query)
    {
        if (query is null)
        {
            return new QueryError(QueryFailureKind.InvalidRequest, "query");
        }

        if (query.PackageId == Guid.Empty)
        {
            return new QueryError(QueryFailureKind.InvalidRequest, nameof(query.PackageId));
        }

        return null;
    }
}
