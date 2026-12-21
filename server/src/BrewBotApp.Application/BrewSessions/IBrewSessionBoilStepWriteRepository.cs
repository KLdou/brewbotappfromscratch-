using BrewBotApp.Application.BrewSessions.Models.Commands;
using BrewBotApp.Application.BrewSessions.Models.Results;
using BrewBotApp.Application.Common.Commands;

namespace BrewBotApp.Application.BrewSessions;

public interface IBrewSessionBoilStepWriteRepository
{
    Task<CommandResult<BrewSessionBoilStepResult>> ChangeBoilStepAsync(
        Guid ownerId,
        PreparedChangeBrewSessionBoilStep command,
        CancellationToken cancellationToken = default
    );
}
