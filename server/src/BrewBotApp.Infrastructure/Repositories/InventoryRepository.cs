using System.Linq.Expressions;
using BrewBotApp.Application.Common.Models.Ingredients;
using BrewBotApp.Application.Common.Validation;
using BrewBotApp.Application.Inventory;
using BrewBotApp.Application.Inventory.Models.Filters;
using BrewBotApp.Application.Inventory.Models.Queries;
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
    private readonly IRepository<InventoryTransactionRow> transactionRepository;

    public InventoryRepository(IUnitOfWork unitOfWork)
    {
        ArgumentNullException.ThrowIfNull(unitOfWork);
        this.unitOfWork = unitOfWork;
        this.itemRepository = unitOfWork.GetRepository<InventoryItemRow>();
        this.reservationRepository = unitOfWork.GetRepository<InventoryReservationRow>();
        this.transactionRepository = unitOfWork.GetRepository<InventoryTransactionRow>();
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
        if (filter.Ingredients is not null)
        {
            var error = IngredientSelectionValidation.Validate(filter.Ingredients);
            if (error is not null)
            {
                throw new ArgumentException(
                    $"Invalid ingredients filter: {error.Field}",
                    nameof(filter)
                );
            }
        }

        var predicate = InventoryPredicateBuilder.BuildBalancePredicate(ownerId, filter);
        var query = this.unitOfWork.GetTable<InventoryItemRow>().Where(predicate);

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
                new IngredientIdentity(group.Key.IngredientKind, group.Key.CanonicalIngredientId),
                group.Key.InventoryItemId,
                group.Key.Name,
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
        if (filter.Ingredients is not null)
        {
            var error = IngredientSelectionValidation.Validate(filter.Ingredients);
            if (error is not null)
            {
                throw new ArgumentException(
                    $"Invalid ingredients filter: {error.Field}",
                    nameof(filter)
                );
            }
        }

        return await this.itemRepository.ListAsync(
            InventoryPredicateBuilder.BuildPackagePredicate(ownerId, filter),
            x => new InventoryPackageSummary(
                x.Id,
                new IngredientIdentity(x.IngredientKind, x.CanonicalIngredientId),
                x.CanonicalIngredient != null ? x.CanonicalIngredient.Name : null,
                x.OriginalName,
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
        if (filter.Ingredients is not null)
        {
            var error = IngredientSelectionValidation.Validate(filter.Ingredients);
            if (error is not null)
            {
                throw new ArgumentException(
                    $"Invalid ingredients filter: {error.Field}",
                    nameof(filter)
                );
            }
        }

        return await this.itemRepository.CountAsync(
            InventoryPredicateBuilder.BuildPackagePredicate(ownerId, filter),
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
                    new IngredientIdentity(x.IngredientKind, x.CanonicalIngredientId),
                    x.CanonicalIngredient != null ? x.CanonicalIngredient.Name : null,
                    x.OriginalName,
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
        if (filter.Ingredients is not null)
        {
            var error = IngredientSelectionValidation.Validate(filter.Ingredients);
            if (error is not null)
            {
                throw new ArgumentException(
                    $"Invalid ingredients filter: {error.Field}",
                    nameof(filter)
                );
            }
        }

        return await this.reservationRepository.ListAsync(
            InventoryPredicateBuilder.BuildReservationPredicate(ownerId, filter),
            x => new InventoryReservationSnapshot(
                x.Id,
                x.BrewPlanId,
                x.PlanIngredientId,
                new IngredientIdentity(
                    x.CanonicalIngredientId.HasValue
                        ? (x.CanonicalIngredient != null ? x.CanonicalIngredient.Kind : null)
                        : (
                            x.BrewPlanIngredient != null
                                ? x.BrewPlanIngredient.IngredientKind
                                : null
                        ),
                    x.CanonicalIngredientId
                ),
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
        if (filter.Ingredients is not null)
        {
            var error = IngredientSelectionValidation.Validate(filter.Ingredients);
            if (error is not null)
            {
                throw new ArgumentException(
                    $"Invalid ingredients filter: {error.Field}",
                    nameof(filter)
                );
            }
        }

        return await this.reservationRepository.CountAsync(
            InventoryPredicateBuilder.BuildReservationPredicate(ownerId, filter),
            cancellationToken
        );
    }

    public async Task<InventoryPackageHistoryPage?> GetPackageHistoryAsync(
        Guid ownerId,
        InventoryPackageHistoryQuery query,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (ownerId == Guid.Empty)
        {
            throw new ArgumentException("Owner ID cannot be empty.", nameof(ownerId));
        }

        ArgumentNullException.ThrowIfNull(query);
        if (query.PackageId == Guid.Empty)
        {
            throw new ArgumentException("Package ID cannot be empty.", nameof(query));
        }

        if (query.Offset < 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(query),
                query.Offset,
                "Offset cannot be negative."
            );
        }

        if (query.Limit is < 1 or > 200)
        {
            throw new ArgumentOutOfRangeException(
                nameof(query),
                query.Limit,
                "Limit must be between 1 and 200."
            );
        }

        var anchor = await this.itemRepository.FindAsync(
            x =>
                x.UserId == ownerId
                && x.Id == query.PackageId
                && (query.IncludeArchived || x.ArchivedAt == null),
            x => new PackageHistoryAnchor(x.Id, x.InitialUnit),
            cancellationToken
        );

        if (anchor is null)
        {
            return null;
        }

        var totalRows = await this.transactionRepository.CountAsync(
            x => x.UserId == ownerId && x.InventoryItemId == anchor.Id,
            cancellationToken
        );

        if (query.Offset >= totalRows)
        {
            return new InventoryPackageHistoryPage(
                anchor.Id,
                anchor.InitialUnit,
                [],
                query,
                totalRows,
                false
            );
        }

        var unit = anchor.InitialUnit;
        var items = await this.transactionRepository.ListAsync(
            x => x.UserId == ownerId && x.InventoryItemId == anchor.Id,
            x => new InventoryPackageMovement(
                x.Id,
                x.InventoryItemId,
                x.OperationId,
                x.Kind,
                x.AmountDelta,
                unit,
                x.Reason,
                x.OccurredAt,
                x.CreatedAt,
                x.CorrectionOfId
            ),
            q => q.OrderByDescending(x => x.CreatedAt).ThenBy(x => x.Id),
            query.Offset,
            query.Limit,
            cancellationToken
        );

        var hasMore = (long)query.Offset + items.Count < totalRows;
        return new InventoryPackageHistoryPage(anchor.Id, unit, items, query, totalRows, hasMore);
    }

    private sealed record PackageHistoryAnchor(Guid Id, string InitialUnit);
}
