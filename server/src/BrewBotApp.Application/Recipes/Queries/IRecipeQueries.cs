using BrewBotApp.Application.Common.Queries;
using BrewBotApp.Application.Recipes.Models.Queries;
using BrewBotApp.Application.Recipes.Models.Results;

namespace BrewBotApp.Application.Recipes.Queries;

public interface IRecipeQueries
{
    Task<QueryResult<RecipePage>> ListRecipesAsync(
        RecipeListQuery query,
        CancellationToken cancellationToken = default
    );

    Task<QueryResult<RecipeDetails>> GetVersionAsync(
        RecipeVersionQuery query,
        CancellationToken cancellationToken = default
    );
}
