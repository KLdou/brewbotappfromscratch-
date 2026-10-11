using BrewBotApp.Application.Canonical;
using BrewBotApp.Application.Common.Identity;
using BrewBotApp.Application.Common.Queries;
using BrewBotApp.Application.Inventory.Models.Filters;
using BrewBotApp.Application.Inventory.Models.Ingredients;
using BrewBotApp.Application.Inventory.Models.Queries;
using BrewBotApp.Application.Inventory.Models.Results;
using BrewBotApp.Application.Inventory.Validation;

namespace BrewBotApp.Application.Inventory.Queries;

public sealed class InventoryQueries : IInventoryQueries
{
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

    public async Task<QueryResult<InventoryCommonPage>> GetCommonAsync(
        InventoryCommonQuery query,
        CancellationToken cancellationToken = default
    )
    {
        var access = this.CheckAccess(cancellationToken);
        if (access.Error is not null)
        {
            return QueryResult<InventoryCommonPage>.Failure(access.Error);
        }

        var validation = ValidateCommon(query);
        if (validation is not null)
        {
            return QueryResult<InventoryCommonPage>.Failure(validation);
        }

        var balances = await this.inventoryRepository.ListIngredientBalancesAsync(
            access.UserId,
            new InventoryBalanceFilter(
                Ingredients: null,
                IncludeArchived: query!.IncludeArchived,
                IncludeEmpty: query.IncludeEmpty
            ),
            cancellationToken
        );

        var mappedKinds = balances
            .Where(x => x.Ingredient.CanonicalIngredientId.HasValue)
            .Select(x => x.Ingredient.IngredientKind)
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
            var unmapped = !balance.Ingredient.CanonicalIngredientId.HasValue;
            if (!unmapped)
            {
                var root = ResolveRoot(
                    balance.Ingredient.CanonicalIngredientId!.Value,
                    balance.Ingredient.IngredientKind,
                    hierarchy,
                    rootCache
                );
                if (root is null)
                {
                    return QueryResult<InventoryCommonPage>.Failure(
                        new QueryError(QueryFailureKind.InvalidData, "CanonicalHierarchy")
                    );
                }

                rootId = root.Id;
                rootName = root.Name;
            }

            var key = (balance.Ingredient.IngredientKind, rootId, rootName, balance.Unit, unmapped);
            var current = grouped.GetValueOrDefault(key);
            grouped[key] = (current.Amount + balance.Amount, current.Count + balance.PackageCount);
        }

        var ordered = grouped
            .Select(x => new InventoryCommonBalance(
                new InventoryIngredientReference(x.Key.Kind, x.Key.RootId),
                x.Key.RootName,
                x.Key.Unit,
                x.Value.Amount,
                x.Value.Count,
                x.Key.Unmapped
            ))
            .OrderBy(x => x.RootIngredient.IngredientKind, StringComparer.Ordinal)
            .ThenBy(x => x.RootName, StringComparer.Ordinal)
            .ThenBy(x => x.RootIngredient.CanonicalIngredientId)
            .ThenBy(x => x.Unit, StringComparer.Ordinal)
            .ToArray();

        var items = ordered.Skip(query!.Offset).Take(query.Limit).ToArray();
        return QueryResult<InventoryCommonPage>.Success(
            new InventoryCommonPage(
                items,
                query,
                ordered.Length,
                (long)query.Offset + items.Length < ordered.Length
            )
        );
    }

    public async Task<QueryResult<InventoryDetailedPage>> GetDetailedAsync(
        InventoryDetailedQuery query,
        CancellationToken cancellationToken = default
    )
    {
        var access = this.CheckAccess(cancellationToken);
        if (access.Error is not null)
        {
            return QueryResult<InventoryDetailedPage>.Failure(access.Error);
        }

        var (querySnapshot, validation) = ValidateDetailed(query);
        if (validation is not null)
        {
            return QueryResult<InventoryDetailedPage>.Failure(validation);
        }

        var balances = await this.inventoryRepository.ListIngredientBalancesAsync(
            access.UserId,
            new InventoryBalanceFilter(
                Ingredients: querySnapshot!.Ingredients,
                IncludeArchived: querySnapshot.IncludeArchived,
                IncludeEmpty: querySnapshot.IncludeEmpty
            ),
            cancellationToken
        );
        var ordered = balances
            .OrderBy(x => x.Ingredient.IngredientKind, StringComparer.Ordinal)
            .ThenBy(x => x.Name, StringComparer.Ordinal)
            .ThenBy(x => x.Ingredient.CanonicalIngredientId)
            .ThenBy(x => x.InventoryItemId)
            .ThenBy(x => x.Unit, StringComparer.Ordinal)
            .ToArray();

        var items = ordered.Skip(querySnapshot!.Offset).Take(querySnapshot.Limit).ToArray();
        return QueryResult<InventoryDetailedPage>.Success(
            new InventoryDetailedPage(
                items,
                querySnapshot,
                ordered.Length,
                (long)querySnapshot.Offset + items.Length < ordered.Length
            )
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

    private static QueryError? ValidateCommon(InventoryCommonQuery? query)
    {
        if (query is null)
        {
            return new QueryError(QueryFailureKind.InvalidRequest, "query");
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

    private static (InventoryDetailedQuery? Snapshot, QueryError? Error) ValidateDetailed(
        InventoryDetailedQuery? query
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
