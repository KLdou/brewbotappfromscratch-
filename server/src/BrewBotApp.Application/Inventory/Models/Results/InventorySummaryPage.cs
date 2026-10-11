using BrewBotApp.Application.Inventory.Models.Queries;

namespace BrewBotApp.Application.Inventory.Models.Results;

public sealed record InventorySummaryPage<T>(
    IReadOnlyList<T> Items,
    InventorySummaryQuery Query,
    int TotalRows,
    bool HasMore
);
