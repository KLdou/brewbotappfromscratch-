using BrewBotApp.Application.BrewSessions.Models.Commands;
using BrewBotApp.Application.BrewSessions.Models.Results;
using BrewBotApp.Application.Common.Commands;

namespace BrewBotApp.Application.BrewSessions;

public interface IBrewSessionUsageWriteRepository
{
    Task<CommandResult<BrewIngredientUsageOperationResult>> RecordIngredientUsageAsync(
        Guid ownerId,
        PreparedRecordBrewIngredientUsage command,
        CancellationToken cancellationToken = default
    );

    Task<CommandResult<BrewIngredientUsageOperationResult>> CorrectIngredientUsageAsync(
        Guid ownerId,
        PreparedCorrectBrewIngredientUsage command,
        CancellationToken cancellationToken = default
    );

    Task<CommandResult<BrewIngredientUsageOperationResult>> AssociateStandaloneTransactionAsync(
        Guid ownerId,
        PreparedAssociateBrewUsageTransaction command,
        CancellationToken cancellationToken = default
    );
}
