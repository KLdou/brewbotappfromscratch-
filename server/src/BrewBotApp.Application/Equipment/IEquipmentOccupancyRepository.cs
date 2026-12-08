using BrewBotApp.Application.Common.Queries;
using BrewBotApp.Application.Equipment.Models.Queries;
using BrewBotApp.Application.Equipment.Models.Results;

namespace BrewBotApp.Application.Equipment;

public interface IEquipmentOccupancyRepository
{
    Task<QueryResult<EquipmentOccupancyPage>> ListOccupancyAsync(
        Guid ownerId,
        EquipmentOccupancyQuery query,
        CancellationToken cancellationToken = default
    );
}
