using BrewBotApp.Application.Inventory.Models.Filters;

namespace BrewBotApp.Application.Inventory.Models.Results;

public sealed record InventoryReservationPage(
    IReadOnlyList<InventoryReservationSnapshot> Items,
    InventoryReservationFilter Query,
    int TotalRows,
    bool HasMore
);
