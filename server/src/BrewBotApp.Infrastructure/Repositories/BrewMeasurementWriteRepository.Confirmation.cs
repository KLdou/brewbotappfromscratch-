using BrewBotApp.Application.BrewMeasurements;
using BrewBotApp.Application.BrewMeasurements.Commands;
using BrewBotApp.Application.BrewMeasurements.Models.Commands;
using BrewBotApp.Application.BrewMeasurements.Models.Results;
using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Infrastructure.Persistence.Models.Communication;
using Microsoft.EntityFrameworkCore;

namespace BrewBotApp.Infrastructure.Repositories;

public sealed partial class BrewMeasurementWriteRepository
{
    private static readonly TimeSpan confirmationLifetime = TimeSpan.FromMinutes(30);

    private sealed record VerifiedMeasurementConfirmation(
        string PreviewHash,
        DateTimeOffset ConfirmedAtUtc,
        DateTimeOffset VerifiedAtUtc,
        Guid? SourceMessageId,
        byte[]? CallbackDigestCopy
    );

    private Task<(
        VerifiedMeasurementConfirmation? Verified,
        CommandError? Error
    )> ValidateTrustedConfirmationAsync(
        Guid ownerId,
        PreparedReviseBrewMeasurement command,
        long currentSessionConcurrencyVersion,
        long currentMeasurementConcurrencyVersion,
        Guid currentRevisionId,
        int currentRevisionNumber,
        BrewObservationSnapshot currentSnapshot,
        BrewObservationSnapshot proposedSnapshot,
        IReadOnlyList<BrewMeasurementSelectedRoleState> selectedRoleStates,
        BrewMeasurementDependencyBinding dependency,
        Guid? currentCalculationId,
        IReadOnlyList<string> consequenceCodes,
        CancellationToken cancellationToken
    ) =>
        this.ValidateTrustedConfirmationCoreAsync(
            ownerId,
            reviseOperationKind,
            command.Command.IdempotencyKey,
            command.Command.BrewSessionId,
            command.Command.MeasurementId,
            command.Command.ConfirmedPreviewHash!,
            (issuedAtUtc, expiresAtUtc) =>
                BrewMeasurementRequestHash.ComputeRevisePreviewHash(
                    ownerId,
                    command.Command,
                    currentSessionConcurrencyVersion,
                    currentMeasurementConcurrencyVersion,
                    currentRevisionId,
                    currentRevisionNumber,
                    currentSnapshot,
                    proposedSnapshot,
                    selectedRoleStates,
                    dependency,
                    currentCalculationId,
                    consequenceCodes,
                    issuedAtUtc,
                    expiresAtUtc
                ),
            cancellationToken
        );

    private Task<(
        VerifiedMeasurementConfirmation? Verified,
        CommandError? Error
    )> ValidateTrustedSelectionConfirmationAsync(
        Guid ownerId,
        PreparedChangeBrewMeasurementSelection command,
        long currentSessionConcurrencyVersion,
        Guid currentSelectionId,
        long currentSelectionConcurrencyVersion,
        long currentMeasurementConcurrencyVersion,
        BrewMeasurementSelectionSnapshot currentSelection,
        long? proposedMeasurementConcurrencyVersion,
        BrewMeasurementSelectionSnapshot? proposedSelection,
        Guid? dependentSelectionId,
        long? dependentSelectionConcurrencyVersion,
        Guid? dependentMeasurementId,
        long? dependentMeasurementConcurrencyVersion,
        Guid? dependentRevisionId,
        int? dependentRevisionNumber,
        Guid? currentCalculationId,
        IReadOnlyList<string> consequenceCodes,
        CancellationToken cancellationToken
    ) =>
        this.ValidateTrustedConfirmationCoreAsync(
            ownerId,
            selectionChangeOperationKind,
            command.Command.IdempotencyKey,
            command.Command.BrewSessionId,
            command.Command.MeasurementId,
            command.Command.ConfirmedPreviewHash!,
            (issuedAtUtc, expiresAtUtc) =>
                BrewMeasurementSelectionHash.ComputeSelectionPreviewHash(
                    ownerId,
                    command.Command,
                    currentSessionConcurrencyVersion,
                    currentSelectionId,
                    currentSelectionConcurrencyVersion,
                    currentMeasurementConcurrencyVersion,
                    currentSelection,
                    proposedMeasurementConcurrencyVersion,
                    proposedSelection,
                    dependentSelectionId,
                    dependentSelectionConcurrencyVersion,
                    dependentMeasurementId,
                    dependentMeasurementConcurrencyVersion,
                    dependentRevisionId,
                    dependentRevisionNumber,
                    currentCalculationId,
                    consequenceCodes,
                    issuedAtUtc,
                    expiresAtUtc
                ),
            cancellationToken
        );

    private async Task<(
        VerifiedMeasurementConfirmation? Verified,
        CommandError? Error
    )> ValidateTrustedConfirmationCoreAsync(
        Guid ownerId,
        string expectedOperationKind,
        string expectedIdempotencyKey,
        Guid expectedSessionId,
        Guid expectedMeasurementId,
        string clientConfirmedPreviewHash,
        Func<DateTimeOffset, DateTimeOffset, string> computeExpectedPreviewHash,
        CancellationToken cancellationToken
    )
    {
        var confirmation = this.confirmationContext.Current;
        if (confirmation is null || confirmation.UserId != ownerId)
        {
            return (
                null,
                new CommandError(CommandFailureKind.PermissionDenied, "ConfirmedPreviewHash")
            );
        }

        var hasSourceMessage = confirmation.SourceMessageId.HasValue;
        var hasCallbackDigest = confirmation.CallbackDigest is not null;
        if (hasSourceMessage == hasCallbackDigest)
        {
            return (
                null,
                new CommandError(CommandFailureKind.PermissionDenied, "ConfirmedPreviewHash")
            );
        }

        Guid? verifiedSourceMessageId = null;
        byte[]? verifiedCallbackDigestCopy = null;

        if (hasSourceMessage)
        {
            var sourceMessageId = confirmation.SourceMessageId!.Value;
            if (sourceMessageId == Guid.Empty)
            {
                return (
                    null,
                    new CommandError(CommandFailureKind.PermissionDenied, "ConfirmedPreviewHash")
                );
            }

            var message = await BuildOwnedConfirmationMessageQueryable(
                    this.unitOfWork.GetTable<ConversationMessageRow>(),
                    ownerId,
                    sourceMessageId
                )
                .SingleOrDefaultAsync(cancellationToken);

            var messageValid =
                message is not null
                && string.Equals(message.Role, "User", StringComparison.Ordinal)
                && (
                    string.Equals(message.Kind, "Text", StringComparison.Ordinal)
                    || string.Equals(message.Kind, "VoiceTranscript", StringComparison.Ordinal)
                )
                && (
                    !message.BrewSessionId.HasValue
                    || message.BrewSessionId.Value == expectedSessionId
                );

            if (!messageValid)
            {
                return (
                    null,
                    new CommandError(CommandFailureKind.PermissionDenied, "ConfirmedPreviewHash")
                );
            }

            verifiedSourceMessageId = sourceMessageId;
        }
        else
        {
            var digest = confirmation.CallbackDigest!;
            if (digest.Length != 32)
            {
                return (
                    null,
                    new CommandError(CommandFailureKind.PermissionDenied, "ConfirmedPreviewHash")
                );
            }

            verifiedCallbackDigestCopy = digest.ToArray();
        }

        if (
            !string.Equals(
                confirmation.OperationKind,
                expectedOperationKind,
                StringComparison.Ordinal
            )
            || !string.Equals(
                confirmation.IdempotencyKey,
                expectedIdempotencyKey,
                StringComparison.Ordinal
            )
            || confirmation.BrewSessionId != expectedSessionId
            || confirmation.MeasurementId != expectedMeasurementId
            || !string.Equals(
                confirmation.PreviewHash,
                clientConfirmedPreviewHash,
                StringComparison.Ordinal
            )
        )
        {
            return (null, new CommandError(CommandFailureKind.Conflict, "ConfirmedPreviewHash"));
        }

        var nowUtc = NormalizeUtcToMicroseconds(this.timeProvider.GetUtcNow());
        var issuedAtUtc = confirmation.IssuedAtUtc.ToUniversalTime();
        var expiresAtUtc = confirmation.ExpiresAtUtc.ToUniversalTime();
        var confirmedAtUtc = confirmation.ConfirmedAtUtc.ToUniversalTime();

        if (
            issuedAtUtc.Ticks % 10L != 0
            || expiresAtUtc.Ticks % 10L != 0
            || confirmedAtUtc.Ticks % 10L != 0
            || issuedAtUtc > DateTimeOffset.MaxValue - confirmationLifetime
            || issuedAtUtc + confirmationLifetime != expiresAtUtc
            || confirmedAtUtc < issuedAtUtc
            || confirmedAtUtc > nowUtc
            || nowUtc >= expiresAtUtc
        )
        {
            return (null, new CommandError(CommandFailureKind.Conflict, "ConfirmedPreviewHash"));
        }

        var expectedPreviewHash = computeExpectedPreviewHash(issuedAtUtc, expiresAtUtc);
        if (
            !string.Equals(
                clientConfirmedPreviewHash,
                expectedPreviewHash,
                StringComparison.Ordinal
            )
        )
        {
            return (null, new CommandError(CommandFailureKind.Conflict, "ConfirmedPreviewHash"));
        }

        return (
            new VerifiedMeasurementConfirmation(
                expectedPreviewHash,
                confirmedAtUtc,
                nowUtc,
                verifiedSourceMessageId,
                verifiedCallbackDigestCopy
            ),
            null
        );
    }
}
