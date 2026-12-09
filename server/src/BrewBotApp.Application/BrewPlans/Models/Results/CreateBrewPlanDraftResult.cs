namespace BrewBotApp.Application.BrewPlans.Models.Results;

public sealed record CreateBrewPlanDraftResult(
    Guid OperationId,
    BrewPlanDetails PlanDetails,
    BrewPlanResources Resources,
    IReadOnlyList<BrewPlanEquipmentWarning> EquipmentWarnings,
    DateTimeOffset CommittedAt,
    bool WasReplayed
);
