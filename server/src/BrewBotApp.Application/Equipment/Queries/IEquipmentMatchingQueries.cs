using BrewBotApp.Application.Common.Queries;
using BrewBotApp.Application.Equipment.Models.Queries;
using BrewBotApp.Application.Equipment.Models.Results;

namespace BrewBotApp.Application.Equipment.Queries;

public interface IEquipmentMatchingQueries
{
    Task<QueryResult<EquipmentMatchResult>> MatchEquipmentAsync(
        EquipmentMatchQuery query,
        CancellationToken cancellationToken = default
    );
}
