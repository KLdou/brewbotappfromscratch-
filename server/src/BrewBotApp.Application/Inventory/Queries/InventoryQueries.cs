using BrewBotApp.Application.Canonical;
using BrewBotApp.Application.Common.Identity;
using BrewBotApp.Application.Common.Queries;
using BrewBotApp.Application.Inventory.Models.Filters;
using BrewBotApp.Application.Inventory.Models.Queries;
using BrewBotApp.Application.Inventory.Models.Results;

namespace BrewBotApp.Application.Inventory.Queries;

public sealed class InventoryQueries : IInventoryQueries
{
    private static readonly HashSet<string> allowedKinds = new(StringComparer.Ordinal)
    {
        "Malt",
        "Hop",
        "Yeast",
        "WaterAddition",
        "Adjunct",
        "FiningOrProcessingAid",
        "Other",
    };

    private readonly IInventoryRepository inventoryRepository;
    private readonly ICanonicalHierarchyRepository hierarchyRepository;
    private readonly IApplicationActorContext actorContext;

    public InventoryQueries(
        IInventoryRepository inventoryRepository,
        ICanonicalHierarchyRepository hierarchyRepository,
        IApplicationActorContext actorContext
    )
    {
        this.inventoryRepository =
            inventoryRepository ?? throw new ArgumentNullException(nameof(inventoryRepository));
        this.hierarchyRepository =
            hierarchyRepository ?? throw new ArgumentNullException(nameof(hierarchyRepository));
        this.actorContext = actorContext ?? throw new ArgumentNullException(nameof(actorContext));
    }

    public async Task<QueryResult<InventorySummaryPage<InventoryCommonBalance>>> GetCommonAsync(
        InventorySummaryQuery query,
        CancellationToken cancellationToken = default
    )
    {
        var access = CheckAccess(cancellationToken);
        if (access.Error is not null)
        {
            return QueryResult<InventorySummaryPage<InventoryCommonBalance>>.Failure(access.Error);
        }

        var validation = Validate(query, common: true);
        if (validation is not null)
        {
            return QueryResult<InventorySummaryPage<InventoryCommonBalance>>.Failure(validation);
        }

        var balances = await this.inventoryRepository.ListIngredientBalancesAsync(
            access.UserId,
            new InventoryBalanceFilter(
                IncludeArchived: query!.IncludeArchived,
                IncludeEmpty: query.IncludeEmpty
            ),
            cancellationToken
        );

        var mappedKinds = balances
            .Where(x => x.CanonicalIngredientId.HasValue)
            .Select(x => x.IngredientKind)
            .Where(x => x is not null)
            .Distinct(StringComparer.Ordinal)
            .Cast<string>()
            .ToArray();

        IReadOnlyList<CanonicalHierarchyNode> nodes = [];
        if (mappedKinds.Length != 0)
        {
            nodes = await this.hierarchyRepository.ListNodesAsync(mappedKinds, cancellationToken);
        }

        var hierarchy = nodes.ToDictionary(x => x.Id);
        var rootCache = new Dictionary<Guid, CanonicalHierarchyNode>();
        var grouped =
            new Dictionary<
                (string? Kind, Guid? RootId, string? RootName, string Unit, bool Unmapped),
                (decimal Amount, long Count)
            >();
        foreach (var balance in balances)
        {
            Guid? rootId = null;
            string? rootName = null;
            var unmapped = !balance.CanonicalIngredientId.HasValue;
            if (!unmapped)
            {
                var root = ResolveRoot(
                    balance.CanonicalIngredientId!.Value,
                    balance.IngredientKind,
                    hierarchy,
                    rootCache
                );
                if (root is null)
                {
                    return QueryResult<InventorySummaryPage<InventoryCommonBalance>>.Failure(
                        new QueryError(QueryFailureKind.InvalidData, "CanonicalHierarchy")
                    );
                }

                rootId = root.Id;
                rootName = root.Name;
            }

            var key = (balance.IngredientKind, rootId, rootName, balance.Unit, unmapped);
            var current = grouped.GetValueOrDefault(key);
            grouped[key] = (current.Amount + balance.Amount, current.Count + balance.PackageCount);
        }

        var ordered = grouped
            .Select(x => new InventoryCommonBalance(
                x.Key.Kind,
                x.Key.RootId,
                x.Key.RootName,
                x.Key.Unit,
                x.Value.Amount,
                x.Value.Count,
                x.Key.Unmapped
            ))
            .OrderBy(x => x.IngredientKind, StringComparer.Ordinal)
            .ThenBy(x => x.RootName, StringComparer.Ordinal)
            .ThenBy(x => x.RootIngredientId)
            .ThenBy(x => x.Unit, StringComparer.Ordinal)
            .ToArray();

        return QueryResult<InventorySummaryPage<InventoryCommonBalance>>.Success(
            Page(ordered, query!)
        );
    }

    public async Task<
        QueryResult<InventorySummaryPage<InventoryIngredientBalance>>
    > GetDetailedAsync(InventorySummaryQuery query, CancellationToken cancellationToken = default)
    {
        var access = CheckAccess(cancellationToken);
        if (access.Error is not null)
        {
            return QueryResult<InventorySummaryPage<InventoryIngredientBalance>>.Failure(
                access.Error
            );
        }

        var validation = Validate(query, common: false);
        if (validation is not null)
        {
            return QueryResult<InventorySummaryPage<InventoryIngredientBalance>>.Failure(
                validation
            );
        }

        var balances = await this.inventoryRepository.ListIngredientBalancesAsync(
            access.UserId,
            new InventoryBalanceFilter(
                query!.IngredientKind,
                query.CanonicalIngredientId,
                query.IncludeArchived,
                query.IncludeEmpty
            ),
            cancellationToken
        );
        var ordered = balances
            .OrderBy(x => x.IngredientKind, StringComparer.Ordinal)
            .ThenBy(x => x.Name, StringComparer.Ordinal)
            .ThenBy(x => x.CanonicalIngredientId)
            .ThenBy(x => x.InventoryItemId)
            .ThenBy(x => x.Unit, StringComparer.Ordinal)
            .ToArray();
        return QueryResult<InventorySummaryPage<InventoryIngredientBalance>>.Success(
            Page(ordered, query)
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

    private static QueryError? Validate(InventorySummaryQuery? query, bool common)
    {
        if (query is null)
        {
            return new QueryError(QueryFailureKind.InvalidRequest, "query");
        }

        if (
            query.IngredientKind is not null
            && (
                string.IsNullOrWhiteSpace(query.IngredientKind)
                || !allowedKinds.Contains(query.IngredientKind)
            )
        )
        {
            return new QueryError(QueryFailureKind.InvalidRequest, nameof(query.IngredientKind));
        }

        if (common && query.IngredientKind is not null)
        {
            return new QueryError(QueryFailureKind.InvalidRequest, nameof(query.IngredientKind));
        }

        if (query.CanonicalIngredientId == Guid.Empty)
        {
            return new QueryError(
                QueryFailureKind.InvalidRequest,
                nameof(query.CanonicalIngredientId)
            );
        }

        if (common && query.CanonicalIngredientId.HasValue)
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

    private static InventorySummaryPage<T> Page<T>(T[] ordered, InventorySummaryQuery query)
    {
        var items = ordered.Skip(query.Offset).Take(query.Limit).ToArray();
        return new InventorySummaryPage<T>(
            items,
            query,
            ordered.Length,
            (long)query.Offset + items.Length < ordered.Length
        );
    }

    private static CanonicalHierarchyNode? ResolveRoot(
        Guid ingredientId,
        string? expectedKind,
        IReadOnlyDictionary<Guid, CanonicalHierarchyNode> nodes,
        IDictionary<Guid, CanonicalHierarchyNode> rootCache
    )
    {
        if (rootCache.TryGetValue(ingredientId, out var cached))
        {
            return cached.Kind == expectedKind ? cached : null;
        }

        var path = new List<Guid>();
        var visited = new HashSet<Guid>();
        var currentId = ingredientId;
        while (true)
        {
            if (rootCache.TryGetValue(currentId, out cached))
            {
                if (cached.Kind != expectedKind)
                {
                    return null;
                }

                foreach (var id in path)
                {
                    rootCache[id] = cached;
                }

                return cached;
            }
            if (
                !visited.Add(currentId)
                || !nodes.TryGetValue(currentId, out var node)
                || node.Kind != expectedKind
            )
            {
                return null;
            }

            path.Add(currentId);
            if (!node.ParentId.HasValue)
            {
                foreach (var id in path)
                {
                    rootCache[id] = node;
                }

                return node;
            }
            currentId = node.ParentId.Value;
        }
    }
}
