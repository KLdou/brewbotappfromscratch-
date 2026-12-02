namespace BrewBotApp.Application.Inventory.Models.Results;

public sealed record InventoryBalanceShortfall(
    InventoryBalanceShortfallScope Scope,
    decimal MissingAmount,
    IReadOnlyList<Guid> BrewPlanIds
);
