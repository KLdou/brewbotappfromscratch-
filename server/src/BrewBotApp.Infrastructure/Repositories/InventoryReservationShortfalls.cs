using BrewBotApp.Application.Inventory.Balances;
using BrewBotApp.Application.Inventory.Models.Results;
using BrewBotApp.Application.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Inventory;
using Microsoft.EntityFrameworkCore;

namespace BrewBotApp.Infrastructure.Repositories;

internal static class InventoryReservationShortfalls
{
    private const string reservationStatusActive = "Active";

    public static async Task<IReadOnlyList<InventoryBalanceShortfall>> ComputeAsync(
        IUnitOfWork unitOfWork,
        Guid ownerId,
        InventoryItemRow package,
        decimal previousAmount,
        decimal resultingAmount,
        CancellationToken cancellationToken
    )
    {
        IReadOnlyList<InventoryReservationShortfallCalculator.PoolPackageBalance> poolPackages;
        IReadOnlyList<InventoryReservationShortfallCalculator.ActiveReservationSnapshot> reservations;

        if (package.CanonicalIngredientId is Guid canonicalId)
        {
            poolPackages = await unitOfWork
                .GetTable<InventoryItemRow>()
                .AsNoTracking()
                .Where(item =>
                    item.UserId == ownerId
                    && item.ArchivedAt == null
                    && item.CanonicalIngredientId == canonicalId
                    && item.InitialUnit == package.InitialUnit
                )
                .Select(item => new InventoryReservationShortfallCalculator.PoolPackageBalance(
                    item.Id,
                    item.CurrentAmount
                ))
                .ToListAsync(cancellationToken);

            var poolPackageIds = poolPackages.Select(p => p.PackageId).ToArray();
            reservations = await unitOfWork
                .GetTable<InventoryReservationRow>()
                .AsNoTracking()
                .Where(r =>
                    r.UserId == ownerId
                    && r.Status == reservationStatusActive
                    && r.RequiredUnit == package.InitialUnit
                    && r.ReservedAmount > 0m
                    && (
                        (
                            r.InventoryItemId != null
                            && poolPackageIds.Contains(r.InventoryItemId.Value)
                        ) || (r.InventoryItemId == null && r.CanonicalIngredientId == canonicalId)
                    )
                )
                .Select(r => new InventoryReservationShortfallCalculator.ActiveReservationSnapshot(
                    r.BrewPlanId,
                    r.InventoryItemId,
                    r.CanonicalIngredientId,
                    r.ReservedAmount,
                    r.RequiredUnit
                ))
                .ToListAsync(cancellationToken);
        }
        else
        {
            poolPackages =
            [
                new InventoryReservationShortfallCalculator.PoolPackageBalance(
                    package.Id,
                    previousAmount
                ),
            ];
            reservations = await unitOfWork
                .GetTable<InventoryReservationRow>()
                .AsNoTracking()
                .Where(r =>
                    r.UserId == ownerId
                    && r.Status == reservationStatusActive
                    && r.RequiredUnit == package.InitialUnit
                    && r.ReservedAmount > 0m
                    && r.InventoryItemId == package.Id
                )
                .Select(r => new InventoryReservationShortfallCalculator.ActiveReservationSnapshot(
                    r.BrewPlanId,
                    r.InventoryItemId,
                    r.CanonicalIngredientId,
                    r.ReservedAmount,
                    r.RequiredUnit
                ))
                .ToListAsync(cancellationToken);
        }

        return InventoryReservationShortfallCalculator.Calculate(
            package.Id,
            package.CanonicalIngredientId,
            package.InitialUnit,
            previousAmount,
            resultingAmount,
            poolPackages,
            reservations
        );
    }
}
