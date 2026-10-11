using BrewBotApp.Application.Inventory.Models.Queries;

namespace BrewBotApp.Application.Inventory.Models.Results;

public sealed record InventoryCommonPage(
    IReadOnlyList<InventoryCommonBalance> Items,
    InventoryCommonQuery Query,
    int TotalRows,
    bool HasMore
);
