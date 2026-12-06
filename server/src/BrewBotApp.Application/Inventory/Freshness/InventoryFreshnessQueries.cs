using BrewBotApp.Application.Common.Identity;
using BrewBotApp.Application.Common.Queries;
using BrewBotApp.Application.Common.Validation;
using BrewBotApp.Application.Inventory.Models.Filters;
using BrewBotApp.Application.Inventory.Models.Queries;
using BrewBotApp.Application.Inventory.Models.Results;

namespace BrewBotApp.Application.Inventory.Freshness;

public sealed class InventoryFreshnessQueries : IInventoryFreshnessQueries
{
    private const int maxExpiringWithinDays = 3650;

    private readonly IInventoryFreshnessRepository freshnessRepository;
    private readonly IQueryAccessService accessService;
    private readonly IQueryRequestValidator requestValidator;
    private readonly TimeProvider timeProvider;

    public InventoryFreshnessQueries(
        IInventoryFreshnessRepository freshnessRepository,
        IQueryAccessService accessService,
        IQueryRequestValidator requestValidator,
        TimeProvider timeProvider
    )
    {
        this.freshnessRepository =
            freshnessRepository ?? throw new ArgumentNullException(nameof(freshnessRepository));
        this.accessService =
            accessService ?? throw new ArgumentNullException(nameof(accessService));
        this.requestValidator =
            requestValidator ?? throw new ArgumentNullException(nameof(requestValidator));
        this.timeProvider = timeProvider ?? throw new ArgumentNullException(nameof(timeProvider));
    }

    public async Task<QueryResult<InventoryFreshnessPage>> ListFreshnessAlertsAsync(
        InventoryFreshnessQuery query,
        CancellationToken cancellationToken = default
    )
    {
        var access = this.accessService.CheckAccess(cancellationToken);
        if (access.Error is not null)
        {
            return QueryResult<InventoryFreshnessPage>.Failure(access.Error);
        }

        var (querySnapshot, validationError) = this.ValidateQuery(query);
        if (validationError is not null)
        {
            return QueryResult<InventoryFreshnessPage>.Failure(validationError);
        }

        DateOnly asOfDate;
        if (querySnapshot!.AsOfDate is DateOnly explicitAsOfDate)
        {
            asOfDate = explicitAsOfDate;
        }
        else
        {
            var timeZone = await this.freshnessRepository.GetOwnerTimeZoneAsync(
                access.UserId,
                cancellationToken
            );
            asOfDate = InventoryOwnerDateResolver.ResolveLocalDate(
                this.timeProvider.GetUtcNow(),
                timeZone
            );
        }

        var cutoffDate = InventoryOwnerDateResolver.AddDaysClamped(
            asOfDate,
            querySnapshot.ExpiringWithinDays
        );
        var filter = new InventoryFreshnessFilter(
            querySnapshot.Ingredients,
            asOfDate,
            cutoffDate,
            querySnapshot.IncludeExpired,
            querySnapshot.IncludeExpiringSoon,
            querySnapshot.IncludeOpen,
            querySnapshot.IncludeMilled,
            querySnapshot.IncludeEmpty,
            querySnapshot.IncludeArchived,
            querySnapshot.Offset,
            querySnapshot.Limit
        );

        var totalRows = await this.freshnessRepository.CountFreshnessAlertsAsync(
            access.UserId,
            filter,
            cancellationToken
        );

        if (querySnapshot.Offset >= totalRows)
        {
            return QueryResult<InventoryFreshnessPage>.Success(
                new InventoryFreshnessPage(
                    asOfDate,
                    querySnapshot.ExpiringWithinDays,
                    [],
                    querySnapshot,
                    totalRows,
                    false
                )
            );
        }

        var items = await this.freshnessRepository.ListFreshnessAlertsAsync(
            access.UserId,
            filter,
            cancellationToken
        );

        var hasMore = (long)querySnapshot.Offset + items.Count < totalRows;
        return QueryResult<InventoryFreshnessPage>.Success(
            new InventoryFreshnessPage(
                asOfDate,
                querySnapshot.ExpiringWithinDays,
                items,
                querySnapshot,
                totalRows,
                hasMore
            )
        );
    }

    private (InventoryFreshnessQuery? Snapshot, QueryError? Error) ValidateQuery(
        InventoryFreshnessQuery? query
    )
    {
        if (query is null)
        {
            return (null, new QueryError(QueryFailureKind.InvalidRequest, "query"));
        }

        var (ingredientsSnapshot, ingredientError) = this.requestValidator.SnapshotIngredients(
            query.Ingredients
        );
        if (ingredientError is not null)
        {
            return (null, ingredientError);
        }

        if (query.ExpiringWithinDays is < 0 or > maxExpiringWithinDays)
        {
            return (
                null,
                new QueryError(
                    QueryFailureKind.InvalidRequest,
                    nameof(InventoryFreshnessQuery.ExpiringWithinDays)
                )
            );
        }

        if (
            !query.IncludeExpired
            && !query.IncludeExpiringSoon
            && !query.IncludeOpen
            && !query.IncludeMilled
        )
        {
            return (null, new QueryError(QueryFailureKind.InvalidRequest, "query"));
        }

        var pagingError = this.requestValidator.ValidatePagination(query.Offset, query.Limit);
        if (pagingError is not null)
        {
            return (null, pagingError);
        }

        return (query with { Ingredients = ingredientsSnapshot }, null);
    }
}
