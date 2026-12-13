using BrewBotApp.Application.BrewSessions.Models.Commands;
using BrewBotApp.Application.BrewSessions.Models.Results;
using BrewBotApp.Application.Common.Commands;

namespace BrewBotApp.Application.BrewSessions;

public interface IBrewSessionWriteRepository
{
    Task<CommandResult<StartBrewSessionResult>> StartSessionAsync(
        Guid ownerId,
        PreparedStartBrewSession command,
        CancellationToken cancellationToken = default
    );

    Task<CommandResult<UpdateBrewSessionMetadataResult>> UpdateSessionMetadataAsync(
        Guid ownerId,
        PreparedUpdateBrewSessionMetadata command,
        CancellationToken cancellationToken = default
    );

    Task<CommandResult<BrewSessionStepTransitionResult>> StartStepAsync(
        Guid ownerId,
        PreparedStartBrewSessionStep command,
        CancellationToken cancellationToken = default
    );

    Task<CommandResult<BrewSessionStepTransitionResult>> CompleteStepAsync(
        Guid ownerId,
        PreparedCompleteBrewSessionStep command,
        CancellationToken cancellationToken = default
    );

    Task<CommandResult<BrewSessionStepTransitionResult>> ReportTemperatureReachedAsync(
        Guid ownerId,
        PreparedReportBrewTemperatureReached command,
        CancellationToken cancellationToken = default
    );

    Task<CommandResult<BrewSessionStepTransitionResult>> CorrectStepTimingAsync(
        Guid ownerId,
        PreparedCorrectBrewSessionStepTiming command,
        CancellationToken cancellationToken = default
    );
}
