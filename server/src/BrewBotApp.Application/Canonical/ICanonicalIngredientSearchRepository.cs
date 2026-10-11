using BrewBotApp.Application.Canonical.Models.Queries;
using BrewBotApp.Application.Canonical.Models.Results;

namespace BrewBotApp.Application.Canonical;

public interface ICanonicalIngredientSearchRepository
{
    Task<int> CountMatchesAsync(
        CanonicalIngredientSearchQuery query,
        CancellationToken cancellationToken = default
    );

    Task<IReadOnlyList<CanonicalIngredientCandidate>> ListMatchesAsync(
        CanonicalIngredientSearchQuery query,
        CancellationToken cancellationToken = default
    );
}
