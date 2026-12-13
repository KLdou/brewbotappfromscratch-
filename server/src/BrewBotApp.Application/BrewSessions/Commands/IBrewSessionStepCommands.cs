using BrewBotApp.Application.BrewSessions.Models.Commands;
using BrewBotApp.Application.BrewSessions.Models.Results;
using BrewBotApp.Application.Common.Commands;

namespace BrewBotApp.Application.BrewSessions.Commands;

public interface IBrewSessionStepCommands
{
    Task<CommandResult<BrewSessionStepTransitionResult>> StartStepAsync(
        StartBrewSessionStepCommand command,
        CancellationToken cancellationToken = default
    );

    Task<CommandResult<BrewSessionStepTransitionResult>> CompleteStepAsync(
        CompleteBrewSessionStepCommand command,
        CancellationToken cancellationToken = default
    );

    Task<CommandResult<BrewSessionStepTransitionResult>> ReportTemperatureReachedAsync(
        ReportBrewTemperatureReachedCommand command,
        CancellationToken cancellationToken = default
    );

    Task<CommandResult<BrewSessionStepTransitionResult>> CorrectStepTimingAsync(
        CorrectBrewSessionStepTimingCommand command,
        CancellationToken cancellationToken = default
    );
}
