using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Application.Common.Identity;
using BrewBotApp.Application.Equipment.Models.Commands;
using BrewBotApp.Application.Equipment.Models.Results;

namespace BrewBotApp.Application.Equipment.Commands;

public sealed class EquipmentCommands : IEquipmentCommands
{
    private readonly IEquipmentWriteRepository writeRepository;
    private readonly IApplicationActorContext actorContext;

    public EquipmentCommands(
        IEquipmentWriteRepository writeRepository,
        IApplicationActorContext actorContext
    )
    {
        this.writeRepository =
            writeRepository ?? throw new ArgumentNullException(nameof(writeRepository));
        this.actorContext = actorContext ?? throw new ArgumentNullException(nameof(actorContext));
    }

    public async Task<CommandResult<CreateEquipmentResult>> CreateEquipmentAsync(
        CreateEquipmentCommand command,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();

        var ownerId = this.actorContext.UserId;
        if (ownerId == Guid.Empty)
        {
            return CommandResult<CreateEquipmentResult>.Failure(
                new CommandError(CommandFailureKind.AuthenticationRequired)
            );
        }

        if (command is null)
        {
            return CommandResult<CreateEquipmentResult>.Failure(
                new CommandError(CommandFailureKind.InvalidRequest, "command")
            );
        }

        if (
            !EquipmentCommandValidation.TryValidateIdempotencyKey(
                command.IdempotencyKey,
                out var normalizedKey,
                out var keyError
            )
        )
        {
            return CommandResult<CreateEquipmentResult>.Failure(keyError!);
        }

        if (
            !EquipmentCommandValidation.TryCanonicalizeVocabulary(
                command.Kind,
                EquipmentCommandValidation.AllowedKinds,
                "Kind",
                out var kind,
                out var kindError
            )
        )
        {
            return CommandResult<CreateEquipmentResult>.Failure(kindError!);
        }

        if (
            !EquipmentCommandValidation.TryNormalizeName(
                command.Name,
                out var name,
                out var nameError
            )
        )
        {
            return CommandResult<CreateEquipmentResult>.Failure(nameError!);
        }

        var operationalStatus = "Unknown";
        if (!string.IsNullOrWhiteSpace(command.OperationalStatus))
        {
            if (
                !EquipmentCommandValidation.TryCanonicalizeVocabulary(
                    command.OperationalStatus,
                    EquipmentCommandValidation.AllowedOperationalStatuses,
                    "OperationalStatus",
                    out operationalStatus,
                    out var statusError
                )
            )
            {
                return CommandResult<CreateEquipmentResult>.Failure(statusError!);
            }
        }

        if (
            !EquipmentCommandValidation.TryNormalizeStatusNote(
                command.StatusNote,
                out var statusNote,
                out var statusNoteError
            )
        )
        {
            return CommandResult<CreateEquipmentResult>.Failure(statusNoteError!);
        }

        if (
            !EquipmentCommandValidation.TryNormalizeNonNegativeDecimal(
                command.CapacityMl,
                "CapacityMl",
                out var capacityMl,
                out var decimalError
            )
            || !EquipmentCommandValidation.TryNormalizeNonNegativeDecimal(
                command.WorkingMinMl,
                "WorkingMinMl",
                out var workingMinMl,
                out decimalError
            )
            || !EquipmentCommandValidation.TryNormalizeNonNegativeDecimal(
                command.WorkingRecommendedMl,
                "WorkingRecommendedMl",
                out var workingRecommendedMl,
                out decimalError
            )
            || !EquipmentCommandValidation.TryNormalizeNonNegativeDecimal(
                command.WorkingMaxMl,
                "WorkingMaxMl",
                out var workingMaxMl,
                out decimalError
            )
            || !EquipmentCommandValidation.TryNormalizeNonNegativeDecimal(
                command.FermentationMaxMl,
                "FermentationMaxMl",
                out var fermentationMaxMl,
                out decimalError
            )
            || !EquipmentCommandValidation.TryNormalizeNonNegativeDecimal(
                command.BoilOffMlPerHour,
                "BoilOffMlPerHour",
                out var boilOffMlPerHour,
                out decimalError
            )
        )
        {
            return CommandResult<CreateEquipmentResult>.Failure(decimalError!);
        }

        var boundsError = EquipmentVolumeBounds.Validate(
            capacityMl,
            workingMinMl,
            workingRecommendedMl,
            workingMaxMl,
            fermentationMaxMl
        );
        if (boundsError is not null)
        {
            return CommandResult<CreateEquipmentResult>.Failure(boundsError);
        }

        if (
            !EquipmentCommandValidation.TryNormalizeNotes(
                command.Notes,
                out var notes,
                out var notesError
            )
        )
        {
            return CommandResult<CreateEquipmentResult>.Failure(notesError!);
        }

        if (
            !EquipmentCommandValidation.TryNormalizePowerWatts(
                command.PowerWatts,
                required: false,
                out var powerWatts,
                out var powerError
            )
        )
        {
            return CommandResult<CreateEquipmentResult>.Failure(powerError!);
        }

        var requestHash = EquipmentCreateRequestHash.Compute(
            kind,
            name,
            operationalStatus,
            statusNote,
            capacityMl,
            workingMinMl,
            workingRecommendedMl,
            workingMaxMl,
            fermentationMaxMl,
            boilOffMlPerHour,
            notes,
            powerWatts
        );

        var prepared = new PreparedCreateEquipment(
            normalizedKey,
            requestHash,
            kind,
            name,
            operationalStatus,
            statusNote,
            capacityMl,
            workingMinMl,
            workingRecommendedMl,
            workingMaxMl,
            fermentationMaxMl,
            boilOffMlPerHour,
            notes,
            powerWatts
        );

        return await this.writeRepository.CreateEquipmentAsync(
            ownerId,
            prepared,
            cancellationToken
        );
    }

    public async Task<CommandResult<UpdateEquipmentResult>> UpdateEquipmentAsync(
        UpdateEquipmentCommand command,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();

        var ownerId = this.actorContext.UserId;
        if (ownerId == Guid.Empty)
        {
            return CommandResult<UpdateEquipmentResult>.Failure(
                new CommandError(CommandFailureKind.AuthenticationRequired)
            );
        }

        if (command is null)
        {
            return CommandResult<UpdateEquipmentResult>.Failure(
                new CommandError(CommandFailureKind.InvalidRequest, "command")
            );
        }

        if (
            !EquipmentCommandValidation.TryValidateIdempotencyKey(
                command.IdempotencyKey,
                out var normalizedKey,
                out var keyError
            )
        )
        {
            return CommandResult<UpdateEquipmentResult>.Failure(keyError!);
        }

        if (command.EquipmentId == Guid.Empty)
        {
            return CommandResult<UpdateEquipmentResult>.Failure(
                new CommandError(CommandFailureKind.InvalidRequest, "EquipmentId")
            );
        }

        if (!HasAnyPatch(command))
        {
            return CommandResult<UpdateEquipmentResult>.Failure(
                new CommandError(CommandFailureKind.InvalidRequest, "command")
            );
        }

        if (
            !EquipmentCommandValidation.TryNormalizeNamePatch(
                command.Name,
                out var namePatch,
                out var fieldError
            )
            || !EquipmentCommandValidation.TryNormalizeOperationalStatusPatch(
                command.OperationalStatus,
                out var statusPatch,
                out fieldError
            )
            || !EquipmentCommandValidation.TryNormalizeStatusNotePatch(
                command.StatusNote,
                out var statusNotePatch,
                out fieldError
            )
            || !EquipmentCommandValidation.TryNormalizeDecimalPatch(
                command.CapacityMl,
                "CapacityMl",
                out var capacityPatch,
                out fieldError
            )
            || !EquipmentCommandValidation.TryNormalizeDecimalPatch(
                command.WorkingMinMl,
                "WorkingMinMl",
                out var workingMinPatch,
                out fieldError
            )
            || !EquipmentCommandValidation.TryNormalizeDecimalPatch(
                command.WorkingRecommendedMl,
                "WorkingRecommendedMl",
                out var workingRecPatch,
                out fieldError
            )
            || !EquipmentCommandValidation.TryNormalizeDecimalPatch(
                command.WorkingMaxMl,
                "WorkingMaxMl",
                out var workingMaxPatch,
                out fieldError
            )
            || !EquipmentCommandValidation.TryNormalizeDecimalPatch(
                command.FermentationMaxMl,
                "FermentationMaxMl",
                out var fermMaxPatch,
                out fieldError
            )
            || !EquipmentCommandValidation.TryNormalizeDecimalPatch(
                command.BoilOffMlPerHour,
                "BoilOffMlPerHour",
                out var boilOffPatch,
                out fieldError
            )
            || !EquipmentCommandValidation.TryNormalizeNotesPatch(
                command.Notes,
                out var notesPatch,
                out fieldError
            )
        )
        {
            return CommandResult<UpdateEquipmentResult>.Failure(fieldError!);
        }

        var boundsError = EquipmentVolumeBounds.Validate(
            capacityPatch.IsSpecified ? capacityPatch.Value : null,
            workingMinPatch.IsSpecified ? workingMinPatch.Value : null,
            workingRecPatch.IsSpecified ? workingRecPatch.Value : null,
            workingMaxPatch.IsSpecified ? workingMaxPatch.Value : null,
            fermMaxPatch.IsSpecified ? fermMaxPatch.Value : null
        );
        if (boundsError is not null)
        {
            return CommandResult<UpdateEquipmentResult>.Failure(boundsError);
        }

        if (command.ExpectedConcurrencyVersion <= 0)
        {
            return CommandResult<UpdateEquipmentResult>.Failure(
                new CommandError(CommandFailureKind.InvalidRequest, "ExpectedConcurrencyVersion")
            );
        }

        var requestHash = EquipmentUpdateRequestHash.Compute(
            command.EquipmentId,
            command.ExpectedConcurrencyVersion,
            namePatch,
            statusPatch,
            statusNotePatch,
            capacityPatch,
            workingMinPatch,
            workingRecPatch,
            workingMaxPatch,
            fermMaxPatch,
            boilOffPatch,
            notesPatch
        );

        var prepared = new PreparedUpdateEquipment(
            normalizedKey,
            requestHash,
            command.EquipmentId,
            command.ExpectedConcurrencyVersion,
            namePatch,
            statusPatch,
            statusNotePatch,
            capacityPatch,
            workingMinPatch,
            workingRecPatch,
            workingMaxPatch,
            fermMaxPatch,
            boilOffPatch,
            notesPatch
        );

        return await this.writeRepository.UpdateEquipmentAsync(
            ownerId,
            prepared,
            cancellationToken
        );
    }

    public async Task<CommandResult<SetEquipmentPowersResult>> SetEquipmentPowersAsync(
        SetEquipmentPowersCommand command,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();

        var ownerId = this.actorContext.UserId;
        if (ownerId == Guid.Empty)
        {
            return CommandResult<SetEquipmentPowersResult>.Failure(
                new CommandError(CommandFailureKind.AuthenticationRequired)
            );
        }

        if (command is null)
        {
            return CommandResult<SetEquipmentPowersResult>.Failure(
                new CommandError(CommandFailureKind.InvalidRequest, "command")
            );
        }

        if (
            !EquipmentCommandValidation.TryValidateIdempotencyKey(
                command.IdempotencyKey,
                out var normalizedKey,
                out var keyError
            )
        )
        {
            return CommandResult<SetEquipmentPowersResult>.Failure(keyError!);
        }

        if (command.EquipmentId == Guid.Empty)
        {
            return CommandResult<SetEquipmentPowersResult>.Failure(
                new CommandError(CommandFailureKind.InvalidRequest, "EquipmentId")
            );
        }

        if (
            !EquipmentCommandValidation.TryNormalizePowerWatts(
                command.PowerWatts,
                required: true,
                out var normalizedPowers,
                out var powerError
            )
        )
        {
            return CommandResult<SetEquipmentPowersResult>.Failure(powerError!);
        }

        if (command.ExpectedConcurrencyVersion <= 0)
        {
            return CommandResult<SetEquipmentPowersResult>.Failure(
                new CommandError(CommandFailureKind.InvalidRequest, "ExpectedConcurrencyVersion")
            );
        }

        var requestHash = EquipmentSetPowersRequestHash.Compute(
            command.EquipmentId,
            command.ExpectedConcurrencyVersion,
            normalizedPowers
        );

        var prepared = new PreparedSetEquipmentPowers(
            normalizedKey,
            requestHash,
            command.EquipmentId,
            command.ExpectedConcurrencyVersion,
            normalizedPowers
        );

        return await this.writeRepository.SetEquipmentPowersAsync(
            ownerId,
            prepared,
            cancellationToken
        );
    }

    public async Task<CommandResult<ArchiveEquipmentResult>> ArchiveEquipmentAsync(
        ArchiveEquipmentCommand command,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();

        var ownerId = this.actorContext.UserId;
        if (ownerId == Guid.Empty)
        {
            return CommandResult<ArchiveEquipmentResult>.Failure(
                new CommandError(CommandFailureKind.AuthenticationRequired)
            );
        }

        if (command is null)
        {
            return CommandResult<ArchiveEquipmentResult>.Failure(
                new CommandError(CommandFailureKind.InvalidRequest, "command")
            );
        }

        if (
            !EquipmentCommandValidation.TryValidateIdempotencyKey(
                command.IdempotencyKey,
                out var normalizedKey,
                out var keyError
            )
        )
        {
            return CommandResult<ArchiveEquipmentResult>.Failure(keyError!);
        }

        if (command.EquipmentId == Guid.Empty)
        {
            return CommandResult<ArchiveEquipmentResult>.Failure(
                new CommandError(CommandFailureKind.InvalidRequest, "EquipmentId")
            );
        }

        if (
            !EquipmentCommandValidation.TryNormalizeReason(
                command.Reason,
                out var reason,
                out var reasonError
            )
        )
        {
            return CommandResult<ArchiveEquipmentResult>.Failure(reasonError!);
        }

        if (command.ExpectedConcurrencyVersion <= 0)
        {
            return CommandResult<ArchiveEquipmentResult>.Failure(
                new CommandError(CommandFailureKind.InvalidRequest, "ExpectedConcurrencyVersion")
            );
        }

        var requestHash = EquipmentArchiveRequestHash.Compute(
            command.EquipmentId,
            command.ExpectedConcurrencyVersion,
            reason
        );

        var prepared = new PreparedArchiveEquipment(
            normalizedKey,
            requestHash,
            command.EquipmentId,
            command.ExpectedConcurrencyVersion,
            reason
        );

        return await this.writeRepository.ArchiveEquipmentAsync(
            ownerId,
            prepared,
            cancellationToken
        );
    }

    private static bool HasAnyPatch(UpdateEquipmentCommand command) =>
        command.Name.IsSpecified
        || command.OperationalStatus.IsSpecified
        || command.StatusNote.IsSpecified
        || command.CapacityMl.IsSpecified
        || command.WorkingMinMl.IsSpecified
        || command.WorkingRecommendedMl.IsSpecified
        || command.WorkingMaxMl.IsSpecified
        || command.FermentationMaxMl.IsSpecified
        || command.BoilOffMlPerHour.IsSpecified
        || command.Notes.IsSpecified;
}
