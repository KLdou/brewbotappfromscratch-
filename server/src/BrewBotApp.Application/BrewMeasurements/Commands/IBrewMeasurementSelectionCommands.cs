using BrewBotApp.Application.BrewMeasurements.Models.Commands;
using BrewBotApp.Application.BrewMeasurements.Models.Results;
using BrewBotApp.Application.Common.Commands;

namespace BrewBotApp.Application.BrewMeasurements.Commands;

public interface IBrewMeasurementSelectionCommands
{
    Task<CommandResult<BrewMeasurementSelectionResult>> ChangeSelectionAsync(
        ChangeBrewMeasurementSelectionCommand command,
        CancellationToken cancellationToken = default
    );

    Task<CommandResult<BrewMeasurementCorrectionResult>> CorrectAsync(
        CorrectBrewMeasurementCommand command,
        CancellationToken cancellationToken = default
    );
}
