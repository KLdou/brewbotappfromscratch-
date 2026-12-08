using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Application.Common.Identity;
using BrewBotApp.Application.Equipment.Models.Commands;
using BrewBotApp.Application.Equipment.Models.Results;

namespace BrewBotApp.Application.Equipment.Commands;

public sealed class MeasurementDeviceCommands : IMeasurementDeviceCommands
{
    private readonly IMeasurementDeviceWriteRepository writeRepository;
    private readonly IApplicationActorContext actorContext;

    public MeasurementDeviceCommands(
        IMeasurementDeviceWriteRepository writeRepository,
        IApplicationActorContext actorContext
    )
    {
        this.writeRepository =
            writeRepository ?? throw new ArgumentNullException(nameof(writeRepository));
        this.actorContext = actorContext ?? throw new ArgumentNullException(nameof(actorContext));
    }

    public async Task<CommandResult<CreateMeasurementDeviceResult>> CreateDeviceAsync(
        CreateMeasurementDeviceCommand command,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();

        var ownerId = this.actorContext.UserId;
        if (ownerId == Guid.Empty)
        {
            return CommandResult<CreateMeasurementDeviceResult>.Failure(
                new CommandError(CommandFailureKind.AuthenticationRequired)
            );
        }

        if (command is null)
        {
            return CommandResult<CreateMeasurementDeviceResult>.Failure(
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
            return CommandResult<CreateMeasurementDeviceResult>.Failure(keyError!);
        }

        if (
            !MeasurementDeviceValidation.TryCanonicalizeDeviceKind(
                command.Kind,
                out var kind,
                out var kindError
            )
        )
        {
            return CommandResult<CreateMeasurementDeviceResult>.Failure(kindError!);
        }

        Guid? equipmentId = command.EquipmentId;
        string? name = null;
        string? operationalStatus = null;
        string? statusNote = null;
        string? equipmentNotes = null;

        if (equipmentId.HasValue)
        {
            if (equipmentId.Value == Guid.Empty)
            {
                return CommandResult<CreateMeasurementDeviceResult>.Failure(
                    new CommandError(CommandFailureKind.InvalidRequest, "EquipmentId")
                );
            }

            if (command.Name is not null)
            {
                return CommandResult<CreateMeasurementDeviceResult>.Failure(
                    new CommandError(CommandFailureKind.InvalidRequest, "Name")
                );
            }

            if (command.OperationalStatus is not null)
            {
                return CommandResult<CreateMeasurementDeviceResult>.Failure(
                    new CommandError(CommandFailureKind.InvalidRequest, "OperationalStatus")
                );
            }

            if (command.StatusNote is not null)
            {
                return CommandResult<CreateMeasurementDeviceResult>.Failure(
                    new CommandError(CommandFailureKind.InvalidRequest, "StatusNote")
                );
            }

            if (command.EquipmentNotes is not null)
            {
                return CommandResult<CreateMeasurementDeviceResult>.Failure(
                    new CommandError(CommandFailureKind.InvalidRequest, "EquipmentNotes")
                );
            }
        }
        else
        {
            if (
                !EquipmentCommandValidation.TryNormalizeName(
                    command.Name,
                    out name,
                    out var nameError
                )
            )
            {
                return CommandResult<CreateMeasurementDeviceResult>.Failure(nameError!);
            }

            if (string.IsNullOrWhiteSpace(command.OperationalStatus))
            {
                if (
                    command.OperationalStatus is not null
                    && command.OperationalStatus.Contains('\0', StringComparison.Ordinal)
                )
                {
                    return CommandResult<CreateMeasurementDeviceResult>.Failure(
                        new CommandError(CommandFailureKind.InvalidRequest, "OperationalStatus")
                    );
                }

                operationalStatus = "Unknown";
            }
            else if (
                !EquipmentCommandValidation.TryCanonicalizeVocabulary(
                    command.OperationalStatus,
                    EquipmentCommandValidation.AllowedOperationalStatuses,
                    "OperationalStatus",
                    out operationalStatus,
                    out var statusError
                )
            )
            {
                return CommandResult<CreateMeasurementDeviceResult>.Failure(statusError!);
            }

            if (
                !EquipmentCommandValidation.TryNormalizeStatusNote(
                    command.StatusNote,
                    out statusNote,
                    out var statusNoteError
                )
            )
            {
                return CommandResult<CreateMeasurementDeviceResult>.Failure(statusNoteError!);
            }

            if (
                !MeasurementDeviceValidation.TryNormalizeEquipmentNotes(
                    command.EquipmentNotes,
                    out equipmentNotes,
                    out var eqNotesError
                )
            )
            {
                return CommandResult<CreateMeasurementDeviceResult>.Failure(eqNotesError!);
            }
        }

        if (
            !MeasurementDeviceValidation.TryNormalizeRawOffset(
                command.RawOffset,
                out var rawOffset,
                out var rawOffsetError
            )
        )
        {
            return CommandResult<CreateMeasurementDeviceResult>.Failure(rawOffsetError!);
        }

        if (
            !MeasurementDeviceValidation.TryNormalizeOffsetUnit(
                command.OffsetUnit,
                out var offsetUnit,
                out var offsetUnitError
            )
        )
        {
            return CommandResult<CreateMeasurementDeviceResult>.Failure(offsetUnitError!);
        }

        var pairingError = MeasurementDeviceValidation.ValidateOffsetPairing(rawOffset, offsetUnit);
        if (pairingError is not null)
        {
            return CommandResult<CreateMeasurementDeviceResult>.Failure(pairingError);
        }

        if (
            !MeasurementDeviceValidation.TryNormalizeCalibrationTemperatureC(
                command.CalibrationTemperatureC,
                out var calibrationTemperatureC,
                out var tempError
            )
        )
        {
            return CommandResult<CreateMeasurementDeviceResult>.Failure(tempError!);
        }

        if (
            !MeasurementDeviceValidation.TryNormalizeWortCorrectionFactor(
                command.WortCorrectionFactor,
                out var wortCorrectionFactor,
                out var wcfError
            )
        )
        {
            return CommandResult<CreateMeasurementDeviceResult>.Failure(wcfError!);
        }

        if (
            !EquipmentCommandValidation.TryNormalizeNotes(
                command.Notes,
                out var notes,
                out var notesError
            )
        )
        {
            return CommandResult<CreateMeasurementDeviceResult>.Failure(notesError!);
        }

        var hash = MeasurementDeviceCreateRequestHash.Compute(
            kind,
            equipmentId,
            name,
            operationalStatus,
            statusNote,
            equipmentNotes,
            rawOffset,
            offsetUnit,
            calibrationTemperatureC,
            wortCorrectionFactor,
            notes
        );

        var prepared = new PreparedCreateMeasurementDevice(
            normalizedKey,
            hash,
            kind,
            equipmentId,
            name,
            operationalStatus,
            statusNote,
            equipmentNotes,
            rawOffset,
            offsetUnit,
            calibrationTemperatureC,
            wortCorrectionFactor,
            notes
        );

        return await this.writeRepository.CreateDeviceAsync(ownerId, prepared, cancellationToken);
    }

    public async Task<CommandResult<UpdateMeasurementDeviceResult>> UpdateDeviceAsync(
        UpdateMeasurementDeviceCommand command,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();

        var ownerId = this.actorContext.UserId;
        if (ownerId == Guid.Empty)
        {
            return CommandResult<UpdateMeasurementDeviceResult>.Failure(
                new CommandError(CommandFailureKind.AuthenticationRequired)
            );
        }

        if (command is null)
        {
            return CommandResult<UpdateMeasurementDeviceResult>.Failure(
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
            return CommandResult<UpdateMeasurementDeviceResult>.Failure(keyError!);
        }

        if (command.MeasurementDeviceId == Guid.Empty)
        {
            return CommandResult<UpdateMeasurementDeviceResult>.Failure(
                new CommandError(CommandFailureKind.InvalidRequest, "MeasurementDeviceId")
            );
        }

        if (command.ExpectedConcurrencyVersion < 1L)
        {
            return CommandResult<UpdateMeasurementDeviceResult>.Failure(
                new CommandError(CommandFailureKind.InvalidRequest, "ExpectedConcurrencyVersion")
            );
        }

        if (
            !command.Kind.IsSpecified
            && !command.RawOffset.IsSpecified
            && !command.OffsetUnit.IsSpecified
            && !command.CalibrationTemperatureC.IsSpecified
            && !command.WortCorrectionFactor.IsSpecified
            && !command.Notes.IsSpecified
        )
        {
            return CommandResult<UpdateMeasurementDeviceResult>.Failure(
                new CommandError(CommandFailureKind.InvalidRequest, "command")
            );
        }

        if (
            !MeasurementDeviceValidation.TryNormalizeDeviceKindPatch(
                command.Kind,
                out var kindPatch,
                out var kindError
            )
        )
        {
            return CommandResult<UpdateMeasurementDeviceResult>.Failure(kindError!);
        }

        if (
            !MeasurementDeviceValidation.TryNormalizeRawOffsetPatch(
                command.RawOffset,
                out var rawOffsetPatch,
                out var rawOffsetError
            )
        )
        {
            return CommandResult<UpdateMeasurementDeviceResult>.Failure(rawOffsetError!);
        }

        if (
            !MeasurementDeviceValidation.TryNormalizeOffsetUnitPatch(
                command.OffsetUnit,
                out var offsetUnitPatch,
                out var offsetUnitError
            )
        )
        {
            return CommandResult<UpdateMeasurementDeviceResult>.Failure(offsetUnitError!);
        }

        if (rawOffsetPatch.IsSpecified && offsetUnitPatch.IsSpecified)
        {
            var pairingError = MeasurementDeviceValidation.ValidateOffsetPairing(
                rawOffsetPatch.Value,
                offsetUnitPatch.Value
            );
            if (pairingError is not null)
            {
                return CommandResult<UpdateMeasurementDeviceResult>.Failure(pairingError);
            }
        }

        if (
            !MeasurementDeviceValidation.TryNormalizeCalibrationTemperatureCPatch(
                command.CalibrationTemperatureC,
                out var tempPatch,
                out var tempError
            )
        )
        {
            return CommandResult<UpdateMeasurementDeviceResult>.Failure(tempError!);
        }

        if (
            !MeasurementDeviceValidation.TryNormalizeWortCorrectionFactorPatch(
                command.WortCorrectionFactor,
                out var wcfPatch,
                out var wcfError
            )
        )
        {
            return CommandResult<UpdateMeasurementDeviceResult>.Failure(wcfError!);
        }

        if (
            !EquipmentCommandValidation.TryNormalizeNotesPatch(
                command.Notes,
                out var notesPatch,
                out var notesError
            )
        )
        {
            return CommandResult<UpdateMeasurementDeviceResult>.Failure(notesError!);
        }

        var hash = MeasurementDeviceUpdateRequestHash.Compute(
            command.MeasurementDeviceId,
            command.ExpectedConcurrencyVersion,
            kindPatch,
            rawOffsetPatch,
            offsetUnitPatch,
            tempPatch,
            wcfPatch,
            notesPatch
        );

        var prepared = new PreparedUpdateMeasurementDevice(
            normalizedKey,
            hash,
            command.MeasurementDeviceId,
            command.ExpectedConcurrencyVersion,
            kindPatch,
            rawOffsetPatch,
            offsetUnitPatch,
            tempPatch,
            wcfPatch,
            notesPatch
        );

        return await this.writeRepository.UpdateDeviceAsync(ownerId, prepared, cancellationToken);
    }
}
