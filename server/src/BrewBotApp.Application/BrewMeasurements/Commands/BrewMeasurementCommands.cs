using BrewBotApp.Application.BrewMeasurements.Models.Commands;
using BrewBotApp.Application.BrewMeasurements.Models.Results;
using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Application.Common.Identity;

namespace BrewBotApp.Application.BrewMeasurements.Commands;

public sealed class BrewMeasurementCommands(
    ICommandAccessService commandAccessService,
    IBrewMeasurementWriteRepository repository
) : IBrewMeasurementCommands
{
    private readonly ICommandAccessService commandAccessService =
        commandAccessService ?? throw new ArgumentNullException(nameof(commandAccessService));
    private readonly IBrewMeasurementWriteRepository repository =
        repository ?? throw new ArgumentNullException(nameof(repository));

    public Task<CommandResult<BrewMeasurementWriteResult>> RecordAsync(
        RecordBrewMeasurementCommand command,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();

        var (ownerId, accessError) = this.commandAccessService.CheckMutationAccess(
            cancellationToken
        );
        if (accessError is not null)
        {
            return Task.FromResult(CommandResult<BrewMeasurementWriteResult>.Failure(accessError));
        }

        if (
            !BrewMeasurementWriteValidation.TryValidateRecord(
                command,
                out var normalized,
                out var validationError
            )
        )
        {
            return Task.FromResult(
                CommandResult<BrewMeasurementWriteResult>.Failure(validationError!)
            );
        }

        var requestHash = BrewMeasurementRequestHash.ComputeRecordHash(normalized!);
        return this.repository.RecordAsync(
            ownerId,
            new PreparedRecordBrewMeasurement(normalized!, requestHash),
            cancellationToken
        );
    }

    public Task<CommandResult<BrewMeasurementWriteResult>> ReviseAsync(
        ReviseBrewMeasurementCommand command,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();

        var (ownerId, accessError) = this.commandAccessService.CheckMutationAccess(
            cancellationToken
        );
        if (accessError is not null)
        {
            return Task.FromResult(CommandResult<BrewMeasurementWriteResult>.Failure(accessError));
        }

        if (
            !BrewMeasurementWriteValidation.TryValidateRevise(
                command,
                out var normalized,
                out var validationError
            )
        )
        {
            return Task.FromResult(
                CommandResult<BrewMeasurementWriteResult>.Failure(validationError!)
            );
        }

        var requestHash = BrewMeasurementRequestHash.ComputeReviseHash(normalized!);
        return this.repository.ReviseAsync(
            ownerId,
            new PreparedReviseBrewMeasurement(normalized!, requestHash),
            cancellationToken
        );
    }
}
