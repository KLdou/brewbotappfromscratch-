using BrewBotApp.Application.Common.Queries;
using BrewBotApp.Application.Equipment.Models.Queries;
using BrewBotApp.Application.Equipment.Models.Results;

namespace BrewBotApp.Application.Equipment;

public interface IEquipmentRepository
{
    Task<QueryResult<EquipmentPage>> ListEquipmentAsync(
        Guid ownerId,
        EquipmentListQuery query,
        CancellationToken cancellationToken = default
    );
    Task<QueryResult<EquipmentDetails>> GetEquipmentAsync(
        Guid ownerId,
        EquipmentDetailsQuery query,
        CancellationToken cancellationToken = default
    );
}
