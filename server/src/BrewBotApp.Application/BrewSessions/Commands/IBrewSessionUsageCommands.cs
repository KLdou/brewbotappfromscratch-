using BrewBotApp.Application.BrewSessions.Models.Commands;
using BrewBotApp.Application.BrewSessions.Models.Results;
using BrewBotApp.Application.Common.Commands;

namespace BrewBotApp.Application.BrewSessions.Commands;

public interface IBrewSessionUsageCommands
{
    Task<CommandResult<BrewIngredientUsageOperationResult>> RecordIngredientUsageAsync(
        RecordBrewIngredientUsageCommand command,
        CancellationToken cancellationToken = default
    );

    Task<CommandResult<BrewIngredientUsageOperationResult>> CorrectIngredientUsageAsync(
        CorrectBrewIngredientUsageCommand command,
        CancellationToken cancellationToken = default
    );

    Task<CommandResult<BrewIngredientUsageOperationResult>> AssociateStandaloneTransactionAsync(
        AssociateBrewUsageTransactionCommand command,
        CancellationToken cancellationToken = default
    );
}
