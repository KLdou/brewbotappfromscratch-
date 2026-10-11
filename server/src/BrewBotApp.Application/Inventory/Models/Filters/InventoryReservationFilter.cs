namespace BrewBotApp.Application.Inventory.Models.Filters;

public sealed record InventoryReservationFilter(
    Guid? InventoryItemId = null,
    Guid? CanonicalIngredientId = null,
    int Offset = 0,
    int Limit = 50
);
