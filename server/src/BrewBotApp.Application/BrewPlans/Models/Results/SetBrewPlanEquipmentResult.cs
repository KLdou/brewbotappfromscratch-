namespace BrewBotApp.Application.BrewPlans.Models.Results;

public sealed record SetBrewPlanEquipmentResult(
    Guid OperationId,
    Guid BrewPlanId,
    Guid RevisionId,
    int RevisionNumber,
    long ConcurrencyVersion,
    IReadOnlyList<BrewPlanEquipmentSnapshot> Equipment,
    IReadOnlyList<BrewPlanEquipmentWarning> EquipmentWarnings,
    DateTimeOffset CommittedAt,
    bool WasReplayed
);
