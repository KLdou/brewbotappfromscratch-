namespace BrewBotApp.Application.BrewPlans.Models.Results;

public sealed record BrewPlanReservationEventItem(
    Guid EventId,
    Guid OperationId,
    decimal ReservedDelta,
    decimal FulfilledDelta,
    string Reason,
    DateTimeOffset CreatedAt
);
