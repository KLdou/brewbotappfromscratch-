using BrewBotApp.Application.Common.Queries;
using BrewBotApp.Application.Inventory.Models.Queries;
using BrewBotApp.Application.Inventory.Models.Results;

namespace BrewBotApp.Application.Inventory.Matching;

public interface IInventoryMatchingQueries
{
    Task<QueryResult<InventoryPackageMatchResult>> MatchPackagesAsync(
        InventoryPackageMatchQuery query,
        CancellationToken cancellationToken = default
    );
}
