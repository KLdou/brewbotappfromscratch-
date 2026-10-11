namespace BrewBotApp.Application.Inventory.Reservations;

public sealed record InventoryReservationPage(
    IReadOnlyList<InventoryReservationSnapshot> Items,
    InventoryReservationFilter Query,
    int TotalRows,
    bool HasMore
);
