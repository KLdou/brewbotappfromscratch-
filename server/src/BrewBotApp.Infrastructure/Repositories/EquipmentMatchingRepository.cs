using BrewBotApp.Application.Equipment;
using BrewBotApp.Application.Equipment.Models.Queries;
using BrewBotApp.Application.Equipment.Models.Results;
using BrewBotApp.Application.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using BrewBotApp.Infrastructure.Persistence.Models.EquipmentWater;
using Microsoft.EntityFrameworkCore;

namespace BrewBotApp.Infrastructure.Repositories;

public sealed class EquipmentMatchingRepository : IEquipmentMatchingRepository
{
    private readonly IUnitOfWork unitOfWork;

    public EquipmentMatchingRepository(IUnitOfWork unitOfWork)
    {
        this.unitOfWork = unitOfWork ?? throw new ArgumentNullException(nameof(unitOfWork));
    }

    public async Task<IReadOnlyList<EquipmentMatchCandidateRecord>> GetCandidatesAsync(
        Guid ownerId,
        string? kind,
        bool includeUnserviceable,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (ownerId == Guid.Empty)
        {
            throw new ArgumentException("Owner id must not be empty.", nameof(ownerId));
        }

        var queryable = this
            .unitOfWork.GetTable<EquipmentRow>()
            .AsNoTracking()
            .Where(row => row.UserId == ownerId && row.ArchivedAt == null);

        if (!string.IsNullOrEmpty(kind))
        {
            queryable = queryable.Where(row => row.Kind == kind);
        }

        if (!includeUnserviceable)
        {
            queryable = queryable.Where(row =>
                row.OperationalStatus != "Faulty" && row.OperationalStatus != "Maintenance"
            );
        }

        var equipmentRows = await queryable
            .OrderBy(row => row.Name)
            .ThenBy(row => row.Id)
            .Select(row => new
            {
                row.Id,
                row.Kind,
                row.Name,
                row.OperationalStatus,
                row.StatusNote,
                row.CapacityMl,
                row.WorkingMinMl,
                row.WorkingRecommendedMl,
                row.WorkingMaxMl,
                row.FermentationMaxMl,
                row.BoilOffMlPerHour,
                row.CreatedAt,
                row.UpdatedAt,
                row.ArchivedAt,
                Powers = row
                    .EquipmentPowerItems.Where(p => p.UserId == ownerId && p.ArchivedAt == null)
                    .OrderBy(p => p.Watts)
                    .ThenBy(p => p.Id)
                    .Select(p => new
                    {
                        p.Id,
                        p.Watts,
                        p.CreatedAt,
                        p.UpdatedAt,
                        p.ConcurrencyVersion,
                        p.ArchivedAt,
                    })
                    .ToList(),
            })
            .ToListAsync(cancellationToken);

        if (equipmentRows.Count == 0)
        {
            return [];
        }

        var equipmentIds = equipmentRows.Select(e => e.Id).ToArray();
        var openUses = await (
            from use in this.unitOfWork.GetTable<BrewEquipmentUseRow>().AsNoTracking()
            join session in this.unitOfWork.GetTable<BrewSessionRow>().AsNoTracking()
                on use.BrewSessionId equals session.Id
            where
                use.UserId == ownerId
                && session.UserId == ownerId
                && use.EndedAt == null
                && equipmentIds.Contains(use.EquipmentId)
            orderby use.StartedAt, use.Id
            select new
            {
                use.EquipmentId,
                Summary = new EquipmentOccupancySummary(
                    use.Id,
                    use.BrewSessionId,
                    use.BrewPlanId,
                    session.Name,
                    session.Status,
                    use.Role,
                    use.StartedAt
                ),
            }
        ).ToListAsync(cancellationToken);

        var occupancyLookup = openUses.ToLookup(x => x.EquipmentId, x => x.Summary);

        return equipmentRows
            .Select(row => new EquipmentMatchCandidateRecord(
                new EquipmentSummary(
                    row.Id,
                    row.Kind,
                    row.Name,
                    row.OperationalStatus,
                    row.StatusNote,
                    row.CapacityMl,
                    row.WorkingMinMl,
                    row.WorkingRecommendedMl,
                    row.WorkingMaxMl,
                    row.FermentationMaxMl,
                    row.CreatedAt,
                    row.UpdatedAt,
                    row.ArchivedAt
                ),
                row.BoilOffMlPerHour,
                row.Powers.Select(p => new EquipmentPower(
                        p.Id,
                        p.Watts,
                        p.CreatedAt,
                        p.UpdatedAt,
                        p.ConcurrencyVersion,
                        p.ArchivedAt
                    ))
                    .ToList(),
                occupancyLookup[row.Id].ToList()
            ))
            .ToList();
    }
}
