using BrewBotApp.Application.Persistence;
using BrewBotApp.Application.WaterChemistry;
using BrewBotApp.Application.WaterChemistry.Models.Queries;
using BrewBotApp.Application.WaterChemistry.Models.Results;
using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.EquipmentWater;
using Microsoft.EntityFrameworkCore;

namespace BrewBotApp.Infrastructure.Repositories;

public sealed class WaterProfileReadRepository : IWaterProfileReadRepository
{
    private readonly IUnitOfWork unitOfWork;

    public WaterProfileReadRepository(IUnitOfWork unitOfWork)
    {
        this.unitOfWork = unitOfWork ?? throw new ArgumentNullException(nameof(unitOfWork));
    }

    public async Task<WaterProfilePage> ListProfilesAsync(
        Guid ownerId,
        WaterProfileListQuery query,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (ownerId == Guid.Empty)
        {
            throw new ArgumentException("Owner ID cannot be empty.", nameof(ownerId));
        }

        ArgumentNullException.ThrowIfNull(query);

        var filtered = BuildFilteredQuery(
            this.unitOfWork.GetTable<WaterProfileRow>(),
            ownerId,
            query
        );

        var totalRows = await filtered.CountAsync(cancellationToken);

        List<WaterProfileSummary> items;
        if (totalRows == 0 || query.Offset >= totalRows)
        {
            items = [];
        }
        else
        {
            var rows = await ProjectListPage(filtered, query).ToListAsync(cancellationToken);
            items = new List<WaterProfileSummary>(rows.Count);
            foreach (var row in rows)
            {
                var eval = WaterProfileChemistryEvaluator.Evaluate(
                    row.CaPpm,
                    row.MgPpm,
                    row.NaPpm,
                    row.ClPpm,
                    row.So4Ppm,
                    row.Hco3Ppm,
                    row.Ph
                );
                items.Add(
                    new WaterProfileSummary(
                        row.WaterProfileId,
                        row.Name,
                        row.CaPpm,
                        row.MgPpm,
                        row.NaPpm,
                        row.ClPpm,
                        row.So4Ppm,
                        row.Hco3Ppm,
                        row.Ph,
                        eval.ChemistryStatus,
                        eval.IsPhKnown,
                        row.Notes,
                        row.CreatedAt,
                        row.UpdatedAt,
                        row.ConcurrencyVersion,
                        row.ArchivedAt
                    )
                );
            }
        }

        var hasMore = (long)query.Offset + items.Count < totalRows;
        return new WaterProfilePage(query, items, totalRows, hasMore);
    }

    public async Task<WaterProfileDetails?> GetProfileDetailsAsync(
        Guid ownerId,
        Guid waterProfileId,
        bool includeArchived,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (ownerId == Guid.Empty)
        {
            throw new ArgumentException("Owner ID cannot be empty.", nameof(ownerId));
        }

        if (waterProfileId == Guid.Empty)
        {
            throw new ArgumentException(
                "Water profile ID cannot be empty.",
                nameof(waterProfileId)
            );
        }

        var row = await BuildDetailQueryable(
                this.unitOfWork.GetTable<WaterProfileRow>(),
                ownerId,
                waterProfileId,
                includeArchived
            )
            .SingleOrDefaultAsync(cancellationToken);

        if (row is null)
        {
            return null;
        }

        var eval = WaterProfileChemistryEvaluator.Evaluate(
            row.CaPpm,
            row.MgPpm,
            row.NaPpm,
            row.ClPpm,
            row.So4Ppm,
            row.Hco3Ppm,
            row.Ph
        );

        return new WaterProfileDetails(
            row.WaterProfileId,
            row.Name,
            row.CaPpm,
            row.MgPpm,
            row.NaPpm,
            row.ClPpm,
            row.So4Ppm,
            row.Hco3Ppm,
            row.Ph,
            eval.ChemistryStatus,
            eval.KnownIons,
            eval.UnknownIons,
            eval.IsPhKnown,
            row.SourceDocumentVersionId,
            row.Notes,
            row.CreatedAt,
            row.UpdatedAt,
            row.ConcurrencyVersion,
            row.ArchivedAt
        );
    }

    internal static IQueryable<WaterProfileSummaryRow> BuildListPageQueryable(
        BrewBotDbContext dbContext,
        Guid ownerId,
        WaterProfileListQuery query
    )
    {
        var filtered = BuildFilteredQuery(dbContext.Set<WaterProfileRow>(), ownerId, query);
        return ProjectListPage(filtered, query);
    }

    internal static IQueryable<WaterProfileDetailRow> BuildDetailQueryable(
        BrewBotDbContext dbContext,
        Guid ownerId,
        Guid waterProfileId,
        bool includeArchived
    ) =>
        BuildDetailQueryable(
            dbContext.Set<WaterProfileRow>(),
            ownerId,
            waterProfileId,
            includeArchived
        );

    private static IQueryable<WaterProfileRow> BuildFilteredQuery(
        IQueryable<WaterProfileRow> profiles,
        Guid ownerId,
        WaterProfileListQuery query
    )
    {
        var filtered = profiles.AsNoTracking().Where(w => w.UserId == ownerId);

        if (!query.IncludeArchived)
        {
            filtered = filtered.Where(w => w.ArchivedAt == null);
        }

        if (!string.IsNullOrEmpty(query.Text))
        {
            var pattern =
                "%" + query.Text.Replace("!", "!!").Replace("%", "!%").Replace("_", "!_") + "%";
            filtered = filtered.Where(w =>
                EF.Functions.ILike(w.Name, pattern, "!")
                || (w.Notes != null && EF.Functions.ILike(w.Notes, pattern, "!"))
            );
        }

        return filtered;
    }

    private static IQueryable<WaterProfileSummaryRow> ProjectListPage(
        IQueryable<WaterProfileRow> filtered,
        WaterProfileListQuery query
    ) =>
        filtered
            .OrderByDescending(w => w.UpdatedAt)
            .ThenBy(w => w.Id)
            .Skip(query.Offset)
            .Take(query.Limit)
            .Select(w => new WaterProfileSummaryRow(
                w.Id,
                w.Name,
                w.CaPpm,
                w.MgPpm,
                w.NaPpm,
                w.ClPpm,
                w.So4Ppm,
                w.Hco3Ppm,
                w.Ph,
                w.Notes,
                w.CreatedAt,
                w.UpdatedAt,
                w.ConcurrencyVersion,
                w.ArchivedAt
            ));

    private static IQueryable<WaterProfileDetailRow> BuildDetailQueryable(
        IQueryable<WaterProfileRow> profiles,
        Guid ownerId,
        Guid waterProfileId,
        bool includeArchived
    )
    {
        var query = profiles
            .AsNoTracking()
            .Where(w => w.UserId == ownerId && w.Id == waterProfileId);

        if (!includeArchived)
        {
            query = query.Where(w => w.ArchivedAt == null);
        }

        return query.Select(w => new WaterProfileDetailRow(
            w.Id,
            w.Name,
            w.CaPpm,
            w.MgPpm,
            w.NaPpm,
            w.ClPpm,
            w.So4Ppm,
            w.Hco3Ppm,
            w.Ph,
            w.SourceDocumentVersionId,
            w.Notes,
            w.CreatedAt,
            w.UpdatedAt,
            w.ConcurrencyVersion,
            w.ArchivedAt
        ));
    }

    internal sealed record WaterProfileSummaryRow(
        Guid WaterProfileId,
        string Name,
        decimal? CaPpm,
        decimal? MgPpm,
        decimal? NaPpm,
        decimal? ClPpm,
        decimal? So4Ppm,
        decimal? Hco3Ppm,
        decimal? Ph,
        string? Notes,
        DateTimeOffset CreatedAt,
        DateTimeOffset UpdatedAt,
        long ConcurrencyVersion,
        DateTimeOffset? ArchivedAt
    );

    internal sealed record WaterProfileDetailRow(
        Guid WaterProfileId,
        string Name,
        decimal? CaPpm,
        decimal? MgPpm,
        decimal? NaPpm,
        decimal? ClPpm,
        decimal? So4Ppm,
        decimal? Hco3Ppm,
        decimal? Ph,
        Guid? SourceDocumentVersionId,
        string? Notes,
        DateTimeOffset CreatedAt,
        DateTimeOffset UpdatedAt,
        long ConcurrencyVersion,
        DateTimeOffset? ArchivedAt
    );
}
