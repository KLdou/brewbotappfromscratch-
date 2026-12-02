using BrewBotApp.Application.Inventory.Models.Results;

namespace BrewBotApp.Application.Inventory.Balances;

public static class InventoryReservationShortfallCalculator
{
    public sealed record PoolPackageBalance(Guid PackageId, decimal CurrentAmount);

    public sealed record ActiveReservationSnapshot(
        Guid BrewPlanId,
        Guid? InventoryItemId,
        Guid? CanonicalIngredientId,
        decimal ReservedAmount,
        string Unit
    );

    public static IReadOnlyList<InventoryBalanceShortfall> Calculate(
        Guid selectedPackageId,
        Guid? canonicalIngredientId,
        string unit,
        decimal previousAmount,
        decimal correctedAmount,
        IReadOnlyList<PoolPackageBalance> canonicalPoolPackages,
        IReadOnlyList<ActiveReservationSnapshot> activeReservations
    )
    {
        ArgumentNullException.ThrowIfNull(unit);
        ArgumentNullException.ThrowIfNull(canonicalPoolPackages);
        ArgumentNullException.ThrowIfNull(activeReservations);

        var compatibleReservations = activeReservations
            .Where(r =>
                r.ReservedAmount > 0m && string.Equals(r.Unit, unit, StringComparison.Ordinal)
            )
            .ToList();

        var shortfalls = new List<InventoryBalanceShortfall>();

        var pinnedByPackage = new Dictionary<Guid, decimal>();
        var selectedPackagePlanIds = new HashSet<Guid>();
        foreach (var reservation in compatibleReservations)
        {
            if (reservation.InventoryItemId is not Guid itemId)
            {
                continue;
            }

            pinnedByPackage[itemId] =
                pinnedByPackage.GetValueOrDefault(itemId) + reservation.ReservedAmount;
            if (itemId == selectedPackageId)
            {
                selectedPackagePlanIds.Add(reservation.BrewPlanId);
            }
        }

        var selectedPinnedDemand = pinnedByPackage.GetValueOrDefault(selectedPackageId);
        var oldPackageShortage = Math.Max(0m, selectedPinnedDemand - previousAmount);
        var newPackageShortage = Math.Max(0m, selectedPinnedDemand - correctedAmount);
        if (newPackageShortage > oldPackageShortage)
        {
            shortfalls.Add(
                new InventoryBalanceShortfall(
                    InventoryBalanceShortfallScope.Package,
                    newPackageShortage,
                    [.. selectedPackagePlanIds.OrderBy(id => id)]
                )
            );
        }

        if (canonicalIngredientId is Guid canonicalId)
        {
            var freeStockBefore = 0m;
            var freeStockAfter = 0m;
            var seenPackages = new HashSet<Guid>();

            foreach (var poolPackage in canonicalPoolPackages)
            {
                if (!seenPackages.Add(poolPackage.PackageId))
                {
                    continue;
                }

                var pinned = pinnedByPackage.GetValueOrDefault(poolPackage.PackageId);
                if (poolPackage.PackageId == selectedPackageId)
                {
                    freeStockBefore += Math.Max(0m, previousAmount - pinned);
                    freeStockAfter += Math.Max(0m, correctedAmount - pinned);
                }
                else
                {
                    var otherFree = Math.Max(0m, poolPackage.CurrentAmount - pinned);
                    freeStockBefore += otherFree;
                    freeStockAfter += otherFree;
                }
            }

            if (seenPackages.Add(selectedPackageId))
            {
                freeStockBefore += Math.Max(0m, previousAmount - selectedPinnedDemand);
                freeStockAfter += Math.Max(0m, correctedAmount - selectedPinnedDemand);
            }

            var poolDemand = 0m;
            var poolPlanIds = new HashSet<Guid>();
            foreach (var reservation in compatibleReservations)
            {
                if (
                    reservation.InventoryItemId is null
                    && reservation.CanonicalIngredientId == canonicalId
                )
                {
                    poolDemand += reservation.ReservedAmount;
                    poolPlanIds.Add(reservation.BrewPlanId);
                }
            }

            var oldPoolShortage = Math.Max(0m, poolDemand - freeStockBefore);
            var newPoolShortage = Math.Max(0m, poolDemand - freeStockAfter);
            if (newPoolShortage > oldPoolShortage)
            {
                shortfalls.Add(
                    new InventoryBalanceShortfall(
                        InventoryBalanceShortfallScope.CanonicalPool,
                        newPoolShortage,
                        [.. poolPlanIds.OrderBy(id => id)]
                    )
                );
            }
        }

        return shortfalls;
    }
}
