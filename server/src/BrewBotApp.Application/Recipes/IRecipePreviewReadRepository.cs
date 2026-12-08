using BrewBotApp.Application.Recipes.Models.Results;

namespace BrewBotApp.Application.Recipes;

public interface IRecipePreviewReadRepository
{
    Task<
        IReadOnlyDictionary<Guid, RecipeCanonicalIngredientSummary>
    > GetCanonicalIngredientsByIdsAsync(
        IReadOnlyList<Guid> canonicalIngredientIds,
        CancellationToken cancellationToken = default
    );

    Task<RecipeCalculationPolicySummary?> GetCalculationPolicyAsync(
        Guid calculationPolicyId,
        CancellationToken cancellationToken = default
    );
}
