using BrewBotApp.Application.Canonical;
using BrewBotApp.Application.Canonical.Models.Queries;
using BrewBotApp.Application.Canonical.Models.Results;
using BrewBotApp.Application.Persistence;
using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Dictionary;
using Microsoft.EntityFrameworkCore;

namespace BrewBotApp.Infrastructure.Repositories;

public sealed class BeerStyleReadRepository : IBeerStyleReadRepository
{
    private readonly IUnitOfWork unitOfWork;

    public BeerStyleReadRepository(IUnitOfWork unitOfWork)
    {
        this.unitOfWork = unitOfWork ?? throw new ArgumentNullException(nameof(unitOfWork));
    }

    public async Task<BeerStylePage> SearchStylesAsync(
        BeerStyleSearchQuery query,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(query);
        ArgumentOutOfRangeException.ThrowIfNegative(query.Offset);
        ArgumentOutOfRangeException.ThrowIfLessThan(query.Limit, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(query.Limit, 200);

        var filtered = BuildFilteredQuery(this.unitOfWork.GetTable<BeerStyleRow>(), query);
        var totalRows = await filtered.CountAsync(cancellationToken);

        IReadOnlyList<BeerStyleSummary> items;
        if (totalRows == 0 || query.Offset >= totalRows)
        {
            items = Array.Empty<BeerStyleSummary>();
        }
        else
        {
            items = (
                await ProjectSummaryPage(filtered, query).ToListAsync(cancellationToken)
            ).AsReadOnly();
        }

        var hasMore = (long)query.Offset + items.Count < totalRows;
        return new BeerStylePage(query, items, totalRows, hasMore);
    }

    public async Task<BeerStyleDetails?> GetStyleDetailsAsync(
        Guid beerStyleId,
        bool includeInactive,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (beerStyleId == Guid.Empty)
        {
            throw new ArgumentException("Beer style ID cannot be empty.", nameof(beerStyleId));
        }

        return await BuildDetailQueryable(
                this.unitOfWork.GetTable<BeerStyleRow>(),
                beerStyleId,
                includeInactive
            )
            .SingleOrDefaultAsync(cancellationToken);
    }

    internal static IQueryable<BeerStyleSummary> BuildSearchPageQueryable(
        BrewBotDbContext dbContext,
        BeerStyleSearchQuery query
    )
    {
        var filtered = BuildFilteredQuery(dbContext.Set<BeerStyleRow>(), query);
        return ProjectSummaryPage(filtered, query);
    }

    internal static IQueryable<BeerStyleDetails> BuildDetailQueryable(
        BrewBotDbContext dbContext,
        Guid beerStyleId,
        bool includeInactive
    ) => BuildDetailQueryable(dbContext.Set<BeerStyleRow>(), beerStyleId, includeInactive);

    private static IQueryable<BeerStyleRow> BuildFilteredQuery(
        IQueryable<BeerStyleRow> styles,
        BeerStyleSearchQuery query
    )
    {
        var queryable = styles.AsNoTracking();

        if (!query.IncludeInactive)
        {
            queryable = queryable.Where(x => x.IsActive);
        }

        if (!string.IsNullOrEmpty(query.Standard))
        {
            var standardLower = query.Standard.ToLowerInvariant();
            queryable = queryable.Where(x => x.Standard.ToLower() == standardLower);
        }

        if (!string.IsNullOrEmpty(query.StandardVersion))
        {
            var versionLower = query.StandardVersion.ToLowerInvariant();
            queryable = queryable.Where(x => x.StandardVersion.ToLower() == versionLower);
        }

        if (!string.IsNullOrEmpty(query.Code))
        {
            var codeLower = query.Code.ToLowerInvariant();
            queryable = queryable.Where(x => x.Code.ToLower() == codeLower);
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
                || EF.Functions.ILike(x.Code, pattern, "!")
                || (x.Description != null && EF.Functions.ILike(x.Description, pattern, "!"))
            );
        }

        return queryable;
    }

    private static IQueryable<BeerStyleSummary> ProjectSummaryPage(
        IQueryable<BeerStyleRow> filtered,
        BeerStyleSearchQuery query
    ) =>
        filtered
            .OrderBy(x => x.Standard)
            .ThenBy(x => x.StandardVersion)
            .ThenBy(x => x.Code)
            .ThenBy(x => x.Name)
            .ThenBy(x => x.Id)
            .Skip(query.Offset)
            .Take(query.Limit)
            .Select(x => new BeerStyleSummary(
                x.Id,
                x.Standard,
                x.StandardVersion,
                x.DatasetRevision,
                x.Code,
                x.Name,
                new BeerStyleRange(x.OgBrixMin, x.OgBrixMax),
                new BeerStyleRange(x.FgBrixMin, x.FgBrixMax),
                new BeerStyleRange(x.AbvPercentMin, x.AbvPercentMax),
                new BeerStyleRange(x.IbuMin, x.IbuMax),
                new BeerStyleRange(x.ColorEbcMin, x.ColorEbcMax),
                x.IsActive
            ));

    private static IQueryable<BeerStyleDetails> BuildDetailQueryable(
        IQueryable<BeerStyleRow> styles,
        Guid beerStyleId,
        bool includeInactive
    )
    {
        var queryable = styles.AsNoTracking().Where(x => x.Id == beerStyleId);

        if (!includeInactive)
        {
            queryable = queryable.Where(x => x.IsActive);
        }

        return queryable.Select(x => new BeerStyleDetails(
            x.Id,
            x.Standard,
            x.StandardVersion,
            x.DatasetRevision,
            x.Code,
            x.Name,
            x.Description,
            new BeerStyleRange(x.OgBrixMin, x.OgBrixMax),
            new BeerStyleRange(x.FgBrixMin, x.FgBrixMax),
            new BeerStyleRange(x.AbvPercentMin, x.AbvPercentMax),
            new BeerStyleRange(x.IbuMin, x.IbuMax),
            new BeerStyleRange(x.ColorEbcMin, x.ColorEbcMax),
            new BeerStyleWaterTargets(
                new BeerStyleRange(x.CaMinPpm, x.CaMaxPpm),
                new BeerStyleRange(x.MgMinPpm, x.MgMaxPpm),
                new BeerStyleRange(x.NaMinPpm, x.NaMaxPpm),
                new BeerStyleRange(x.ClMinPpm, x.ClMaxPpm),
                new BeerStyleRange(x.So4MinPpm, x.So4MaxPpm),
                new BeerStyleRange(x.Hco3MinPpm, x.Hco3MaxPpm),
                x.ChlorideSulfatePreference
            ),
            x.SourceDocumentVersionId,
            x.IsActive,
            x.CreatedAt
        ));
    }
}
