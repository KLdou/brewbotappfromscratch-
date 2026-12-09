namespace BrewBotApp.Application.BrewPlans.Models.Commands;

public sealed record SetBrewPlanEquipmentCommand(
    string IdempotencyKey,
    Guid BrewPlanId,
    long ExpectedConcurrencyVersion,
    IReadOnlyList<BrewPlanEquipmentSelectionInput> Equipment,
    string? RevisionName = null
);
