using BrewBotApp.Application.BrewSessions.Models.Commands;
using BrewBotApp.Application.BrewSessions.Models.Results;
using BrewBotApp.Application.Common.Commands;

namespace BrewBotApp.Application.BrewSessions;

public interface IBrewSessionPostBrewWriteRepository
{
    Task<CommandResult<TransitionBrewSessionStageResult>> TransitionStageAsync(
        Guid ownerId,
        PreparedTransitionBrewSessionStage command,
        CancellationToken cancellationToken = default
    );

    Task<CommandResult<RecordBrewEquipmentTransferResult>> RecordEquipmentTransferAsync(
        Guid ownerId,
        PreparedRecordBrewEquipmentTransfer command,
        CancellationToken cancellationToken = default
    );

    Task<CommandResult<RecordBrewPackagingResult>> RecordPackagingAsync(
        Guid ownerId,
        PreparedRecordBrewPackaging command,
        CancellationToken cancellationToken = default
    );

    Task<CommandResult<CompleteBrewSessionResult>> CompleteSessionAsync(
        Guid ownerId,
        PreparedCompleteBrewSession command,
        CancellationToken cancellationToken = default
    );

    Task<CommandResult<CancelBrewSessionResult>> CancelSessionAsync(
        Guid ownerId,
        PreparedCancelBrewSession command,
        CancellationToken cancellationToken = default
    );
}
