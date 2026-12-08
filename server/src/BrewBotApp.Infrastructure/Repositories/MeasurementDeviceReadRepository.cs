using BrewBotApp.Application.Equipment;
using BrewBotApp.Application.Equipment.Models.Queries;
using BrewBotApp.Application.Equipment.Models.Results;
using BrewBotApp.Application.Persistence;
using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.EquipmentWater;
using Microsoft.EntityFrameworkCore;

namespace BrewBotApp.Infrastructure.Repositories;

public sealed class MeasurementDeviceReadRepository : IMeasurementDeviceReadRepository
{
    private readonly IUnitOfWork unitOfWork;

    public MeasurementDeviceReadRepository(IUnitOfWork unitOfWork)
    {
        this.unitOfWork = unitOfWork ?? throw new ArgumentNullException(nameof(unitOfWork));
    }

    public async Task<MeasurementDevicePage> ListDevicesAsync(
        Guid ownerId,
        MeasurementDeviceListQuery query,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (ownerId == Guid.Empty)
        {
            throw new ArgumentException("Owner ID cannot be empty.", nameof(ownerId));
        }

        ArgumentNullException.ThrowIfNull(query);

        var filtered = BuildFilteredJoinedQuery(
            this.unitOfWork.GetTable<MeasurementDeviceRow>(),
            this.unitOfWork.GetTable<EquipmentRow>(),
            ownerId,
            query
        );

        var totalRows = await filtered.CountAsync(cancellationToken);

        List<MeasurementDeviceSummary> items;
        if (totalRows == 0 || query.Offset >= totalRows)
        {
            items = [];
        }
        else
        {
            items = await ProjectSummaryPage(filtered, query).ToListAsync(cancellationToken);
        }

        var hasMore = (long)query.Offset + items.Count < totalRows;
        return new MeasurementDevicePage(query, items, totalRows, hasMore);
    }

    public async Task<MeasurementDeviceDetails?> GetDeviceDetailsAsync(
        Guid ownerId,
        Guid measurementDeviceId,
        bool includeArchived,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (ownerId == Guid.Empty)
        {
            throw new ArgumentException("Owner ID cannot be empty.", nameof(ownerId));
        }

        if (measurementDeviceId == Guid.Empty)
        {
            throw new ArgumentException(
                "Measurement device ID cannot be empty.",
                nameof(measurementDeviceId)
            );
        }

        return await BuildDetailQueryable(
                this.unitOfWork.GetTable<MeasurementDeviceRow>(),
                this.unitOfWork.GetTable<EquipmentRow>(),
                ownerId,
                measurementDeviceId,
                includeArchived
            )
            .SingleOrDefaultAsync(cancellationToken);
    }

    internal static IQueryable<MeasurementDeviceSummary> BuildListPageQueryable(
        BrewBotDbContext dbContext,
        Guid ownerId,
        MeasurementDeviceListQuery query
    )
    {
        var filtered = BuildFilteredJoinedQuery(
            dbContext.Set<MeasurementDeviceRow>(),
            dbContext.Set<EquipmentRow>(),
            ownerId,
            query
        );
        return ProjectSummaryPage(filtered, query);
    }

    internal static IQueryable<MeasurementDeviceDetails> BuildDetailQueryable(
        BrewBotDbContext dbContext,
        Guid ownerId,
        Guid measurementDeviceId,
        bool includeArchived
    ) =>
        BuildDetailQueryable(
            dbContext.Set<MeasurementDeviceRow>(),
            dbContext.Set<EquipmentRow>(),
            ownerId,
            measurementDeviceId,
            includeArchived
        );

    private static IQueryable<JoinedDeviceEquipment> BuildFilteredJoinedQuery(
        IQueryable<MeasurementDeviceRow> devices,
        IQueryable<EquipmentRow> equipment,
        Guid ownerId,
        MeasurementDeviceListQuery query
    )
    {
        var joined =
            from d in devices.AsNoTracking()
            join e in equipment.AsNoTracking()
                on new { d.UserId, d.EquipmentId } equals new { e.UserId, EquipmentId = e.Id }
            where d.UserId == ownerId
            select new JoinedDeviceEquipment { Device = d, Equipment = e };

        if (!query.IncludeArchived)
        {
            joined = joined.Where(x =>
                x.Device.ArchivedAt == null && x.Equipment.ArchivedAt == null
            );
        }

        if (!string.IsNullOrEmpty(query.Kind))
        {
            joined = joined.Where(x => x.Device.Kind == query.Kind);
        }

        if (!string.IsNullOrEmpty(query.EquipmentOperationalStatus))
        {
            joined = joined.Where(x =>
                x.Equipment.OperationalStatus == query.EquipmentOperationalStatus
            );
        }

        if (!string.IsNullOrEmpty(query.Text))
        {
            var pattern =
                "%" + query.Text.Replace("!", "!!").Replace("%", "!%").Replace("_", "!_") + "%";
            joined = joined.Where(x =>
                EF.Functions.ILike(x.Equipment.Name, pattern, "!")
                || (x.Device.Notes != null && EF.Functions.ILike(x.Device.Notes, pattern, "!"))
            );
        }

        return joined;
    }

    private static IQueryable<MeasurementDeviceSummary> ProjectSummaryPage(
        IQueryable<JoinedDeviceEquipment> filtered,
        MeasurementDeviceListQuery query
    ) =>
        filtered
            .OrderByDescending(x => x.Device.UpdatedAt)
            .ThenBy(x => x.Device.Id)
            .Skip(query.Offset)
            .Take(query.Limit)
            .Select(x => new MeasurementDeviceSummary(
                x.Device.Id,
                x.Device.EquipmentId,
                x.Equipment.Name,
                x.Equipment.Kind,
                x.Equipment.OperationalStatus,
                x.Equipment.ArchivedAt,
                x.Device.Kind,
                x.Device.RawOffset,
                x.Device.OffsetUnit,
                x.Device.CalibrationTemperatureC,
                x.Device.WortCorrectionFactor,
                x.Device.Notes,
                x.Device.CreatedAt,
                x.Device.UpdatedAt,
                x.Device.ConcurrencyVersion,
                x.Device.ArchivedAt
            ));

    private static IQueryable<MeasurementDeviceDetails> BuildDetailQueryable(
        IQueryable<MeasurementDeviceRow> devices,
        IQueryable<EquipmentRow> equipment,
        Guid ownerId,
        Guid measurementDeviceId,
        bool includeArchived
    )
    {
        var joined =
            from d in devices.AsNoTracking()
            join e in equipment.AsNoTracking()
                on new { d.UserId, d.EquipmentId } equals new { e.UserId, EquipmentId = e.Id }
            where d.UserId == ownerId && d.Id == measurementDeviceId
            select new JoinedDeviceEquipment { Device = d, Equipment = e };

        if (!includeArchived)
        {
            joined = joined.Where(x =>
                x.Device.ArchivedAt == null && x.Equipment.ArchivedAt == null
            );
        }

        return joined.Select(x => new MeasurementDeviceDetails(
            x.Device.Id,
            x.Device.EquipmentId,
            x.Equipment.Name,
            x.Equipment.Kind,
            x.Equipment.OperationalStatus,
            x.Equipment.StatusNote,
            x.Equipment.Notes,
            x.Equipment.CreatedAt,
            x.Equipment.UpdatedAt,
            x.Equipment.ConcurrencyVersion,
            x.Equipment.ArchivedAt,
            x.Device.Kind,
            x.Device.RawOffset,
            x.Device.OffsetUnit,
            x.Device.CalibrationTemperatureC,
            x.Device.WortCorrectionFactor,
            x.Device.Notes,
            x.Device.CreatedAt,
            x.Device.UpdatedAt,
            x.Device.ConcurrencyVersion,
            x.Device.ArchivedAt
        ));
    }

    private sealed class JoinedDeviceEquipment
    {
        public required MeasurementDeviceRow Device { get; init; }
        public required EquipmentRow Equipment { get; init; }
    }
}
