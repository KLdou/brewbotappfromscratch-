using BrewBotApp.Application.Canonical.Models.Queries;
using BrewBotApp.Application.Canonical.Models.Results;
using BrewBotApp.Application.Common.Queries;

namespace BrewBotApp.Application.Canonical.Queries;

public interface ICanonicalIngredientQueries
{
    Task<QueryResult<CanonicalIngredientSearchPage>> SearchAsync(
        CanonicalIngredientSearchQuery query,
        CancellationToken cancellationToken = default
    );
}
