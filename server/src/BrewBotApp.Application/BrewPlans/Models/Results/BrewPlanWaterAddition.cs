namespace BrewBotApp.Application.BrewPlans.Models.Results;

public sealed record BrewPlanWaterAddition(
    Guid AdditionId,
    DateTimeOffset CreatedAt,
    BrewPlanIngredient Ingredient
);
