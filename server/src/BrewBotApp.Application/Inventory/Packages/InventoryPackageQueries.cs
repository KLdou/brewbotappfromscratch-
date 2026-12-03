using BrewBotApp.Application.Common.Identity;
using BrewBotApp.Application.Common.Queries;
using BrewBotApp.Application.Common.Validation;
using BrewBotApp.Application.Inventory.Models.Filters;
using BrewBotApp.Application.Inventory.Models.Queries;
using BrewBotApp.Application.Inventory.Models.Results;

namespace BrewBotApp.Application.Inventory.Packages;

public sealed class InventoryPackageQueries : IInventoryPackageQueries
{
    private readonly IInventoryRepository inventoryRepository;
    private readonly IQueryAccessService accessService;
    private readonly IQueryRequestValidator requestValidator;

    public InventoryPackageQueries(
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

    public async Task<QueryResult<InventoryPackagePage>> ListPackagesAsync(
        InventoryPackageFilter query,
        CancellationToken cancellationToken = default
    )
    {
        var access = this.accessService.CheckAccess(cancellationToken);
        if (access.Error is not null)
        {
            return QueryResult<InventoryPackagePage>.Failure(access.Error);
        }

        var (querySnapshot, validation) = this.ValidateListPackagesQuery(query);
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
        var access = this.accessService.CheckAccess(cancellationToken);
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

    public async Task<QueryResult<InventoryPackageHistoryPage>> ListPackageHistoryAsync(
        InventoryPackageHistoryQuery query,
        CancellationToken cancellationToken = default
    )
    {
        var access = this.accessService.CheckAccess(cancellationToken);
        if (access.Error is not null)
        {
            return QueryResult<InventoryPackageHistoryPage>.Failure(access.Error);
        }

        var validation = this.ValidateListPackageHistoryQuery(query);
        if (validation is not null)
        {
            return QueryResult<InventoryPackageHistoryPage>.Failure(validation);
        }

        var page = await this.inventoryRepository.GetPackageHistoryAsync(
            access.UserId,
            query!,
            cancellationToken
        );

        if (page is null)
        {
            return QueryResult<InventoryPackageHistoryPage>.Failure(
                new QueryError(QueryFailureKind.NotFound)
            );
        }

        return QueryResult<InventoryPackageHistoryPage>.Success(page);
    }

    private (InventoryPackageFilter? Snapshot, QueryError? Error) ValidateListPackagesQuery(
        InventoryPackageFilter? query
    )
    {
        if (query is null)
        {
            return (null, new QueryError(QueryFailureKind.InvalidRequest, "query"));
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

    private QueryError? ValidateListPackageHistoryQuery(InventoryPackageHistoryQuery? query)
    {
        if (query is null)
        {
            return new QueryError(QueryFailureKind.InvalidRequest, "query");
        }

        if (query.PackageId == Guid.Empty)
        {
            return new QueryError(QueryFailureKind.InvalidRequest, nameof(query.PackageId));
        }

        return this.requestValidator.ValidatePagination(query.Offset, query.Limit);
    }
}
