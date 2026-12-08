using BrewBotApp.Application.Common.Queries;
using BrewBotApp.Application.Equipment;
using BrewBotApp.Application.Equipment.Models.Queries;
using BrewBotApp.Application.Equipment.Models.Results;
using BrewBotApp.Application.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using BrewBotApp.Infrastructure.Persistence.Models.EquipmentWater;
using Microsoft.EntityFrameworkCore;

namespace BrewBotApp.Infrastructure.Repositories;

public sealed class EquipmentOccupancyRepository : IEquipmentOccupancyRepository
{
    private readonly IUnitOfWork unitOfWork;

    public EquipmentOccupancyRepository(IUnitOfWork unitOfWork)
    {
        this.unitOfWork = unitOfWork ?? throw new ArgumentNullException(nameof(unitOfWork));
    }

    public async Task<QueryResult<EquipmentOccupancyPage>> ListOccupancyAsync(
        Guid ownerId,
        EquipmentOccupancyQuery query,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (ownerId == Guid.Empty)
        {
            throw new ArgumentException("Owner id must not be empty.", nameof(ownerId));
        }

        ArgumentNullException.ThrowIfNull(query);

        var queryable =
            from use in this.unitOfWork.GetTable<BrewEquipmentUseRow>().AsNoTracking()
            join equipment in this.unitOfWork.GetTable<EquipmentRow>().AsNoTracking()
                on use.EquipmentId equals equipment.Id
            join session in this.unitOfWork.GetTable<BrewSessionRow>().AsNoTracking()
                on use.BrewSessionId equals session.Id
            where
                use.UserId == ownerId
                && equipment.UserId == ownerId
                && session.UserId == ownerId
                && use.EndedAt == null
            select new
            {
                use.Id,
                use.EquipmentId,
                EquipmentName = equipment.Name,
                EquipmentKind = equipment.Kind,
                equipment.OperationalStatus,
                EquipmentArchivedAt = equipment.ArchivedAt,
                use.BrewSessionId,
                use.BrewPlanId,
                BrewSessionName = session.Name,
                BrewSessionStatus = session.Status,
                use.Role,
                use.StartedAt,
            };

        if (query.EquipmentId.HasValue)
        {
            var equipmentId = query.EquipmentId.Value;
            queryable = queryable.Where(x => x.EquipmentId == equipmentId);
        }

        if (!string.IsNullOrEmpty(query.Kind))
        {
            var kind = query.Kind;
            queryable = queryable.Where(x => x.EquipmentKind == kind);
        }

        if (!query.IncludeArchivedEquipment)
        {
            queryable = queryable.Where(x => x.EquipmentArchivedAt == null);
        }

        var totalRows = await queryable.CountAsync(cancellationToken);
        List<EquipmentOccupancyItem> items;

        if (totalRows == 0 || query.Offset >= totalRows)
        {
            items = [];
        }
        else
        {
            items = await queryable
                .OrderBy(x => x.StartedAt)
                .ThenBy(x => x.Id)
                .Skip(query.Offset)
                .Take(query.Limit)
                .Select(x => new EquipmentOccupancyItem(
                    x.Id,
                    x.EquipmentId,
                    x.EquipmentName,
                    x.EquipmentKind,
                    x.OperationalStatus,
                    x.EquipmentArchivedAt,
                    x.BrewSessionId,
                    x.BrewPlanId,
                    x.BrewSessionName,
                    x.BrewSessionStatus,
                    x.Role,
                    x.StartedAt
                ))
                .ToListAsync(cancellationToken);
        }

        var hasMore = (long)query.Offset + items.Count < totalRows;
        return QueryResult<EquipmentOccupancyPage>.Success(
            new EquipmentOccupancyPage(query, items, totalRows, hasMore)
        );
    }
}
