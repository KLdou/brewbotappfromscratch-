using BrewBotApp.Application.BrewSessions.Models.Commands;
using BrewBotApp.Application.BrewSessions.Models.Results;
using BrewBotApp.Application.Common.Commands;

namespace BrewBotApp.Application.BrewSessions.Commands;

public interface IBrewSessionBoilStepCommands
{
    Task<CommandResult<BrewSessionBoilStepResult>> ChangeBoilStepAsync(
        ChangeBrewSessionBoilStepCommand command,
        CancellationToken cancellationToken = default
    );
}
