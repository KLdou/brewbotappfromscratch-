namespace BrewBotApp.Application.Inventory.Matching;

public sealed record InventoryMatchingReservationRecord(
    Guid BrewPlanId,
    Guid? InventoryItemId,
    Guid? CanonicalIngredientId,
    decimal ReservedAmount,
    string Unit
);
