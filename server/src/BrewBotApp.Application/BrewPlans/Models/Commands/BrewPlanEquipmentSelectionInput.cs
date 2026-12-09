namespace BrewBotApp.Application.BrewPlans.Models.Commands;

public sealed record BrewPlanEquipmentSelectionInput(
    Guid EquipmentId,
    string Role,
    Guid? PowerId = null
);
