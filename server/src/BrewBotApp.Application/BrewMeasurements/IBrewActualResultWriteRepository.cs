using BrewBotApp.Application.BrewMeasurements.Models.Commands;
using BrewBotApp.Application.BrewMeasurements.Models.Results;
using BrewBotApp.Application.Common.Commands;

namespace BrewBotApp.Application.BrewMeasurements;

public interface IBrewActualResultWriteRepository
{
    Task<CommandResult<BrewActualResultCommandResult>> RecalculateAsync(
        Guid ownerId,
        PreparedRecalculateBrewActualResult command,
        CancellationToken cancellationToken = default
    );
}
