namespace BrewBotApp.Application.Inventory;

public sealed record InventoryReservationFilter(
    Guid? InventoryItemId = null,
    Guid? CanonicalIngredientId = null,
    int Offset = 0,
    int Limit = 50
);
