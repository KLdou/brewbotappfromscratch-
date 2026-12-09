namespace BrewBotApp.Application.BrewPlans.Models.Commands;

public sealed record PreparedSetBrewPlanWater(
    string IdempotencyKey,
    string RequestHash,
    Guid BrewPlanId,
    long ExpectedConcurrencyVersion,
    IReadOnlyList<PreparedBrewPlanWaterGroup> WaterGroups,
    string? RevisionName
);
