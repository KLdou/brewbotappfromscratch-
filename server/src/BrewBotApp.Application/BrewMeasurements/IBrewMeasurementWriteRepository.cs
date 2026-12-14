using BrewBotApp.Application.BrewMeasurements.Models.Commands;
using BrewBotApp.Application.BrewMeasurements.Models.Results;
using BrewBotApp.Application.Common.Commands;

namespace BrewBotApp.Application.BrewMeasurements;

public interface IBrewMeasurementWriteRepository
{
    Task<CommandResult<BrewMeasurementWriteResult>> RecordAsync(
        Guid ownerId,
        PreparedRecordBrewMeasurement command,
        CancellationToken cancellationToken = default
    );

    Task<CommandResult<BrewMeasurementWriteResult>> ReviseAsync(
        Guid ownerId,
        PreparedReviseBrewMeasurement command,
        CancellationToken cancellationToken = default
    );
}
