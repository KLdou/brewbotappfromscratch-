using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Application.Common.Identity;
using BrewBotApp.Application.WaterChemistry.Models.Commands;
using BrewBotApp.Application.WaterChemistry.Models.Results;

namespace BrewBotApp.Application.WaterChemistry.Commands;

public sealed class WaterProfileCommands : IWaterProfileCommands
{
    private readonly IWaterProfileWriteRepository writeRepository;
    private readonly IApplicationActorContext actorContext;

    public WaterProfileCommands(
        IWaterProfileWriteRepository writeRepository,
        IApplicationActorContext actorContext
    )
    {
        this.writeRepository =
            writeRepository ?? throw new ArgumentNullException(nameof(writeRepository));
        this.actorContext = actorContext ?? throw new ArgumentNullException(nameof(actorContext));
    }

    public async Task<CommandResult<CreateWaterProfileResult>> CreateProfileAsync(
        CreateWaterProfileCommand command,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();

        var ownerId = this.actorContext.UserId;
        if (ownerId == Guid.Empty)
        {
            return CommandResult<CreateWaterProfileResult>.Failure(
                new CommandError(CommandFailureKind.AuthenticationRequired)
            );
        }

        if (command is null)
        {
            return CommandResult<CreateWaterProfileResult>.Failure(
                new CommandError(CommandFailureKind.InvalidRequest, "command")
            );
        }

        if (
            !WaterProfileValidation.TryValidateIdempotencyKey(
                command.IdempotencyKey,
                out var normalizedKey,
                out var keyError
            )
        )
        {
            return CommandResult<CreateWaterProfileResult>.Failure(keyError!);
        }

        if (!WaterProfileValidation.TryNormalizeName(command.Name, out var name, out var nameError))
        {
            return CommandResult<CreateWaterProfileResult>.Failure(nameError!);
        }

        if (
            !WaterProfileValidation.TryNormalizeIonPpm(
                command.CaPpm,
                "CaPpm",
                out var caPpm,
                out var fieldError
            )
            || !WaterProfileValidation.TryNormalizeIonPpm(
                command.MgPpm,
                "MgPpm",
                out var mgPpm,
                out fieldError
            )
            || !WaterProfileValidation.TryNormalizeIonPpm(
                command.NaPpm,
                "NaPpm",
                out var naPpm,
                out fieldError
            )
            || !WaterProfileValidation.TryNormalizeIonPpm(
                command.ClPpm,
                "ClPpm",
                out var clPpm,
                out fieldError
            )
            || !WaterProfileValidation.TryNormalizeIonPpm(
                command.So4Ppm,
                "So4Ppm",
                out var so4Ppm,
                out fieldError
            )
            || !WaterProfileValidation.TryNormalizeIonPpm(
                command.Hco3Ppm,
                "Hco3Ppm",
                out var hco3Ppm,
                out fieldError
            )
            || !WaterProfileValidation.TryNormalizePh(command.Ph, out var ph, out fieldError)
            || !WaterProfileValidation.TryNormalizeSourceDocumentVersionId(
                command.SourceDocumentVersionId,
                out var sourceDocumentVersionId,
                out fieldError
            )
            || !WaterProfileValidation.TryNormalizeNotes(
                command.Notes,
                out var notes,
                out fieldError
            )
        )
        {
            return CommandResult<CreateWaterProfileResult>.Failure(fieldError!);
        }

        var requestHash = WaterProfileCreateRequestHash.Compute(
            name,
            caPpm,
            mgPpm,
            naPpm,
            clPpm,
            so4Ppm,
            hco3Ppm,
            ph,
            sourceDocumentVersionId,
            notes
        );

        var prepared = new PreparedCreateWaterProfile(
            normalizedKey,
            requestHash,
            name,
            caPpm,
            mgPpm,
            naPpm,
            clPpm,
            so4Ppm,
            hco3Ppm,
            ph,
            sourceDocumentVersionId,
            notes
        );

        return await this.writeRepository.CreateProfileAsync(ownerId, prepared, cancellationToken);
    }

    public async Task<CommandResult<UpdateWaterProfileResult>> UpdateProfileAsync(
        UpdateWaterProfileCommand command,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();

        var ownerId = this.actorContext.UserId;
        if (ownerId == Guid.Empty)
        {
            return CommandResult<UpdateWaterProfileResult>.Failure(
                new CommandError(CommandFailureKind.AuthenticationRequired)
            );
        }

        if (command is null)
        {
            return CommandResult<UpdateWaterProfileResult>.Failure(
                new CommandError(CommandFailureKind.InvalidRequest, "command")
            );
        }

        if (
            !WaterProfileValidation.TryValidateIdempotencyKey(
                command.IdempotencyKey,
                out var normalizedKey,
                out var keyError
            )
        )
        {
            return CommandResult<UpdateWaterProfileResult>.Failure(keyError!);
        }

        if (command.WaterProfileId == Guid.Empty)
        {
            return CommandResult<UpdateWaterProfileResult>.Failure(
                new CommandError(CommandFailureKind.InvalidRequest, "WaterProfileId")
            );
        }

        if (command.ExpectedConcurrencyVersion < 1L)
        {
            return CommandResult<UpdateWaterProfileResult>.Failure(
                new CommandError(CommandFailureKind.InvalidRequest, "ExpectedConcurrencyVersion")
            );
        }

        if (!HasAnyPatch(command))
        {
            return CommandResult<UpdateWaterProfileResult>.Failure(
                new CommandError(CommandFailureKind.InvalidRequest, "command")
            );
        }

        if (
            !WaterProfileValidation.TryNormalizeNamePatch(
                command.Name,
                out var namePatch,
                out var fieldError
            )
            || !WaterProfileValidation.TryNormalizeIonPatch(
                command.CaPpm,
                "CaPpm",
                out var caPatch,
                out fieldError
            )
            || !WaterProfileValidation.TryNormalizeIonPatch(
                command.MgPpm,
                "MgPpm",
                out var mgPatch,
                out fieldError
            )
            || !WaterProfileValidation.TryNormalizeIonPatch(
                command.NaPpm,
                "NaPpm",
                out var naPatch,
                out fieldError
            )
            || !WaterProfileValidation.TryNormalizeIonPatch(
                command.ClPpm,
                "ClPpm",
                out var clPatch,
                out fieldError
            )
            || !WaterProfileValidation.TryNormalizeIonPatch(
                command.So4Ppm,
                "So4Ppm",
                out var so4Patch,
                out fieldError
            )
            || !WaterProfileValidation.TryNormalizeIonPatch(
                command.Hco3Ppm,
                "Hco3Ppm",
                out var hco3Patch,
                out fieldError
            )
            || !WaterProfileValidation.TryNormalizePhPatch(
                command.Ph,
                out var phPatch,
                out fieldError
            )
            || !WaterProfileValidation.TryNormalizeSourceDocumentVersionIdPatch(
                command.SourceDocumentVersionId,
                out var docPatch,
                out fieldError
            )
            || !WaterProfileValidation.TryNormalizeNotesPatch(
                command.Notes,
                out var notesPatch,
                out fieldError
            )
        )
        {
            return CommandResult<UpdateWaterProfileResult>.Failure(fieldError!);
        }

        var requestHash = WaterProfileUpdateRequestHash.Compute(
            command.WaterProfileId,
            command.ExpectedConcurrencyVersion,
            namePatch,
            caPatch,
            mgPatch,
            naPatch,
            clPatch,
            so4Patch,
            hco3Patch,
            phPatch,
            docPatch,
            notesPatch
        );

        var prepared = new PreparedUpdateWaterProfile(
            normalizedKey,
            requestHash,
            command.WaterProfileId,
            command.ExpectedConcurrencyVersion,
            namePatch,
            caPatch,
            mgPatch,
            naPatch,
            clPatch,
            so4Patch,
            hco3Patch,
            phPatch,
            docPatch,
            notesPatch
        );

        return await this.writeRepository.UpdateProfileAsync(ownerId, prepared, cancellationToken);
    }

    public async Task<CommandResult<ArchiveWaterProfileResult>> ArchiveProfileAsync(
        ArchiveWaterProfileCommand command,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();

        var ownerId = this.actorContext.UserId;
        if (ownerId == Guid.Empty)
        {
            return CommandResult<ArchiveWaterProfileResult>.Failure(
                new CommandError(CommandFailureKind.AuthenticationRequired)
            );
        }

        if (command is null)
        {
            return CommandResult<ArchiveWaterProfileResult>.Failure(
                new CommandError(CommandFailureKind.InvalidRequest, "command")
            );
        }

        if (
            !WaterProfileValidation.TryValidateIdempotencyKey(
                command.IdempotencyKey,
                out var normalizedKey,
                out var keyError
            )
        )
        {
            return CommandResult<ArchiveWaterProfileResult>.Failure(keyError!);
        }

        if (command.WaterProfileId == Guid.Empty)
        {
            return CommandResult<ArchiveWaterProfileResult>.Failure(
                new CommandError(CommandFailureKind.InvalidRequest, "WaterProfileId")
            );
        }

        if (command.ExpectedConcurrencyVersion < 1L)
        {
            return CommandResult<ArchiveWaterProfileResult>.Failure(
                new CommandError(CommandFailureKind.InvalidRequest, "ExpectedConcurrencyVersion")
            );
        }

        if (
            !WaterProfileValidation.TryNormalizeReason(
                command.Reason,
                out var reason,
                out var reasonError
            )
        )
        {
            return CommandResult<ArchiveWaterProfileResult>.Failure(reasonError!);
        }

        var requestHash = WaterProfileArchiveRequestHash.Compute(
            command.WaterProfileId,
            command.ExpectedConcurrencyVersion,
            reason
        );

        var prepared = new PreparedArchiveWaterProfile(
            normalizedKey,
            requestHash,
            command.WaterProfileId,
            command.ExpectedConcurrencyVersion,
            reason
        );

        return await this.writeRepository.ArchiveProfileAsync(ownerId, prepared, cancellationToken);
    }

    private static bool HasAnyPatch(UpdateWaterProfileCommand command) =>
        command.Name.IsSpecified
        || command.CaPpm.IsSpecified
        || command.MgPpm.IsSpecified
        || command.NaPpm.IsSpecified
        || command.ClPpm.IsSpecified
        || command.So4Ppm.IsSpecified
        || command.Hco3Ppm.IsSpecified
        || command.Ph.IsSpecified
        || command.SourceDocumentVersionId.IsSpecified
        || command.Notes.IsSpecified;
}
