using BrewBotApp.Application.Inventory;
using BrewBotApp.Application.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Inventory;
using Microsoft.EntityFrameworkCore;

namespace BrewBotApp.Infrastructure.Repositories;

public sealed class InventoryRepository : IInventoryRepository
{
    private readonly IUnitOfWork _unitOfWork;
    private readonly IRepository<InventoryItemRow> _itemRepository;
    private readonly IRepository<InventoryReservationRow> _reservationRepository;

    public InventoryRepository(IUnitOfWork unitOfWork)
    {
        ArgumentNullException.ThrowIfNull(unitOfWork);
        _unitOfWork = unitOfWork;
        _itemRepository = unitOfWork.GetRepository<InventoryItemRow>();
        _reservationRepository = unitOfWork.GetRepository<InventoryReservationRow>();
    }

    public async Task<IReadOnlyList<InventoryIngredientBalance>> ListIngredientBalancesAsync(
        Guid ownerId, InventoryBalanceFilter filter, CancellationToken cancellationToken = default)
    {
        if (ownerId == Guid.Empty)
            throw new ArgumentException("Owner ID cannot be empty.", nameof(ownerId));
        ArgumentNullException.ThrowIfNull(filter);

        var query = _unitOfWork.GetTable<InventoryItemRow>()
            .Where(x => x.UserId == ownerId
                && (filter.IncludeArchived || x.ArchivedAt == null)
                && (filter.IncludeEmpty || x.CurrentAmount > 0));
        if (filter.CanonicalIngredientId.HasValue)
            query = query.Where(x => x.CanonicalIngredientId == filter.CanonicalIngredientId.Value);
        if (filter.IngredientKind is not null)
            query = query.Where(x => (x.CanonicalIngredientId.HasValue
                    ? x.CanonicalIngredient!.Kind
                    : x.IngredientKind) == filter.IngredientKind);

        return await query
            .GroupBy(x => new
            {
                x.CanonicalIngredientId,
                InventoryItemId = x.CanonicalIngredientId == null ? x.Id : (Guid?)null,
                Name = x.CanonicalIngredientId.HasValue ? x.CanonicalIngredient!.Name : x.OriginalName,
                IngredientKind = x.CanonicalIngredientId.HasValue
                    ? x.CanonicalIngredient!.Kind
                    : x.IngredientKind,
                x.InitialUnit
            })
            .Select(group => new InventoryIngredientBalance(
                group.Key.CanonicalIngredientId,
                group.Key.InventoryItemId,
                group.Key.Name,
                group.Key.IngredientKind,
                group.Key.InitialUnit,
                group.Sum(x => x.CurrentAmount),
                group.LongCount()))
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<InventoryPackageSummary>> ListPackagesAsync(
        Guid ownerId, InventoryPackageFilter filter,
        CancellationToken cancellationToken = default)
    {
        if (ownerId == Guid.Empty)
        {
            throw new ArgumentException("Owner ID cannot be empty.", nameof(ownerId));
        }
        ArgumentNullException.ThrowIfNull(filter);

        return await _itemRepository.ListAsync(
            x => x.UserId == ownerId
                && (filter.IncludeArchived || x.ArchivedAt == null)
                && (!filter.CanonicalIngredientId.HasValue || x.CanonicalIngredientId == filter.CanonicalIngredientId.Value)
                && (filter.IngredientKind == null || x.IngredientKind == filter.IngredientKind),
            x => new InventoryPackageSummary(
                x.Id,
                x.CanonicalIngredientId,
                x.CanonicalIngredient != null ? x.CanonicalIngredient.Name : null,
                x.OriginalName,
                x.IngredientKind,
                x.CurrentAmount,
                x.InitialUnit,
                x.PackageState,
                x.AlphaAcidPercent,
                x.OpenedOn,
                x.BestBefore,
                x.CreatedAt,
                x.ArchivedAt,
                x.ConcurrencyVersion),
            q => q.OrderByDescending(x => x.CreatedAt).ThenBy(x => x.Id),
            filter.Offset,
            filter.Limit,
            cancellationToken);
    }

    public async Task<InventoryPackageDetails?> GetPackageAsync(
        Guid ownerId, Guid packageId, bool includeArchived = false,
        CancellationToken cancellationToken = default)
    {
        if (ownerId == Guid.Empty)
        {
            throw new ArgumentException("Owner ID cannot be empty.", nameof(ownerId));
        }
        if (packageId == Guid.Empty)
        {
            throw new ArgumentException("Package ID cannot be empty.", nameof(packageId));
        }

        return await _itemRepository.FindAsync(
            x => x.UserId == ownerId
                && x.Id == packageId
                && (includeArchived || x.ArchivedAt == null),
            x => new InventoryPackageDetails(
                new InventoryPackageSummary(
                    x.Id,
                    x.CanonicalIngredientId,
                    x.CanonicalIngredient != null ? x.CanonicalIngredient.Name : null,
                    x.OriginalName,
                    x.IngredientKind,
                    x.CurrentAmount,
                    x.InitialUnit,
                    x.PackageState,
                    x.AlphaAcidPercent,
                    x.OpenedOn,
                    x.BestBefore,
                    x.CreatedAt,
                    x.ArchivedAt,
                    x.ConcurrencyVersion),
                x.InitialAmount,
                x.ManufacturerName,
                x.CountryOfOrigin,
                x.Form,
                x.CropYear,
                x.ColorEbc,
                x.ExtractPercent,
                x.ExtractBasis,
                x.MoisturePercent,
                x.ConcentrationPercent,
                x.ConcentrationBasis,
                x.DensityGPerMl,
                x.GrainState,
                x.PurchasedOn,
                x.MilledOn,
                x.StorageLocation,
                x.Notes,
                x.UpdatedAt),
            cancellationToken);
    }

    public async Task<IReadOnlyList<InventoryReservationSnapshot>> ListActiveReservationsAsync(
        Guid ownerId, InventoryReservationFilter filter,
        CancellationToken cancellationToken = default)
    {
        if (ownerId == Guid.Empty)
        {
            throw new ArgumentException("Owner ID cannot be empty.", nameof(ownerId));
        }
        ArgumentNullException.ThrowIfNull(filter);

        return await _reservationRepository.ListAsync(
            x => x.UserId == ownerId
                && x.Status == "Active"
                && (!filter.InventoryItemId.HasValue || x.InventoryItemId == filter.InventoryItemId.Value)
                && (!filter.CanonicalIngredientId.HasValue || x.CanonicalIngredientId == filter.CanonicalIngredientId.Value),
            x => new InventoryReservationSnapshot(
                x.Id,
                x.BrewPlanId,
                x.PlanIngredientId,
                x.CanonicalIngredientId,
                x.InventoryItemId,
                x.RequiredAmount,
                x.RequiredUnit,
                x.FulfilledAmount,
                x.ReservedAmount,
                x.ExpiresAt,
                x.CreatedAt,
                x.ConcurrencyVersion),
            q => q.OrderByDescending(x => x.CreatedAt).ThenBy(x => x.Id),
            filter.Offset,
            filter.Limit,
            cancellationToken);
    }
}
