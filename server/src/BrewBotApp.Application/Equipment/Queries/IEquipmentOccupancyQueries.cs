using BrewBotApp.Application.Common.Queries;
using BrewBotApp.Application.Equipment.Models.Queries;
using BrewBotApp.Application.Equipment.Models.Results;

namespace BrewBotApp.Application.Equipment.Queries;

public interface IEquipmentOccupancyQueries
{
    Task<QueryResult<EquipmentOccupancyPage>> ListOccupancyAsync(
        EquipmentOccupancyQuery query,
        CancellationToken cancellationToken = default
    );
}
