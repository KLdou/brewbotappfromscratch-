using BrewBotApp.Application.Canonical.Models.Queries;
using BrewBotApp.Application.Canonical.Models.Results;
using BrewBotApp.Application.Common.Queries;

namespace BrewBotApp.Application.Canonical.Queries;

public interface ICanonicalIngredientCatalogQueries
{
    Task<QueryResult<CanonicalIngredientDetails>> GetDetailsAsync(
        CanonicalIngredientDetailsQuery query,
        CancellationToken cancellationToken = default
    );

    Task<QueryResult<CanonicalIngredientBrowsePage>> BrowseAsync(
        CanonicalIngredientBrowseQuery query,
        CancellationToken cancellationToken = default
    );
}
