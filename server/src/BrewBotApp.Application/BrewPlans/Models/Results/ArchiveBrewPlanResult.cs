namespace BrewBotApp.Application.BrewPlans.Models.Results;

public sealed record ArchiveBrewPlanResult(
    Guid OperationId,
    BrewPlanDetails PlanDetails,
    DateTimeOffset CommittedAt,
    bool WasReplayed
);
