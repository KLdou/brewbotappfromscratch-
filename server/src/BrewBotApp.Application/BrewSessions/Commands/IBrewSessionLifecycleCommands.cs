using BrewBotApp.Application.BrewSessions.Models.Commands;
using BrewBotApp.Application.BrewSessions.Models.Results;
using BrewBotApp.Application.Common.Commands;

namespace BrewBotApp.Application.BrewSessions.Commands;

public interface IBrewSessionLifecycleCommands
{
    Task<CommandResult<StartBrewSessionResult>> StartSessionAsync(
        StartBrewSessionCommand command,
        CancellationToken cancellationToken = default
    );

    Task<CommandResult<UpdateBrewSessionMetadataResult>> UpdateSessionMetadataAsync(
        UpdateBrewSessionMetadataCommand command,
        CancellationToken cancellationToken = default
    );
}
