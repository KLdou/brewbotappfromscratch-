using BrewBotApp.Application.Common.Queries;
using BrewBotApp.Application.Recipes.Models.Queries;
using BrewBotApp.Application.Recipes.Models.Results;

namespace BrewBotApp.Application.Recipes;

public interface IRecipeRepository
{
    Task<QueryResult<RecipePage>> ListRecipesAsync(
        Guid ownerId,
        RecipeListQuery query,
        CancellationToken cancellationToken = default
    );

    Task<QueryResult<RecipeDetails>> GetVersionAsync(
        Guid ownerId,
        RecipeVersionQuery query,
        CancellationToken cancellationToken = default
    );
}
