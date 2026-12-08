using BrewBotApp.Application.Canonical.Models.Queries;
using BrewBotApp.Application.Canonical.Models.Results;
using BrewBotApp.Application.Common.Queries;

namespace BrewBotApp.Application.Canonical.Queries;

public interface IBeerStyleQueries
{
    Task<QueryResult<BeerStylePage>> SearchStylesAsync(
        BeerStyleSearchQuery query,
        CancellationToken cancellationToken = default
    );

    Task<QueryResult<BeerStyleDetails>> GetStyleDetailsAsync(
        BeerStyleDetailsQuery query,
        CancellationToken cancellationToken = default
    );
}
