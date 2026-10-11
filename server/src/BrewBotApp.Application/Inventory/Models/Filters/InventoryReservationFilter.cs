using BrewBotApp.Application.Inventory.Models.Ingredients;

namespace BrewBotApp.Application.Inventory.Models.Filters;

public sealed record InventoryReservationFilter(
    Guid? InventoryItemId = null,
    IReadOnlyList<InventoryIngredientReference>? Ingredients = null,
    int Offset = 0,
    int Limit = 50
);
