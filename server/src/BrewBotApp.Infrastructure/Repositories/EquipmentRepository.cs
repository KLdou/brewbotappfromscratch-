using BrewBotApp.Application.Common.Queries;
using BrewBotApp.Application.Equipment;
using BrewBotApp.Application.Equipment.Models.Queries;
using BrewBotApp.Application.Equipment.Models.Results;
using BrewBotApp.Application.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.EquipmentWater;
using Microsoft.EntityFrameworkCore;

namespace BrewBotApp.Infrastructure.Repositories;

public sealed class EquipmentRepository : IEquipmentRepository
{
    private readonly IUnitOfWork unitOfWork;

    public EquipmentRepository(IUnitOfWork unitOfWork)
    {
        this.unitOfWork = unitOfWork ?? throw new ArgumentNullException(nameof(unitOfWork));
    }

    public async Task<QueryResult<EquipmentPage>> ListEquipmentAsync(
        Guid ownerId,
        EquipmentListQuery query,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (ownerId == Guid.Empty)
        {
            throw new ArgumentException("Owner ID cannot be empty.", nameof(ownerId));
        }

        ArgumentNullException.ThrowIfNull(query);

        var queryable = this
            .unitOfWork.GetTable<EquipmentRow>()
            .AsNoTracking()
            .Where(row => row.UserId == ownerId);

        if (!query.IncludeArchived)
        {
            queryable = queryable.Where(row => row.ArchivedAt == null);
        }

        if (!string.IsNullOrEmpty(query.Kind))
        {
            queryable = queryable.Where(row => row.Kind == query.Kind);
        }

        if (!string.IsNullOrEmpty(query.OperationalStatus))
        {
            queryable = queryable.Where(row => row.OperationalStatus == query.OperationalStatus);
        }

        if (!string.IsNullOrEmpty(query.Text))
        {
            var pattern =
                "%" + query.Text.Replace("!", "!!").Replace("%", "!%").Replace("_", "!_") + "%";
            queryable = queryable.Where(row => EF.Functions.ILike(row.Name, pattern, "!"));
        }

        var totalRows = await queryable.CountAsync(cancellationToken);

        List<EquipmentSummary> items;
        if (totalRows == 0 || query.Offset >= totalRows)
        {
            items = [];
        }
        else
        {
            var rows = await queryable
                .OrderByDescending(row => row.UpdatedAt)
                .ThenBy(row => row.Id)
                .Skip(query.Offset)
                .Take(query.Limit)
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
                    row.CreatedAt,
                    row.UpdatedAt,
                    row.ArchivedAt,
                })
                .ToListAsync(cancellationToken);

            items = rows.Select(row => new EquipmentSummary(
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
                ))
                .ToList();
        }

        var hasMore = (long)query.Offset + items.Count < totalRows;

        return QueryResult<EquipmentPage>.Success(
            new EquipmentPage(query, items, totalRows, hasMore)
        );
    }

    public async Task<QueryResult<EquipmentDetails>> GetEquipmentAsync(
        Guid ownerId,
        EquipmentDetailsQuery query,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (ownerId == Guid.Empty)
        {
            throw new ArgumentException("Owner ID cannot be empty.", nameof(ownerId));
        }

        ArgumentNullException.ThrowIfNull(query);

        var queryable = this
            .unitOfWork.GetTable<EquipmentRow>()
            .AsNoTracking()
            .Where(row => row.Id == query.EquipmentId && row.UserId == ownerId);

        if (!query.IncludeArchived)
        {
            queryable = queryable.Where(row => row.ArchivedAt == null);
        }

        var deviceQuery = this
            .unitOfWork.GetTable<MeasurementDeviceRow>()
            .AsNoTracking()
            .Where(d => d.UserId == ownerId);

        if (!query.IncludeArchived)
        {
            deviceQuery = deviceQuery.Where(d => d.ArchivedAt == null);
        }

        var raw = await queryable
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
                row.CreatedAt,
                row.UpdatedAt,
                row.ArchivedAt,
                row.BoilOffMlPerHour,
                row.Notes,
                row.ConcurrencyVersion,
                Powers = row
                    .EquipmentPowerItems.Where(p =>
                        p.UserId == ownerId && (query.IncludeArchived || p.ArchivedAt == null)
                    )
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
                MeasurementDevice = deviceQuery
                    .Where(d => d.EquipmentId == row.Id)
                    .Select(d => new
                    {
                        d.Id,
                        d.Kind,
                        d.RawOffset,
                        d.OffsetUnit,
                        d.CalibrationTemperatureC,
                        d.WortCorrectionFactor,
                        d.Notes,
                        d.CreatedAt,
                        d.UpdatedAt,
                        d.ConcurrencyVersion,
                        d.ArchivedAt,
                    })
                    .FirstOrDefault(),
            })
            .FirstOrDefaultAsync(cancellationToken);

        if (raw is null)
        {
            return QueryResult<EquipmentDetails>.Failure(
                new QueryError(QueryFailureKind.NotFound, "EquipmentId")
            );
        }

        var device =
            raw.MeasurementDevice != null
                ? new EquipmentMeasurementDevice(
                    raw.MeasurementDevice.Id,
                    raw.MeasurementDevice.Kind,
                    raw.MeasurementDevice.RawOffset,
                    raw.MeasurementDevice.OffsetUnit,
                    raw.MeasurementDevice.CalibrationTemperatureC,
                    raw.MeasurementDevice.WortCorrectionFactor,
                    raw.MeasurementDevice.Notes,
                    raw.MeasurementDevice.CreatedAt,
                    raw.MeasurementDevice.UpdatedAt,
                    raw.MeasurementDevice.ConcurrencyVersion,
                    raw.MeasurementDevice.ArchivedAt
                )
                : null;

        var powers = raw
            .Powers.Select(p => new EquipmentPower(
                p.Id,
                p.Watts,
                p.CreatedAt,
                p.UpdatedAt,
                p.ConcurrencyVersion,
                p.ArchivedAt
            ))
            .ToList();

        var summary = new EquipmentSummary(
            raw.Id,
            raw.Kind,
            raw.Name,
            raw.OperationalStatus,
            raw.StatusNote,
            raw.CapacityMl,
            raw.WorkingMinMl,
            raw.WorkingRecommendedMl,
            raw.WorkingMaxMl,
            raw.FermentationMaxMl,
            raw.CreatedAt,
            raw.UpdatedAt,
            raw.ArchivedAt
        );

        var details = new EquipmentDetails(
            summary,
            raw.BoilOffMlPerHour,
            raw.Notes,
            raw.ConcurrencyVersion,
            powers,
            device
        );

        return QueryResult<EquipmentDetails>.Success(details);
    }
}
