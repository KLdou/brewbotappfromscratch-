using BrewBotApp.Application.Canonical.Models.Queries;
using BrewBotApp.Application.Canonical.Models.Results;

namespace BrewBotApp.Application.Canonical;

public interface IBeerStyleReadRepository
{
    Task<BeerStylePage> SearchStylesAsync(
        BeerStyleSearchQuery query,
        CancellationToken cancellationToken = default
    );

    Task<BeerStyleDetails?> GetStyleDetailsAsync(
        Guid beerStyleId,
        bool includeInactive,
        CancellationToken cancellationToken = default
    );
}
