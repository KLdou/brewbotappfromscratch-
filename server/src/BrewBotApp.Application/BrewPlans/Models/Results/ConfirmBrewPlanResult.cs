namespace BrewBotApp.Application.BrewPlans.Models.Results;

public sealed record ConfirmBrewPlanResult(
    Guid OperationId,
    BrewPlanDetails PlanDetails,
    BrewPlanCoverage Coverage,
    IReadOnlyList<BrewPlanReservationItem> Reservations,
    DateTimeOffset CommittedAt,
    bool WasReplayed
);
