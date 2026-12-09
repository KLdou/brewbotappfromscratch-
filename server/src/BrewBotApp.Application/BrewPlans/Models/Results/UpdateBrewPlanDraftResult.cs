namespace BrewBotApp.Application.BrewPlans.Models.Results;

public sealed record UpdateBrewPlanDraftResult(
    Guid OperationId,
    BrewPlanDetails PlanDetails,
    bool CreatedNewRevision,
    DateTimeOffset CommittedAt,
    bool WasReplayed
);
