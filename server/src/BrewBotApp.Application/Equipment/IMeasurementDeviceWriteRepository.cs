using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Application.Equipment.Models.Commands;
using BrewBotApp.Application.Equipment.Models.Results;

namespace BrewBotApp.Application.Equipment;

public interface IMeasurementDeviceWriteRepository
{
    Task<CommandResult<CreateMeasurementDeviceResult>> CreateDeviceAsync(
        Guid ownerId,
        PreparedCreateMeasurementDevice create,
        CancellationToken cancellationToken = default
    );

    Task<CommandResult<UpdateMeasurementDeviceResult>> UpdateDeviceAsync(
        Guid ownerId,
        PreparedUpdateMeasurementDevice update,
        CancellationToken cancellationToken = default
    );
}
