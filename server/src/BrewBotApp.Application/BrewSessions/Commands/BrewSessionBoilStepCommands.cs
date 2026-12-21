using BrewBotApp.Application.BrewSessions.Models.Commands;
using BrewBotApp.Application.BrewSessions.Models.Results;
using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Application.Common.Identity;

namespace BrewBotApp.Application.BrewSessions.Commands;

public sealed class BrewSessionBoilStepCommands(
    ICommandAccessService commandAccessService,
    IBrewSessionBoilStepWriteRepository repository
) : IBrewSessionBoilStepCommands
{
    private readonly ICommandAccessService commandAccessService =
        commandAccessService ?? throw new ArgumentNullException(nameof(commandAccessService));
    private readonly IBrewSessionBoilStepWriteRepository repository =
        repository ?? throw new ArgumentNullException(nameof(repository));

    public Task<CommandResult<BrewSessionBoilStepResult>> ChangeBoilStepAsync(
        ChangeBrewSessionBoilStepCommand command,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();

        var (ownerId, accessError) = this.commandAccessService.CheckMutationAccess(
            cancellationToken
        );
        if (accessError is not null)
        {
            return Task.FromResult(CommandResult<BrewSessionBoilStepResult>.Failure(accessError));
        }

        if (
            !BrewSessionBoilStepValidation.TryValidateChangeBoilStep(
                command,
                out var normalized,
                out var validationError
            )
        )
        {
            return Task.FromResult(
                CommandResult<BrewSessionBoilStepResult>.Failure(validationError!)
            );
        }

        var requestHash = BrewSessionBoilStepHash.ComputeChangeBoilStepHash(normalized!);
        return this.repository.ChangeBoilStepAsync(
            ownerId,
            new PreparedChangeBrewSessionBoilStep(normalized!, requestHash),
            cancellationToken
        );
    }
}
