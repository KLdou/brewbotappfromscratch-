using BrewBotApp.Application.BrewMeasurements.Models.Commands;
using BrewBotApp.Application.BrewMeasurements.Models.Results;
using BrewBotApp.Application.Common.Commands;

namespace BrewBotApp.Application.BrewMeasurements.Commands;

public interface IBrewMeasurementCommands
{
    Task<CommandResult<BrewMeasurementWriteResult>> RecordAsync(
        RecordBrewMeasurementCommand command,
        CancellationToken cancellationToken = default
    );

    Task<CommandResult<BrewMeasurementWriteResult>> ReviseAsync(
        ReviseBrewMeasurementCommand command,
        CancellationToken cancellationToken = default
    );
}
