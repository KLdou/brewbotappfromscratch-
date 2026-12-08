using BrewBotApp.Application.Common.Queries;
using BrewBotApp.Application.Recipes.Models.Queries;
using BrewBotApp.Application.Recipes.Models.Results;

namespace BrewBotApp.Application.Recipes.Queries;

public interface IRecipePreviewQueries
{
    Task<QueryResult<RecipePreviewResult>> PreviewAndCalculateAsync(
        RecipePreviewQuery query,
        CancellationToken cancellationToken = default
    );
}
