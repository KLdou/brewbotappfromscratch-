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
        Guid? SourceMessageId,
        byte[]? CallbackDigestCopy
    );

    private async Task<(
        VerifiedMeasurementConfirmation? Verified,
        CommandError? Error
    )> ValidateTrustedConfirmationAsync(
        Guid ownerId,
        PreparedReviseBrewMeasurement command,
        long currentSessionConcurrencyVersion,
        long currentMeasurementConcurrencyVersion,
        Guid currentRevisionId,
        BrewObservationSnapshot currentSnapshot,
        BrewObservationSnapshot proposedSnapshot,
        IReadOnlyList<string> selectedRoles,
        Guid? currentCalculationId,
        IReadOnlyList<string> consequenceCodes,
        DateTimeOffset nowUtc,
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
                    || message.BrewSessionId.Value == command.Command.BrewSessionId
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
                reviseOperationKind,
                StringComparison.Ordinal
            )
            || !string.Equals(
                confirmation.IdempotencyKey,
                command.Command.IdempotencyKey,
                StringComparison.Ordinal
            )
            || confirmation.BrewSessionId != command.Command.BrewSessionId
            || confirmation.MeasurementId != command.Command.MeasurementId
            || !string.Equals(
                confirmation.PreviewHash,
                command.Command.ConfirmedPreviewHash,
                StringComparison.Ordinal
            )
        )
        {
            return (null, new CommandError(CommandFailureKind.Conflict, "ConfirmedPreviewHash"));
        }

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

        var expectedPreviewHash = BrewMeasurementRequestHash.ComputeRevisePreviewHash(
            ownerId,
            command.Command,
            currentSessionConcurrencyVersion,
            currentMeasurementConcurrencyVersion,
            currentRevisionId,
            currentSnapshot,
            proposedSnapshot,
            selectedRoles,
            currentCalculationId,
            consequenceCodes,
            issuedAtUtc,
            expiresAtUtc
        );

        if (
            !string.Equals(
                command.Command.ConfirmedPreviewHash,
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
                verifiedSourceMessageId,
                verifiedCallbackDigestCopy
            ),
            null
        );
    }
}
