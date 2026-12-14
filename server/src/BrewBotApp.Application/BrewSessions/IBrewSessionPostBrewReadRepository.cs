using BrewBotApp.Application.BrewSessions.Models.Queries;
using BrewBotApp.Application.BrewSessions.Models.Results;
using BrewBotApp.Application.Common.Queries;

namespace BrewBotApp.Application.BrewSessions;

public interface IBrewSessionPostBrewReadRepository
{
    Task<QueryResult<BrewSessionEquipmentUsesResult>> ListEquipmentUsesAsync(
        Guid ownerId,
        BrewSessionEquipmentUsesQuery query,
        CancellationToken cancellationToken = default
    );

    Task<QueryResult<BrewSessionPackagingSummary>> ListPackagingEntriesAsync(
        Guid ownerId,
        BrewSessionPackagingQuery query,
        CancellationToken cancellationToken = default
    );
}
