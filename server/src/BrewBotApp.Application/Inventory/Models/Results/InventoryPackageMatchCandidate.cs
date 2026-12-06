namespace BrewBotApp.Application.Inventory.Models.Results;

public sealed record InventoryPackageMatchCandidate(
    InventoryPackageDetails Package,
    decimal PhysicalAmount,
    decimal PackagePinnedReservedAmount,
    decimal AvailableWithoutReservationImpact,
    decimal EffectiveRequiredAmount,
    string Unit,
    bool IsOpen,
    bool IsExpired,
    bool IsExpiringSoon,
    int? DaysUntilBestBefore,
    int? DaysSinceOpened,
    bool CoversRequiredPhysically,
    bool WouldAffectOtherReservations,
    InventorySubstitutionAdjustment Adjustment,
    IReadOnlyList<InventoryPropertyDifference> Differences
);
