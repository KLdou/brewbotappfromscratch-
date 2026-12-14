using BrewBotApp.Application.BrewMeasurements.Models.Commands;
using BrewBotApp.Application.BrewMeasurements.Models.Results;
using BrewBotApp.Application.Common.Commands;

namespace BrewBotApp.Application.BrewMeasurements;

public interface IBrewMeasurementSelectionWriteRepository
{
    Task<CommandResult<BrewMeasurementSelectionResult>> ChangeSelectionAsync(
        Guid ownerId,
        PreparedChangeBrewMeasurementSelection command,
        CancellationToken cancellationToken = default
    );

    Task<CommandResult<BrewMeasurementCorrectionResult>> CorrectAsync(
        Guid ownerId,
        PreparedCorrectBrewMeasurement command,
        CancellationToken cancellationToken = default
    );
}
