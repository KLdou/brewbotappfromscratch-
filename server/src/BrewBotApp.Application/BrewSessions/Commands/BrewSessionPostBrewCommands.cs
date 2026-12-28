using BrewBotApp.Application.BrewSessions.Models.Commands;
using BrewBotApp.Application.BrewSessions.Models.Results;
using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Application.Common.Identity;

namespace BrewBotApp.Application.BrewSessions.Commands;

public sealed class BrewSessionPostBrewCommands : IBrewSessionPostBrewCommands
{
    private const string defaultEquipmentRole = "Fermenter";
    private const string stageKindCustom = "Custom";
    private const string transferKindFill = "Fill";
    private const string transferKindRelease = "Release";

    private readonly ICommandAccessService commandAccessService;
    private readonly IBrewSessionPostBrewWriteRepository writeRepository;

    public BrewSessionPostBrewCommands(
        ICommandAccessService commandAccessService,
        IBrewSessionPostBrewWriteRepository writeRepository
    )
    {
        this.commandAccessService =
            commandAccessService ?? throw new ArgumentNullException(nameof(commandAccessService));
        this.writeRepository =
            writeRepository ?? throw new ArgumentNullException(nameof(writeRepository));
    }

    public async Task<CommandResult<TransitionBrewSessionStageResult>> TransitionStageAsync(
        TransitionBrewSessionStageCommand command,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();

        var (ownerId, accessError) = this.commandAccessService.CheckMutationAccess();
        if (accessError is not null)
        {
            return CommandResult<TransitionBrewSessionStageResult>.Failure(accessError);
        }

        if (command is null)
        {
            return CommandResult<TransitionBrewSessionStageResult>.Failure(
                new CommandError(CommandFailureKind.InvalidRequest, "command")
            );
        }

        if (
            !TryValidateHeader(
                command.IdempotencyKey,
                command.BrewSessionId,
                command.ExpectedSessionConcurrencyVersion,
                out var normalizedKey,
                out var headerError
            )
        )
        {
            return CommandResult<TransitionBrewSessionStageResult>.Failure(headerError!);
        }

        if (
            !BrewSessionPostBrewValidation.TryNormalizeTargetStatus(
                command.TargetStatus,
                out var targetStatus,
                out var statusError
            )
        )
        {
            return CommandResult<TransitionBrewSessionStageResult>.Failure(statusError!);
        }

        if (
            !BrewSessionPostBrewValidation.TryNormalizeOptionalStageKind(
                command.StageKind,
                out var stageKind,
                out var stageError
            )
        )
        {
            return CommandResult<TransitionBrewSessionStageResult>.Failure(stageError!);
        }

        if (
            !BrewSessionValidation.TryNormalizeOptionalName(
                command.StageName,
                "StageName",
                out var stageName,
                out var stageNameError
            )
        )
        {
            return CommandResult<TransitionBrewSessionStageResult>.Failure(stageNameError!);
        }

        if (
            string.Equals(stageKind, stageKindCustom, StringComparison.Ordinal)
            && string.IsNullOrEmpty(stageName)
        )
        {
            return CommandResult<TransitionBrewSessionStageResult>.Failure(
                new CommandError(CommandFailureKind.InvalidRequest, "StageName")
            );
        }

        if (
            !BrewSessionValidation.TryNormalizeOptionalTimestamp(
                command.OccurredAt,
                "OccurredAt",
                out var occurredAt,
                out var occurredError
            )
        )
        {
            return CommandResult<TransitionBrewSessionStageResult>.Failure(occurredError!);
        }

        if (
            !BrewSessionValidation.TryValidateOptionalTemperatureC(
                command.TargetTemperatureMinC,
                "TargetTemperatureMinC",
                out var minTempError
            )
        )
        {
            return CommandResult<TransitionBrewSessionStageResult>.Failure(minTempError!);
        }

        if (
            !BrewSessionValidation.TryValidateOptionalTemperatureC(
                command.TargetTemperatureMaxC,
                "TargetTemperatureMaxC",
                out var maxTempError
            )
        )
        {
            return CommandResult<TransitionBrewSessionStageResult>.Failure(maxTempError!);
        }

        if (
            command.TargetTemperatureMinC.HasValue
            && command.TargetTemperatureMaxC.HasValue
            && command.TargetTemperatureMinC.Value > command.TargetTemperatureMaxC.Value
        )
        {
            return CommandResult<TransitionBrewSessionStageResult>.Failure(
                new CommandError(CommandFailureKind.InvalidRequest, "TargetTemperatureMaxC")
            );
        }

        if (command.StartStepId == Guid.Empty)
        {
            return CommandResult<TransitionBrewSessionStageResult>.Failure(
                new CommandError(CommandFailureKind.InvalidRequest, "StartStepId")
            );
        }

        if (command.CompleteStepId == Guid.Empty)
        {
            return CommandResult<TransitionBrewSessionStageResult>.Failure(
                new CommandError(CommandFailureKind.InvalidRequest, "CompleteStepId")
            );
        }

        if (
            command.StartStepId.HasValue
            && command.CompleteStepId.HasValue
            && command.StartStepId.Value == command.CompleteStepId.Value
        )
        {
            return CommandResult<TransitionBrewSessionStageResult>.Failure(
                new CommandError(CommandFailureKind.InvalidRequest, "CompleteStepId")
            );
        }

        if (command.FillEquipmentId == Guid.Empty)
        {
            return CommandResult<TransitionBrewSessionStageResult>.Failure(
                new CommandError(CommandFailureKind.InvalidRequest, "FillEquipmentId")
            );
        }

        if (command.FillPlanEquipmentId.HasValue && !command.FillEquipmentId.HasValue)
        {
            return CommandResult<TransitionBrewSessionStageResult>.Failure(
                new CommandError(CommandFailureKind.InvalidRequest, "FillPlanEquipmentId")
            );
        }

        if (command.FillPlanEquipmentId == Guid.Empty)
        {
            return CommandResult<TransitionBrewSessionStageResult>.Failure(
                new CommandError(CommandFailureKind.InvalidRequest, "FillPlanEquipmentId")
            );
        }

        if (
            !BrewSessionPostBrewValidation.TryNormalizeOptionalRole(
                command.FillRole,
                "FillRole",
                out var fillRole,
                out var fillRoleError
            )
        )
        {
            return CommandResult<TransitionBrewSessionStageResult>.Failure(fillRoleError!);
        }

        if (fillRole is not null && !command.FillEquipmentId.HasValue)
        {
            return CommandResult<TransitionBrewSessionStageResult>.Failure(
                new CommandError(CommandFailureKind.InvalidRequest, "FillRole")
            );
        }

        if (command.FillEquipmentId.HasValue && fillRole is null)
        {
            fillRole = defaultEquipmentRole;
        }

        if (
            !BrewSessionValidation.TryNormalizeOptionalNotes(
                command.Notes,
                "Notes",
                out var notes,
                out var notesError
            )
        )
        {
            return CommandResult<TransitionBrewSessionStageResult>.Failure(notesError!);
        }

        var draft = new PreparedTransitionBrewSessionStage(
            normalizedKey,
            string.Empty,
            command.BrewSessionId,
            command.ExpectedSessionConcurrencyVersion,
            targetStatus,
            stageKind,
            stageName,
            occurredAt,
            command.TargetTemperatureMinC,
            command.TargetTemperatureMaxC,
            command.StartStepId,
            command.CompleteStepId,
            command.FillEquipmentId,
            command.FillPlanEquipmentId,
            fillRole,
            notes
        );

        var prepared = draft with
        {
            RequestHash = BrewSessionTransitionStageRequestHash.Compute(draft),
        };

        return await this.writeRepository.TransitionStageAsync(
            ownerId,
            prepared,
            cancellationToken
        );
    }

    public async Task<
        CommandResult<RecordBrewEquipmentTransferResult>
    > RecordEquipmentTransferAsync(
        RecordBrewEquipmentTransferCommand command,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();

        var (ownerId, accessError) = this.commandAccessService.CheckMutationAccess();
        if (accessError is not null)
        {
            return CommandResult<RecordBrewEquipmentTransferResult>.Failure(accessError);
        }

        if (command is null)
        {
            return CommandResult<RecordBrewEquipmentTransferResult>.Failure(
                new CommandError(CommandFailureKind.InvalidRequest, "command")
            );
        }

        if (
            !TryValidateHeader(
                command.IdempotencyKey,
                command.BrewSessionId,
                command.ExpectedSessionConcurrencyVersion,
                out var normalizedKey,
                out var headerError
            )
        )
        {
            return CommandResult<RecordBrewEquipmentTransferResult>.Failure(headerError!);
        }

        if (
            !BrewSessionPostBrewValidation.TryNormalizeTransferKind(
                command.TransferKind,
                out var transferKind,
                out var kindError
            )
        )
        {
            return CommandResult<RecordBrewEquipmentTransferResult>.Failure(kindError!);
        }

        if (command.SourceEquipmentUseId == Guid.Empty)
        {
            return CommandResult<RecordBrewEquipmentTransferResult>.Failure(
                new CommandError(CommandFailureKind.InvalidRequest, "SourceEquipmentUseId")
            );
        }

        if (command.TargetEquipmentId == Guid.Empty)
        {
            return CommandResult<RecordBrewEquipmentTransferResult>.Failure(
                new CommandError(CommandFailureKind.InvalidRequest, "TargetEquipmentId")
            );
        }

        if (command.TargetPlanEquipmentId == Guid.Empty)
        {
            return CommandResult<RecordBrewEquipmentTransferResult>.Failure(
                new CommandError(CommandFailureKind.InvalidRequest, "TargetPlanEquipmentId")
            );
        }

        if (
            !BrewSessionPostBrewValidation.TryNormalizeOptionalRole(
                command.TargetRole,
                "TargetRole",
                out var targetRole,
                out var targetRoleError
            )
        )
        {
            return CommandResult<RecordBrewEquipmentTransferResult>.Failure(targetRoleError!);
        }

        if (
            !BrewSessionPostBrewValidation.TryValidateOptionalPositiveVolumeMl(
                command.TransferredVolumeMl,
                "TransferredVolumeMl",
                out var volumeError
            )
        )
        {
            return CommandResult<RecordBrewEquipmentTransferResult>.Failure(volumeError!);
        }

        if (string.Equals(transferKind, transferKindFill, StringComparison.Ordinal))
        {
            if (command.SourceEquipmentUseId.HasValue)
            {
                return CommandResult<RecordBrewEquipmentTransferResult>.Failure(
                    new CommandError(CommandFailureKind.InvalidRequest, "SourceEquipmentUseId")
                );
            }

            if (!command.TargetEquipmentId.HasValue)
            {
                return CommandResult<RecordBrewEquipmentTransferResult>.Failure(
                    new CommandError(CommandFailureKind.InvalidRequest, "TargetEquipmentId")
                );
            }
        }
        else if (string.Equals(transferKind, transferKindRelease, StringComparison.Ordinal))
        {
            if (!command.SourceEquipmentUseId.HasValue)
            {
                return CommandResult<RecordBrewEquipmentTransferResult>.Failure(
                    new CommandError(CommandFailureKind.InvalidRequest, "SourceEquipmentUseId")
                );
            }

            if (command.TargetEquipmentId.HasValue)
            {
                return CommandResult<RecordBrewEquipmentTransferResult>.Failure(
                    new CommandError(CommandFailureKind.InvalidRequest, "TargetEquipmentId")
                );
            }

            if (command.TargetPlanEquipmentId.HasValue)
            {
                return CommandResult<RecordBrewEquipmentTransferResult>.Failure(
                    new CommandError(CommandFailureKind.InvalidRequest, "TargetPlanEquipmentId")
                );
            }

            if (targetRole is not null)
            {
                return CommandResult<RecordBrewEquipmentTransferResult>.Failure(
                    new CommandError(CommandFailureKind.InvalidRequest, "TargetRole")
                );
            }

            if (command.TransferredVolumeMl.HasValue)
            {
                return CommandResult<RecordBrewEquipmentTransferResult>.Failure(
                    new CommandError(CommandFailureKind.InvalidRequest, "TransferredVolumeMl")
                );
            }
        }
        else
        {
            if (!command.SourceEquipmentUseId.HasValue)
            {
                return CommandResult<RecordBrewEquipmentTransferResult>.Failure(
                    new CommandError(CommandFailureKind.InvalidRequest, "SourceEquipmentUseId")
                );
            }

            if (!command.TargetEquipmentId.HasValue)
            {
                return CommandResult<RecordBrewEquipmentTransferResult>.Failure(
                    new CommandError(CommandFailureKind.InvalidRequest, "TargetEquipmentId")
                );
            }
        }

        if (command.TargetPlanEquipmentId.HasValue && !command.TargetEquipmentId.HasValue)
        {
            return CommandResult<RecordBrewEquipmentTransferResult>.Failure(
                new CommandError(CommandFailureKind.InvalidRequest, "TargetPlanEquipmentId")
            );
        }

        if (command.TargetEquipmentId.HasValue && targetRole is null)
        {
            targetRole = defaultEquipmentRole;
        }

        if (
            !BrewSessionValidation.TryNormalizeOptionalTimestamp(
                command.OccurredAt,
                "OccurredAt",
                out var occurredAt,
                out var occurredError
            )
        )
        {
            return CommandResult<RecordBrewEquipmentTransferResult>.Failure(occurredError!);
        }

        if (
            !BrewSessionValidation.TryNormalizeOptionalNotes(
                command.Notes,
                "Notes",
                out var notes,
                out var notesError
            )
        )
        {
            return CommandResult<RecordBrewEquipmentTransferResult>.Failure(notesError!);
        }

        var draft = new PreparedRecordBrewEquipmentTransfer(
            normalizedKey,
            string.Empty,
            command.BrewSessionId,
            command.ExpectedSessionConcurrencyVersion,
            transferKind,
            command.SourceEquipmentUseId,
            command.TargetEquipmentId,
            command.TargetPlanEquipmentId,
            targetRole,
            command.TransferredVolumeMl,
            occurredAt,
            notes
        );

        var prepared = draft with
        {
            RequestHash = BrewSessionEquipmentTransferRequestHash.Compute(draft),
        };

        return await this.writeRepository.RecordEquipmentTransferAsync(
            ownerId,
            prepared,
            cancellationToken
        );
    }

    public async Task<CommandResult<RecordBrewPackagingResult>> RecordPackagingAsync(
        RecordBrewPackagingCommand command,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();

        var (ownerId, accessError) = this.commandAccessService.CheckMutationAccess();
        if (accessError is not null)
        {
            return CommandResult<RecordBrewPackagingResult>.Failure(accessError);
        }

        if (command is null)
        {
            return CommandResult<RecordBrewPackagingResult>.Failure(
                new CommandError(CommandFailureKind.InvalidRequest, "command")
            );
        }

        if (
            !TryValidateHeader(
                command.IdempotencyKey,
                command.BrewSessionId,
                command.ExpectedSessionConcurrencyVersion,
                out var normalizedKey,
                out var headerError
            )
        )
        {
            return CommandResult<RecordBrewPackagingResult>.Failure(headerError!);
        }

        if (
            !BrewSessionPostBrewValidation.TryNormalizePackagingEntries(
                command.Entries,
                out var entries,
                out var entriesError
            )
        )
        {
            return CommandResult<RecordBrewPackagingResult>.Failure(entriesError!);
        }

        if (
            !BrewSessionPostBrewValidation.TryValidateOptionalDateOnly(
                command.PackagedOn,
                "PackagedOn",
                out var packagedOnError
            )
        )
        {
            return CommandResult<RecordBrewPackagingResult>.Failure(packagedOnError!);
        }

        if (
            !BrewSessionValidation.TryNormalizeOptionalTimestamp(
                command.OccurredAt,
                "OccurredAt",
                out var occurredAt,
                out var occurredError
            )
        )
        {
            return CommandResult<RecordBrewPackagingResult>.Failure(occurredError!);
        }

        if (
            !BrewSessionPostBrewValidation.TryNormalizeReleaseEquipmentUseIds(
                command.ReleaseEquipmentUseIds,
                out var releaseIds,
                out var releaseError
            )
        )
        {
            return CommandResult<RecordBrewPackagingResult>.Failure(releaseError!);
        }

        if (
            !BrewSessionValidation.TryNormalizeOptionalNotes(
                command.Notes,
                "Notes",
                out var notes,
                out var notesError
            )
        )
        {
            return CommandResult<RecordBrewPackagingResult>.Failure(notesError!);
        }

        var draft = new PreparedRecordBrewPackaging(
            normalizedKey,
            string.Empty,
            command.BrewSessionId,
            command.ExpectedSessionConcurrencyVersion,
            entries,
            command.PackagedOn,
            occurredAt,
            command.TransitionToPackaging,
            releaseIds,
            notes
        );

        var prepared = draft with { RequestHash = BrewSessionPackagingRequestHash.Compute(draft) };

        return await this.writeRepository.RecordPackagingAsync(
            ownerId,
            prepared,
            cancellationToken
        );
    }

    public async Task<CommandResult<CompleteBrewSessionResult>> CompleteSessionAsync(
        CompleteBrewSessionCommand command,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();

        var (ownerId, accessError) = this.commandAccessService.CheckMutationAccess();
        if (accessError is not null)
        {
            return CommandResult<CompleteBrewSessionResult>.Failure(accessError);
        }

        if (command is null)
        {
            return CommandResult<CompleteBrewSessionResult>.Failure(
                new CommandError(CommandFailureKind.InvalidRequest, "command")
            );
        }

        if (
            !TryValidateHeader(
                command.IdempotencyKey,
                command.BrewSessionId,
                command.ExpectedSessionConcurrencyVersion,
                out var normalizedKey,
                out var headerError
            )
        )
        {
            return CommandResult<CompleteBrewSessionResult>.Failure(headerError!);
        }

        if (
            !BrewSessionValidation.TryNormalizeOptionalTimestamp(
                command.CompletedAt,
                "CompletedAt",
                out var completedAt,
                out var completedAtError
            )
        )
        {
            return CommandResult<CompleteBrewSessionResult>.Failure(completedAtError!);
        }

        if (
            !BrewSessionPostBrewValidation.TryNormalizeReleaseEquipmentUseIds(
                command.ReleaseEquipmentUseIds,
                out var releaseIds,
                out var releaseError
            )
        )
        {
            return CommandResult<CompleteBrewSessionResult>.Failure(releaseError!);
        }

        if (
            !BrewSessionValidation.TryNormalizeOptionalNotes(
                command.Notes,
                "Notes",
                out var notes,
                out var notesError
            )
        )
        {
            return CommandResult<CompleteBrewSessionResult>.Failure(notesError!);
        }

        var draft = new PreparedCompleteBrewSession(
            normalizedKey,
            string.Empty,
            command.BrewSessionId,
            command.ExpectedSessionConcurrencyVersion,
            completedAt,
            releaseIds,
            notes
        );

        var prepared = draft with { RequestHash = BrewSessionCompleteRequestHash.Compute(draft) };

        return await this.writeRepository.CompleteSessionAsync(
            ownerId,
            prepared,
            cancellationToken
        );
    }

    public async Task<CommandResult<CancelBrewSessionResult>> CancelSessionAsync(
        CancelBrewSessionCommand command,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();

        var (ownerId, accessError) = this.commandAccessService.CheckMutationAccess();
        if (accessError is not null)
        {
            return CommandResult<CancelBrewSessionResult>.Failure(accessError);
        }

        if (command is null)
        {
            return CommandResult<CancelBrewSessionResult>.Failure(
                new CommandError(CommandFailureKind.InvalidRequest, "command")
            );
        }

        if (
            !TryValidateHeader(
                command.IdempotencyKey,
                command.BrewSessionId,
                command.ExpectedSessionConcurrencyVersion,
                out var normalizedKey,
                out var headerError
            )
        )
        {
            return CommandResult<CancelBrewSessionResult>.Failure(headerError!);
        }

        if (
            !BrewSessionValidation.TryNormalizeOptionalTimestamp(
                command.CancelledAt,
                "CancelledAt",
                out var cancelledAt,
                out var cancelledAtError
            )
        )
        {
            return CommandResult<CancelBrewSessionResult>.Failure(cancelledAtError!);
        }

        if (
            !BrewSessionValidation.TryNormalizeOptionalReason(
                command.Reason,
                out var reason,
                out var reasonError
            )
        )
        {
            return CommandResult<CancelBrewSessionResult>.Failure(reasonError!);
        }

        if (
            !BrewSessionValidation.TryNormalizeOptionalNotes(
                command.Notes,
                "Notes",
                out var notes,
                out var notesError
            )
        )
        {
            return CommandResult<CancelBrewSessionResult>.Failure(notesError!);
        }

        string? confirmedPreviewHash = null;
        if (command.ConfirmedPreviewHash is not null)
        {
            if (
                !command.ConfirmCancellation
                || !BrewSessionBoilStepValidation.IsLowerHex64(command.ConfirmedPreviewHash)
            )
            {
                return CommandResult<CancelBrewSessionResult>.Failure(
                    new CommandError(CommandFailureKind.InvalidRequest, "ConfirmedPreviewHash")
                );
            }

            confirmedPreviewHash = command.ConfirmedPreviewHash;
        }

        var draft = new PreparedCancelBrewSession(
            normalizedKey,
            string.Empty,
            command.BrewSessionId,
            command.ExpectedSessionConcurrencyVersion,
            command.ConfirmCancellation,
            cancelledAt,
            reason,
            notes,
            confirmedPreviewHash
        );

        var prepared = draft with { RequestHash = BrewSessionCancelRequestHash.Compute(draft) };

        return await this.writeRepository.CancelSessionAsync(ownerId, prepared, cancellationToken);
    }

    private static bool TryValidateHeader(
        string? rawKey,
        Guid brewSessionId,
        long expectedVersion,
        out string normalizedKey,
        out CommandError? error
    )
    {
        if (
            !BrewSessionValidation.TryValidateIdempotencyKey(
                rawKey,
                out normalizedKey,
                out var keyError
            )
        )
        {
            error = keyError;
            return false;
        }

        if (brewSessionId == Guid.Empty)
        {
            error = new CommandError(CommandFailureKind.InvalidRequest, "BrewSessionId");
            return false;
        }

        if (expectedVersion < 1)
        {
            error = new CommandError(
                CommandFailureKind.InvalidRequest,
                "ExpectedSessionConcurrencyVersion"
            );
            return false;
        }

        error = null;
        return true;
    }
}
