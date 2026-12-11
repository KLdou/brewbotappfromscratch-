namespace BrewBotApp.Application.BrewPlans.Models.Results;

public sealed record ScheduleBrewPlanResult(
    Guid OperationId,
    BrewPlanDetails PlanDetails,
    DateTimeOffset CommittedAt,
    bool WasReplayed
);
