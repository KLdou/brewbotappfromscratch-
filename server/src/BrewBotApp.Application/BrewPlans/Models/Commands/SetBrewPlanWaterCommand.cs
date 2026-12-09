namespace BrewBotApp.Application.BrewPlans.Models.Commands;

public sealed record SetBrewPlanWaterCommand(
    string IdempotencyKey,
    Guid BrewPlanId,
    long ExpectedConcurrencyVersion,
    IReadOnlyList<BrewPlanWaterGroupInput> WaterGroups,
    string? RevisionName = null
);
