namespace BrewBotApp.Application.BrewSessions.Models.Results;

public sealed record BrewSessionReleasedReservationSummary(
    Guid ReservationId,
    Guid PlanIngredientId,
    Guid? CanonicalIngredientId,
    Guid? InventoryItemId,
    decimal RequiredAmount,
    decimal FulfilledAmount,
    decimal ReleasedReservedAmount,
    string RequiredUnit,
    string NewStatus,
    long ReservationConcurrencyVersion
);
