namespace BrewBotApp.Application.BrewPlans.Models.Results;

public sealed record CancelBrewPlanResult(
    Guid OperationId,
    BrewPlanDetails PlanDetails,
    IReadOnlyList<BrewPlanReservationItem> ReleasedReservations,
    DateTimeOffset CommittedAt,
    bool WasReplayed
);
