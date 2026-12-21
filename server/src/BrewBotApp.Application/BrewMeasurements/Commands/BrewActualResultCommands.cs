using BrewBotApp.Application.BrewMeasurements.Models.Commands;
using BrewBotApp.Application.BrewMeasurements.Models.Results;
using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Application.Common.Identity;

namespace BrewBotApp.Application.BrewMeasurements.Commands;

public sealed class BrewActualResultCommands(
    ICommandAccessService commandAccessService,
    IBrewActualResultWriteRepository repository
) : IBrewActualResultCommands
{
    private readonly ICommandAccessService commandAccessService =
        commandAccessService ?? throw new ArgumentNullException(nameof(commandAccessService));
    private readonly IBrewActualResultWriteRepository repository =
        repository ?? throw new ArgumentNullException(nameof(repository));

    public Task<CommandResult<BrewActualResultCommandResult>> RecalculateAsync(
        RecalculateBrewActualResultCommand command,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();

        var (ownerId, accessError) = this.commandAccessService.CheckMutationAccess(
            cancellationToken
        );
        if (accessError is not null)
        {
            return Task.FromResult(
                CommandResult<BrewActualResultCommandResult>.Failure(accessError)
            );
        }

        if (
            !BrewActualResultValidation.TryValidateRecalculate(
                command,
                out var normalized,
                out var validationError
            )
        )
        {
            return Task.FromResult(
                CommandResult<BrewActualResultCommandResult>.Failure(validationError!)
            );
        }

        var requestHash = BrewActualResultHash.ComputeRecalculateHash(normalized!);
        return this.repository.RecalculateAsync(
            ownerId,
            new PreparedRecalculateBrewActualResult(normalized!, requestHash),
            cancellationToken
        );
    }
}
