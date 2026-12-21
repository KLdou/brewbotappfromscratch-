using BrewBotApp.Application.BrewMeasurements.Models.Commands;
using BrewBotApp.Application.BrewMeasurements.Models.Results;
using BrewBotApp.Application.Common.Commands;

namespace BrewBotApp.Application.BrewMeasurements.Commands;

public interface IBrewActualResultCommands
{
    Task<CommandResult<BrewActualResultCommandResult>> RecalculateAsync(
        RecalculateBrewActualResultCommand command,
        CancellationToken cancellationToken = default
    );
}
