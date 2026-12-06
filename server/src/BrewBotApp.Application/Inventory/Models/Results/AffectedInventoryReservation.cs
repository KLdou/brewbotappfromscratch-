namespace BrewBotApp.Application.Inventory.Models.Results;

public sealed record AffectedInventoryReservation(
    Guid ReservationId,
    Guid BrewPlanId,
    Guid PlanIngredientId,
    Guid? CanonicalIngredientId,
    decimal RequiredAmount,
    decimal FulfilledAmount,
    decimal ReservedAmount,
    string Unit
);
