using System.Linq.Expressions;
using BrewBotApp.Application.Inventory;
using BrewBotApp.Application.Inventory.Models.Filters;
using BrewBotApp.Application.Inventory.Models.Results;
using BrewBotApp.Application.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Inventory;
using Microsoft.EntityFrameworkCore;

namespace BrewBotApp.Infrastructure.Repositories;

public sealed class InventoryRepository : IInventoryRepository
{
    private readonly IUnitOfWork unitOfWork;
    private readonly IRepository<InventoryItemRow> itemRepository;
    private readonly IRepository<InventoryReservationRow> reservationRepository;

    public InventoryRepository(IUnitOfWork unitOfWork)
    {
        ArgumentNullException.ThrowIfNull(unitOfWork);
        this.unitOfWork = unitOfWork;
        this.itemRepository = unitOfWork.GetRepository<InventoryItemRow>();
        this.reservationRepository = unitOfWork.GetRepository<InventoryReservationRow>();
    }

    public async Task<IReadOnlyList<InventoryIngredientBalance>> ListIngredientBalancesAsync(
        Guid ownerId,
        InventoryBalanceFilter filter,
        CancellationToken cancellationToken = default
    )
    {
        if (ownerId == Guid.Empty)
        {
            throw new ArgumentException("Owner ID cannot be empty.", nameof(ownerId));
        }

        ArgumentNullException.ThrowIfNull(filter);

        var query = this
            .unitOfWork.GetTable<InventoryItemRow>()
            .Where(x =>
                x.UserId == ownerId
                && (filter.IncludeArchived || x.ArchivedAt == null)
                && (filter.IncludeEmpty || x.CurrentAmount > 0)
            );
        if (filter.CanonicalIngredientId.HasValue)
        {
            query = query.Where(x => x.CanonicalIngredientId == filter.CanonicalIngredientId.Value);
        }

        if (filter.IngredientKind is not null)
        {
            query = query.Where(x =>
                (x.CanonicalIngredientId.HasValue ? x.CanonicalIngredient!.Kind : x.IngredientKind)
                == filter.IngredientKind
            );
        }

        return await query
            .GroupBy(x => new
            {
                x.CanonicalIngredientId,
                InventoryItemId = x.CanonicalIngredientId == null ? x.Id : (Guid?)null,
                Name = x.CanonicalIngredientId.HasValue
                    ? x.CanonicalIngredient!.Name
                    : x.OriginalName,
                IngredientKind = x.CanonicalIngredientId.HasValue
                    ? x.CanonicalIngredient!.Kind
                    : x.IngredientKind,
                x.InitialUnit,
            })
            .Select(group => new InventoryIngredientBalance(
                group.Key.CanonicalIngredientId,
                group.Key.InventoryItemId,
                group.Key.Name,
                group.Key.IngredientKind,
                group.Key.InitialUnit,
                group.Sum(x => x.CurrentAmount),
                group.LongCount()
            ))
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<InventoryPackageSummary>> ListPackagesAsync(
        Guid ownerId,
        InventoryPackageFilter filter,
        CancellationToken cancellationToken = default
    )
    {
        if (ownerId == Guid.Empty)
        {
            throw new ArgumentException("Owner ID cannot be empty.", nameof(ownerId));
        }
        ArgumentNullException.ThrowIfNull(filter);

        return await this.itemRepository.ListAsync(
            PackagePredicate(ownerId, filter),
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
                x.ConcurrencyVersion
            ),
            q => q.OrderByDescending(x => x.CreatedAt).ThenBy(x => x.Id),
            filter.Offset,
            filter.Limit,
            cancellationToken
        );
    }

    public async Task<int> CountPackagesAsync(
        Guid ownerId,
        InventoryPackageFilter filter,
        CancellationToken cancellationToken = default
    )
    {
        if (ownerId == Guid.Empty)
        {
            throw new ArgumentException("Owner ID cannot be empty.", nameof(ownerId));
        }
        ArgumentNullException.ThrowIfNull(filter);

        return await this.itemRepository.CountAsync(
            PackagePredicate(ownerId, filter),
            cancellationToken
        );
    }

    public async Task<InventoryPackageDetails?> GetPackageAsync(
        Guid ownerId,
        Guid packageId,
        bool includeArchived = false,
        CancellationToken cancellationToken = default
    )
    {
        if (ownerId == Guid.Empty)
        {
            throw new ArgumentException("Owner ID cannot be empty.", nameof(ownerId));
        }
        if (packageId == Guid.Empty)
        {
            throw new ArgumentException("Package ID cannot be empty.", nameof(packageId));
        }

        return await this.itemRepository.FindAsync(
            x =>
                x.UserId == ownerId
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
                    x.ConcurrencyVersion
                ),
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
                x.UpdatedAt
            ),
            cancellationToken
        );
    }

    public async Task<IReadOnlyList<InventoryReservationSnapshot>> ListActiveReservationsAsync(
        Guid ownerId,
        InventoryReservationFilter filter,
        CancellationToken cancellationToken = default
    )
    {
        if (ownerId == Guid.Empty)
        {
            throw new ArgumentException("Owner ID cannot be empty.", nameof(ownerId));
        }
        ArgumentNullException.ThrowIfNull(filter);

        return await this.reservationRepository.ListAsync(
            ActiveReservationPredicate(ownerId, filter),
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
                x.ConcurrencyVersion
            ),
            q => q.OrderByDescending(x => x.CreatedAt).ThenBy(x => x.Id),
            filter.Offset,
            filter.Limit,
            cancellationToken
        );
    }

    public async Task<int> CountActiveReservationsAsync(
        Guid ownerId,
        InventoryReservationFilter filter,
        CancellationToken cancellationToken = default
    )
    {
        if (ownerId == Guid.Empty)
        {
            throw new ArgumentException("Owner ID cannot be empty.", nameof(ownerId));
        }
        ArgumentNullException.ThrowIfNull(filter);

        return await this.reservationRepository.CountAsync(
            ActiveReservationPredicate(ownerId, filter),
            cancellationToken
        );
    }

    private static Expression<Func<InventoryItemRow, bool>> PackagePredicate(
        Guid ownerId,
        InventoryPackageFilter filter
    ) =>
        x =>
            x.UserId == ownerId
            && (filter.IncludeArchived || x.ArchivedAt == null)
            && (
                !filter.CanonicalIngredientId.HasValue
                || x.CanonicalIngredientId == filter.CanonicalIngredientId.Value
            )
            && (filter.IngredientKind == null || x.IngredientKind == filter.IngredientKind);

    private static Expression<Func<InventoryReservationRow, bool>> ActiveReservationPredicate(
        Guid ownerId,
        InventoryReservationFilter filter
    ) =>
        x =>
            x.UserId == ownerId
            && x.Status == "Active"
            && (
                !filter.InventoryItemId.HasValue
                || x.InventoryItemId == filter.InventoryItemId.Value
            )
            && (
                !filter.CanonicalIngredientId.HasValue
                || x.CanonicalIngredientId == filter.CanonicalIngredientId.Value
            );
}
