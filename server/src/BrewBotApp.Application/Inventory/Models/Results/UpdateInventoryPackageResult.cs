namespace BrewBotApp.Application.Inventory.Models.Results;

public sealed record UpdateInventoryPackageResult(
    Guid OperationId,
    InventoryPackageDetails Package,
    DateTimeOffset CommittedAt,
    bool WasReplayed
);
