namespace BrewBotApp.Application.BrewPlans.Models.Results;

public sealed record BrewPlanResources(
    BrewPlanResourceContext Context,
    IReadOnlyList<BrewPlanEquipmentSnapshot> Equipment,
    IReadOnlyList<BrewPlanWaterGroup> WaterGroups
);
