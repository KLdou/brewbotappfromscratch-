using BrewBotApp.Application.BrewSessions.Models.Commands;
using BrewBotApp.Application.BrewSessions.Models.Results;
using BrewBotApp.Application.Common.Commands;

namespace BrewBotApp.Application.BrewSessions.Commands;

public interface IBrewSessionPostBrewCommands
{
    Task<CommandResult<TransitionBrewSessionStageResult>> TransitionStageAsync(
        TransitionBrewSessionStageCommand command,
        CancellationToken cancellationToken = default
    );

    Task<CommandResult<RecordBrewEquipmentTransferResult>> RecordEquipmentTransferAsync(
        RecordBrewEquipmentTransferCommand command,
        CancellationToken cancellationToken = default
    );

    Task<CommandResult<RecordBrewPackagingResult>> RecordPackagingAsync(
        RecordBrewPackagingCommand command,
        CancellationToken cancellationToken = default
    );

    Task<CommandResult<CompleteBrewSessionResult>> CompleteSessionAsync(
        CompleteBrewSessionCommand command,
        CancellationToken cancellationToken = default
    );

    Task<CommandResult<CancelBrewSessionResult>> CancelSessionAsync(
        CancelBrewSessionCommand command,
        CancellationToken cancellationToken = default
    );
}
