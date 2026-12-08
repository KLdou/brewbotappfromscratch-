using BrewBotApp.Application.Canonical;
using BrewBotApp.Application.Canonical.Models.Queries;
using BrewBotApp.Application.Canonical.Models.Results;
using BrewBotApp.Application.Persistence;
using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Dictionary;
using Microsoft.EntityFrameworkCore;

namespace BrewBotApp.Infrastructure.Repositories;

public sealed class CanonicalIngredientCatalogRepository : ICanonicalIngredientCatalogRepository
{
    private static readonly IReadOnlyList<string> emptyAliases = Array.AsReadOnly(
        Array.Empty<string>()
    );

    private readonly IUnitOfWork unitOfWork;

    public CanonicalIngredientCatalogRepository(IUnitOfWork unitOfWork)
    {
        this.unitOfWork = unitOfWork ?? throw new ArgumentNullException(nameof(unitOfWork));
    }

    public async Task<CanonicalIngredientDetails?> GetDetailsAsync(
        Guid canonicalIngredientId,
        bool includeInactive,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (canonicalIngredientId == Guid.Empty)
        {
            throw new ArgumentException(
                "Canonical ingredient ID cannot be empty.",
                nameof(canonicalIngredientId)
            );
        }

        var rows = this.unitOfWork.GetTable<CanonicalIngredientRow>().AsNoTracking();
        var target = await rows.Where(x =>
                x.Id == canonicalIngredientId && (includeInactive || x.IsActive)
            )
            .Select(x => new
            {
                x.Id,
                x.CanonicalKey,
                x.Kind,
                x.ParentId,
                x.Name,
                x.Aliases,
                x.Description,
                x.IsActive,
                x.DefaultStockMode,
                x.CreatedAt,
                x.UpdatedAt,
                x.ConcurrencyVersion,
            })
            .SingleOrDefaultAsync(cancellationToken);

        if (target is null)
        {
            return null;
        }

        if (!target.ParentId.HasValue)
        {
            var directChildren = await rows.Where(x =>
                    x.ParentId == target.Id && x.Id != target.Id && (includeInactive || x.IsActive)
                )
                .OrderBy(x => x.Name)
                .ThenBy(x => x.Id)
                .Select(x => new CanonicalIngredientHierarchyNodeSummary(
                    x.Id,
                    x.CanonicalKey,
                    x.Kind,
                    x.Name,
                    x.IsActive
                ))
                .ToListAsync(cancellationToken);

            return new CanonicalIngredientDetails(
                target.Id,
                target.CanonicalKey,
                target.Kind,
                target.Name,
                CopyAliases(target.Aliases),
                target.Description,
                target.IsActive,
                target.DefaultStockMode,
                null,
                Array.Empty<CanonicalIngredientHierarchyNodeSummary>(),
                directChildren.AsReadOnly(),
                target.CreatedAt,
                target.UpdatedAt,
                target.ConcurrencyVersion
            );
        }

        var relatedNodes = await rows.Where(x => x.Kind == target.Kind || x.ParentId == target.Id)
            .OrderBy(x => x.Name)
            .ThenBy(x => x.Id)
            .Select(x => new HierarchyNodeRecord(
                x.Id,
                x.ParentId,
                x.CanonicalKey,
                x.Kind,
                x.Name,
                x.IsActive
            ))
            .ToListAsync(cancellationToken);

        var byId = relatedNodes.ToDictionary(n => n.Id);
        var ancestors = new List<CanonicalIngredientHierarchyNodeSummary>();
        var visited = new HashSet<Guid> { target.Id };
        var currentParentId = target.ParentId;

        while (currentParentId.HasValue && visited.Add(currentParentId.Value))
        {
            if (!byId.TryGetValue(currentParentId.Value, out var parentNode))
            {
                var lookupId = currentParentId.Value;
                parentNode = await rows.Where(x => x.Id == lookupId)
                    .Select(x => new HierarchyNodeRecord(
                        x.Id,
                        x.ParentId,
                        x.CanonicalKey,
                        x.Kind,
                        x.Name,
                        x.IsActive
                    ))
                    .SingleOrDefaultAsync(cancellationToken);
                if (parentNode is null)
                {
                    break;
                }
            }

            ancestors.Add(ToSummary(parentNode));
            currentParentId = parentNode.ParentId;
        }

        ancestors.Reverse();
        var parentSummary = ancestors.Count > 0 ? ancestors[^1] : null;

        var children = relatedNodes
            .Where(n =>
                n.ParentId == target.Id && n.Id != target.Id && (includeInactive || n.IsActive)
            )
            .Select(ToSummary)
            .ToList();

        return new CanonicalIngredientDetails(
            target.Id,
            target.CanonicalKey,
            target.Kind,
            target.Name,
            CopyAliases(target.Aliases),
            target.Description,
            target.IsActive,
            target.DefaultStockMode,
            parentSummary,
            ancestors.AsReadOnly(),
            children.AsReadOnly(),
            target.CreatedAt,
            target.UpdatedAt,
            target.ConcurrencyVersion
        );
    }

    public async Task<CanonicalIngredientBrowsePage> BrowseAsync(
        CanonicalIngredientBrowseQuery query,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(query);
        ArgumentOutOfRangeException.ThrowIfNegative(query.Offset);
        ArgumentOutOfRangeException.ThrowIfLessThan(query.Limit, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(query.Limit, 200);

        if (query.ParentId == Guid.Empty)
        {
            throw new ArgumentException("Parent ID cannot be empty.", nameof(query));
        }

        var ingredients = this.unitOfWork.GetTable<CanonicalIngredientRow>();
        var hasTags = query.TagKeys is { Count: > 0 };
        var tagLinks = hasTags ? this.unitOfWork.GetTable<CanonicalIngredientTagRow>() : null;
        var tags = hasTags ? this.unitOfWork.GetTable<IngredientTagRow>() : null;

        var filtered = BuildFilteredQuery(ingredients, tagLinks, tags, query);
        var totalRows = await filtered.CountAsync(cancellationToken);

        IReadOnlyList<CanonicalIngredientBrowseItem> items;
        if (totalRows == 0 || query.Offset >= totalRows)
        {
            items = Array.Empty<CanonicalIngredientBrowseItem>();
        }
        else
        {
            var rows = await ProjectBrowsePageRows(filtered, ingredients, query)
                .ToListAsync(cancellationToken);
            items = rows.Select(row => new CanonicalIngredientBrowseItem(
                    row.CanonicalIngredientId,
                    row.CanonicalKey,
                    row.Kind,
                    row.Name,
                    CopyAliases(row.Aliases),
                    row.ParentId,
                    row.ParentName,
                    row.IsActive,
                    row.DefaultStockMode
                ))
                .ToList()
                .AsReadOnly();
        }

        var hasMore = (long)query.Offset + items.Count < totalRows;
        return new CanonicalIngredientBrowsePage(query, items, totalRows, hasMore);
    }

    internal static IQueryable<BrowsePageProjection> BuildBrowsePageQueryable(
        BrewBotDbContext dbContext,
        CanonicalIngredientBrowseQuery query
    )
    {
        var ingredients = dbContext.Set<CanonicalIngredientRow>();
        var hasTags = query.TagKeys is { Count: > 0 };
        var filtered = BuildFilteredQuery(
            ingredients,
            hasTags ? dbContext.Set<CanonicalIngredientTagRow>() : null,
            hasTags ? dbContext.Set<IngredientTagRow>() : null,
            query
        );
        return ProjectBrowsePageRows(filtered, ingredients, query);
    }

    private static IQueryable<CanonicalIngredientRow> BuildFilteredQuery(
        IQueryable<CanonicalIngredientRow> ingredients,
        IQueryable<CanonicalIngredientTagRow>? tagLinks,
        IQueryable<IngredientTagRow>? tags,
        CanonicalIngredientBrowseQuery query
    )
    {
        var queryable = ingredients.AsNoTracking();

        if (!query.IncludeInactive)
        {
            queryable = queryable.Where(x => x.IsActive);
        }

        if (!string.IsNullOrEmpty(query.Kind))
        {
            var kind = query.Kind;
            queryable = queryable.Where(x => x.Kind == kind);
        }

        if (query.ParentId.HasValue)
        {
            var parentId = query.ParentId.Value;
            queryable = queryable.Where(x => x.ParentId == parentId);
        }

        if (query.TagKeys is { Count: > 0 })
        {
            var tagKeys = query.TagKeys;
            var activeTagLinks = tagLinks!;
            var activeTags = tags!;
            queryable = queryable.Where(x =>
                (
                    from link in activeTagLinks.AsNoTracking()
                    join tag in activeTags.AsNoTracking() on link.TagId equals tag.Id
                    where link.CanonicalIngredientId == x.Id && tagKeys.Contains(tag.Key)
                    select link.TagId
                ).Any()
            );
        }

        if (!string.IsNullOrEmpty(query.Text))
        {
            var pattern =
                "%"
                + query
                    .Text.Replace("!", "!!", StringComparison.Ordinal)
                    .Replace("%", "!%", StringComparison.Ordinal)
                    .Replace("_", "!_", StringComparison.Ordinal)
                + "%";
            queryable = queryable.Where(x =>
                EF.Functions.ILike(x.Name, pattern, "!")
                || EF.Functions.ILike(x.CanonicalKey, pattern, "!")
                || x.Aliases.Any(alias => EF.Functions.ILike(alias, pattern, "!"))
            );
        }

        return queryable;
    }

    private static IQueryable<BrowsePageProjection> ProjectBrowsePageRows(
        IQueryable<CanonicalIngredientRow> filtered,
        IQueryable<CanonicalIngredientRow> parents,
        CanonicalIngredientBrowseQuery query
    )
    {
        var paged = filtered
            .OrderBy(x => x.Name)
            .ThenBy(x => x.Id)
            .Skip(query.Offset)
            .Take(query.Limit);

        return from row in paged
            join parent in parents.AsNoTracking()
                on row.ParentId equals (Guid?)parent.Id
                into pGroup
            from p in pGroup.DefaultIfEmpty()
            orderby row.Name, row.Id
            select new BrowsePageProjection(
                row.Id,
                row.CanonicalKey,
                row.Kind,
                row.Name,
                row.Aliases,
                row.ParentId,
                p != null ? p.Name : null,
                row.IsActive,
                row.DefaultStockMode
            );
    }

    private static IReadOnlyList<string> CopyAliases(string[]? aliases) =>
        aliases is { Length: > 0 } ? Array.AsReadOnly((string[])aliases.Clone()) : emptyAliases;

    private static CanonicalIngredientHierarchyNodeSummary ToSummary(HierarchyNodeRecord node) =>
        new(node.Id, node.CanonicalKey, node.Kind, node.Name, node.IsActive);

    internal sealed record BrowsePageProjection(
        Guid CanonicalIngredientId,
        string CanonicalKey,
        string Kind,
        string Name,
        string[]? Aliases,
        Guid? ParentId,
        string? ParentName,
        bool IsActive,
        string DefaultStockMode
    );

    private sealed record HierarchyNodeRecord(
        Guid Id,
        Guid? ParentId,
        string CanonicalKey,
        string Kind,
        string Name,
        bool IsActive
    );
}
