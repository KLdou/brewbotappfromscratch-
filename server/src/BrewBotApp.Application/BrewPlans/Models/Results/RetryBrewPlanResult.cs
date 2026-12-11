namespace BrewBotApp.Application.BrewPlans.Models.Results;

public sealed record RetryBrewPlanResult(
    Guid OperationId,
    Guid SourceBrewPlanId,
    BrewPlanDetails PlanDetails,
    BrewPlanResources Resources,
    IReadOnlyList<BrewPlanEquipmentWarning> EquipmentWarnings,
    DateTimeOffset CommittedAt,
    bool WasReplayed
);
