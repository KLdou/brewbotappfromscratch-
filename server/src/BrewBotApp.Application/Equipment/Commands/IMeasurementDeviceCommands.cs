using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Application.Equipment.Models.Commands;
using BrewBotApp.Application.Equipment.Models.Results;

namespace BrewBotApp.Application.Equipment.Commands;

public interface IMeasurementDeviceCommands
{
    Task<CommandResult<CreateMeasurementDeviceResult>> CreateDeviceAsync(
        CreateMeasurementDeviceCommand command,
        CancellationToken cancellationToken = default
    );

    Task<CommandResult<UpdateMeasurementDeviceResult>> UpdateDeviceAsync(
        UpdateMeasurementDeviceCommand command,
        CancellationToken cancellationToken = default
    );
}
