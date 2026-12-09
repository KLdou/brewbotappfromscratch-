namespace BrewBotApp.Application.BrewPlans.Models.Commands;

public sealed record PreparedBrewPlanEquipmentSelection(
    Guid EquipmentId,
    string Role,
    Guid? PowerId
);
