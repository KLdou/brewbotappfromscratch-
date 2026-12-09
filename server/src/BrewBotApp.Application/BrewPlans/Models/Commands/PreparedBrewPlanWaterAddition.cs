namespace BrewBotApp.Application.BrewPlans.Models.Commands;

public sealed record PreparedBrewPlanWaterAddition(
    int? LinkedIngredientIndex,
    PreparedBrewPlanIngredient? InlineIngredient
);
