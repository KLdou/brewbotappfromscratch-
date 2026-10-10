namespace BrewBotApp.Application.Inventory.Queries;

public sealed record InventorySummaryPage<T>(
    IReadOnlyList<T> Items,
    InventorySummaryQuery Query,
    int TotalRows,
    bool HasMore
);
