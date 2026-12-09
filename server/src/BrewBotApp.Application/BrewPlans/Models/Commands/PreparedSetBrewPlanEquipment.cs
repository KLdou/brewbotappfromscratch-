namespace BrewBotApp.Application.BrewPlans.Models.Commands;

public sealed record PreparedSetBrewPlanEquipment(
    string IdempotencyKey,
    string RequestHash,
    Guid BrewPlanId,
    long ExpectedConcurrencyVersion,
    IReadOnlyList<PreparedBrewPlanEquipmentSelection> Equipment,
    string? RevisionName
);
