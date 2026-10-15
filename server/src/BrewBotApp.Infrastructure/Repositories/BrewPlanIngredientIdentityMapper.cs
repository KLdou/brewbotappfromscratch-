using BrewBotApp.Application.Common.Models.Ingredients;

namespace BrewBotApp.Infrastructure.Repositories;

public static class BrewPlanIngredientIdentityMapper
{
    public static IngredientIdentity Create(
        Guid? canonicalIngredientId,
        string? canonicalKind,
        string? declaredIngredientKind
    ) =>
        new(
            canonicalIngredientId.HasValue ? canonicalKind : declaredIngredientKind,
            canonicalIngredientId
        );
}
