namespace BrewBotApp.Application.Inventory.Models.Results;

public sealed record InventoryFreshnessAlertItem(
    InventoryPackageSummary Package,
    string? GrainState,
    DateOnly? MilledOn,
    string? StorageLocation,
    bool IsExpired,
    bool IsExpiringSoon,
    bool IsOpen,
    bool IsMilled,
    int? DaysUntilBestBefore,
    int? DaysSinceOpened,
    int? DaysSinceMilled
);
