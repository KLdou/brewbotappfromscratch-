using BrewBotApp.Application.BrewSessions.Models.Queries;
using BrewBotApp.Application.BrewSessions.Models.Results;
using BrewBotApp.Application.Common.Queries;

namespace BrewBotApp.Application.BrewSessions.Queries;

public interface IBrewSessionPostBrewQueries
{
    Task<QueryResult<BrewSessionEquipmentUsesResult>> ListEquipmentUsesAsync(
        BrewSessionEquipmentUsesQuery query,
        CancellationToken cancellationToken = default
    );

    Task<QueryResult<BrewSessionPackagingSummary>> ListPackagingEntriesAsync(
        BrewSessionPackagingQuery query,
        CancellationToken cancellationToken = default
    );
}
