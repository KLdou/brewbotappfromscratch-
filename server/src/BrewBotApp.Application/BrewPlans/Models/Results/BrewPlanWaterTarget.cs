namespace BrewBotApp.Application.BrewPlans.Models.Results;

public sealed record BrewPlanWaterTarget(
    BrewPlanWaterIonRange Ca,
    BrewPlanWaterIonRange Mg,
    BrewPlanWaterIonRange Na,
    BrewPlanWaterIonRange Cl,
    BrewPlanWaterIonRange So4,
    BrewPlanWaterIonRange Hco3
);
