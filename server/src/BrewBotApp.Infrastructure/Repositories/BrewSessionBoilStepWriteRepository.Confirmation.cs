using BrewBotApp.Application.BrewSessions;
using BrewBotApp.Application.BrewSessions.Commands;
using BrewBotApp.Application.BrewSessions.Models.Commands;
using BrewBotApp.Application.BrewSessions.Models.Results;
using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Infrastructure.Persistence.Models.Communication;
using Microsoft.EntityFrameworkCore;

namespace BrewBotApp.Infrastructure.Repositories;

public sealed partial class BrewSessionBoilStepWriteRepository
{
    private static readonly TimeSpan confirmationLifetime = TimeSpan.FromMinutes(30);

    private sealed record VerifiedBoilStepConfirmation(
        string PreviewHash,
        DateTimeOffset IssuedAtUtc,
        DateTimeOffset ExpiresAtUtc,
        DateTimeOffset ConfirmedAtUtc,
        DateTimeOffset VerifiedAtUtc,
        Guid? SourceMessageId,
        byte[]? CallbackDigestCopy
    );

    private async Task<(
        VerifiedBoilStepConfirmation? Verified,
        CommandError? Error
    )> ValidateTrustedConfirmationAsync(
        Guid ownerId,
        PreparedChangeBrewSessionBoilStep command,
        long currentSessionConcurrencyVersion,
        Guid brewPlanId,
        Guid planRevisionId,
        BrewSessionBoilStepSnapshot currentSelection,
        BrewSessionBoilStepSnapshot? proposedSelection,
        Guid? currentCalculationId,
        IReadOnlyList<string> consequenceCodes,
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

        var clientHash = command.Command.ConfirmedPreviewHash!;
        if (
            !string.Equals(confirmation.OperationKind, operationKind, StringComparison.Ordinal)
            || !string.Equals(
                confirmation.IdempotencyKey,
                command.Command.IdempotencyKey,
                StringComparison.Ordinal
            )
            || confirmation.BrewSessionId != command.Command.BrewSessionId
            || confirmation.StepId != command.Command.StepId
            || !string.Equals(confirmation.PreviewHash, clientHash, StringComparison.Ordinal)
        )
        {
            return (null, new CommandError(CommandFailureKind.Conflict, "ConfirmedPreviewHash"));
        }

        // Read TimeProvider UTC AFTER async checks on facts and confirmation source message
        var nowUtc = BrewSessionBoilStepValidation.NormalizeUtcToMicroseconds(
            this.timeProvider.GetUtcNow()
        );
        var issuedAtUtc = confirmation.IssuedAtUtc.ToUniversalTime();
        var expiresAtUtc = confirmation.ExpiresAtUtc.ToUniversalTime();
        var confirmedAtUtc = confirmation.ConfirmedAtUtc.ToUniversalTime();

        if (
            issuedAtUtc.UtcTicks % 10L != 0L
            || expiresAtUtc.UtcTicks % 10L != 0L
            || confirmedAtUtc.UtcTicks % 10L != 0L
            || issuedAtUtc > DateTimeOffset.MaxValue - confirmationLifetime
            || issuedAtUtc + confirmationLifetime != expiresAtUtc
            || confirmedAtUtc < issuedAtUtc
            || confirmedAtUtc > nowUtc
            || nowUtc >= expiresAtUtc
        )
        {
            return (null, new CommandError(CommandFailureKind.Conflict, "ConfirmedPreviewHash"));
        }

        var expectedPreviewHash = BrewSessionBoilStepHash.ComputePreviewHash(
            ownerId,
            command.Command,
            currentSessionConcurrencyVersion,
            brewPlanId,
            planRevisionId,
            currentSelection,
            proposedSelection,
            currentCalculationId,
            consequenceCodes,
            issuedAtUtc,
            expiresAtUtc
        );
        if (!string.Equals(clientHash, expectedPreviewHash, StringComparison.Ordinal))
        {
            return (null, new CommandError(CommandFailureKind.Conflict, "ConfirmedPreviewHash"));
        }

        return (
            new VerifiedBoilStepConfirmation(
                expectedPreviewHash,
                issuedAtUtc,
                expiresAtUtc,
                confirmedAtUtc,
                nowUtc,
                verifiedSourceMessageId,
                verifiedCallbackDigestCopy
            ),
            null
        );
    }
}
