using BrewBotApp.Application.Inventory.Models.Ingredients;

namespace BrewBotApp.Application.Inventory.Models.Results;

public sealed record InventoryReservationSnapshot(
    Guid Id,
    Guid BrewPlanId,
    Guid PlanIngredientId,
    InventoryIngredientReference Ingredient,
    Guid? InventoryItemId,
    decimal RequiredAmount,
    string RequiredUnit,
    decimal FulfilledAmount,
    decimal ReservedAmount,
    DateTimeOffset? ExpiresAt,
    DateTimeOffset CreatedAt,
    long ConcurrencyVersion
);
