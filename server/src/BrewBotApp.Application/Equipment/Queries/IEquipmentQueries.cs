using BrewBotApp.Application.Common.Queries;
using BrewBotApp.Application.Equipment.Models.Queries;
using BrewBotApp.Application.Equipment.Models.Results;

namespace BrewBotApp.Application.Equipment.Queries;

public interface IEquipmentQueries
{
    Task<QueryResult<EquipmentPage>> ListEquipmentAsync(
        EquipmentListQuery query,
        CancellationToken cancellationToken = default
    );
    Task<QueryResult<EquipmentDetails>> GetEquipmentAsync(
        EquipmentDetailsQuery query,
        CancellationToken cancellationToken = default
    );
}
