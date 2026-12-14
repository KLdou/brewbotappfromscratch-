using BrewBotApp.Application.BrewMeasurements.Models.Commands;
using BrewBotApp.Application.BrewMeasurements.Models.Results;
using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Application.Common.Identity;

namespace BrewBotApp.Application.BrewMeasurements.Commands;

public sealed class BrewMeasurementSelectionCommands(
    ICommandAccessService commandAccessService,
    IBrewMeasurementSelectionWriteRepository repository
) : IBrewMeasurementSelectionCommands
{
    private readonly ICommandAccessService commandAccessService =
        commandAccessService ?? throw new ArgumentNullException(nameof(commandAccessService));
    private readonly IBrewMeasurementSelectionWriteRepository repository =
        repository ?? throw new ArgumentNullException(nameof(repository));

    public Task<CommandResult<BrewMeasurementSelectionResult>> ChangeSelectionAsync(
        ChangeBrewMeasurementSelectionCommand command,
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
                CommandResult<BrewMeasurementSelectionResult>.Failure(accessError)
            );
        }

        if (
            !BrewMeasurementSelectionValidation.TryValidateChangeSelection(
                command,
                out var normalized,
                out var validationError
            )
        )
        {
            return Task.FromResult(
                CommandResult<BrewMeasurementSelectionResult>.Failure(validationError!)
            );
        }

        var requestHash = BrewMeasurementSelectionHash.ComputeChangeSelectionHash(normalized!);
        return this.repository.ChangeSelectionAsync(
            ownerId,
            new PreparedChangeBrewMeasurementSelection(normalized!, requestHash),
            cancellationToken
        );
    }

    public Task<CommandResult<BrewMeasurementCorrectionResult>> CorrectAsync(
        CorrectBrewMeasurementCommand command,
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
                CommandResult<BrewMeasurementCorrectionResult>.Failure(accessError)
            );
        }

        if (
            !BrewMeasurementSelectionValidation.TryValidateCorrect(
                command,
                out var normalized,
                out var validationError
            )
        )
        {
            return Task.FromResult(
                CommandResult<BrewMeasurementCorrectionResult>.Failure(validationError!)
            );
        }

        var requestHash = BrewMeasurementSelectionHash.ComputeCorrectHash(normalized!);
        return this.repository.CorrectAsync(
            ownerId,
            new PreparedCorrectBrewMeasurement(normalized!, requestHash),
            cancellationToken
        );
    }
}
