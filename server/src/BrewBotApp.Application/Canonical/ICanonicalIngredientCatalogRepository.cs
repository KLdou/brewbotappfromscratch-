using BrewBotApp.Application.Canonical.Models.Queries;
using BrewBotApp.Application.Canonical.Models.Results;

namespace BrewBotApp.Application.Canonical;

public interface ICanonicalIngredientCatalogRepository
{
    Task<CanonicalIngredientDetails?> GetDetailsAsync(
        Guid canonicalIngredientId,
        bool includeInactive,
        CancellationToken cancellationToken = default
    );

    Task<CanonicalIngredientBrowsePage> BrowseAsync(
        CanonicalIngredientBrowseQuery query,
        CancellationToken cancellationToken = default
    );
}
