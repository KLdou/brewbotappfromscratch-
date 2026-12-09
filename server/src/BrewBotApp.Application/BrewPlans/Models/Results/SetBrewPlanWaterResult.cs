namespace BrewBotApp.Application.BrewPlans.Models.Results;

public sealed record SetBrewPlanWaterResult(
    Guid OperationId,
    Guid BrewPlanId,
    Guid RevisionId,
    int RevisionNumber,
    long ConcurrencyVersion,
    IReadOnlyList<BrewPlanWaterGroup> WaterGroups,
    DateTimeOffset CommittedAt,
    bool WasReplayed
);
