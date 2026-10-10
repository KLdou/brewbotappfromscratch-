namespace BrewBotApp.Application.Inventory;

public sealed record InventoryReservationSnapshot(
    Guid Id,
    Guid BrewPlanId,
    Guid PlanIngredientId,
    Guid? CanonicalIngredientId,
    Guid? InventoryItemId,
    decimal RequiredAmount,
    string RequiredUnit,
    decimal FulfilledAmount,
    decimal ReservedAmount,
    DateTimeOffset? ExpiresAt,
    DateTimeOffset CreatedAt,
    long ConcurrencyVersion
);
