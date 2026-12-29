using BrewBotApp.Application.BrewSessions;
using BrewBotApp.Application.BrewSessions.Models.Results;
using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Infrastructure.Persistence.Models.Communication;
using Microsoft.EntityFrameworkCore;

namespace BrewBotApp.Infrastructure.Repositories;

public sealed partial class BrewSessionUsageWriteRepository
{
    private static readonly TimeSpan impactConfirmationLifetime = TimeSpan.FromMinutes(30);

    private sealed record VerifiedUsageConfirmation(
        string PreviewHash,
        DateTimeOffset IssuedAtUtc,
        DateTimeOffset ExpiresAtUtc,
        DateTimeOffset ConfirmedAtUtc,
        DateTimeOffset VerifiedAtUtc,
        Guid? SourceMessageId,
        byte[]? CallbackDigestCopy
    );

    private async Task<(
        VerifiedUsageConfirmation? Verified,
        BrewUsageReservationPreview? RefreshedPreview,
        CommandError? Error
    )> ValidateTrustedUsageConfirmationAsync(
        UsageImpactGateRequest gate,
        BrewUsageProjectionEvidence evidence,
        IReadOnlyList<BrewSessionUsageProjection.ScopedPlanChoice> resolvedChoices,
        IReadOnlyList<BrewSessionUsageProjection.ScopedSiblingLineChoice> resolvedSiblingChoices,
        CancellationToken cancellationToken
    )
    {
        var confirmation = this.confirmationContext.Current;
        if (confirmation is null || confirmation.UserId != gate.OwnerId)
        {
            return (
                null,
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
                    null,
                    new CommandError(CommandFailureKind.PermissionDenied, "ConfirmedPreviewHash")
                );
            }

            var message = await this
                .unitOfWork.GetTable<ConversationMessageRow>()
                .AsNoTracking()
                .Where(m => m.UserId == gate.OwnerId && m.Id == sourceMessageId)
                .Select(m => new
                {
                    m.Role,
                    m.Kind,
                    m.BrewSessionId,
                })
                .SingleOrDefaultAsync(cancellationToken);

            var messageValid =
                message is not null
                && string.Equals(message.Role, "User", StringComparison.Ordinal)
                && (
                    string.Equals(message.Kind, "Text", StringComparison.Ordinal)
                    || string.Equals(message.Kind, "VoiceTranscript", StringComparison.Ordinal)
                )
                && message.BrewSessionId == gate.BrewSessionId;

            if (!messageValid)
            {
                return (
                    null,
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
                    null,
                    new CommandError(CommandFailureKind.PermissionDenied, "ConfirmedPreviewHash")
                );
            }

            verifiedCallbackDigestCopy = digest.ToArray();
        }

        var clientHash = gate.ConfirmedPreviewHash!;
        if (
            !string.Equals(confirmation.OperationKind, gate.OperationKind, StringComparison.Ordinal)
            || !string.Equals(
                confirmation.IdempotencyKey,
                gate.IdempotencyKey,
                StringComparison.Ordinal
            )
            || confirmation.BrewSessionId != gate.BrewSessionId
            || !string.Equals(confirmation.PreviewHash, clientHash, StringComparison.Ordinal)
        )
        {
            return (
                null,
                null,
                new CommandError(CommandFailureKind.Conflict, "ConfirmedPreviewHash")
            );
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
            || issuedAtUtc > DateTimeOffset.MaxValue - impactConfirmationLifetime
            || issuedAtUtc + impactConfirmationLifetime != expiresAtUtc
            || confirmedAtUtc < issuedAtUtc
            || confirmedAtUtc > nowUtc
            || nowUtc >= expiresAtUtc
        )
        {
            return (
                null,
                null,
                new CommandError(CommandFailureKind.Conflict, "ConfirmedPreviewHash")
            );
        }

        var expectedPreview = BuildReservationImpactPreview(
            gate,
            evidence,
            resolvedChoices,
            resolvedSiblingChoices,
            issuedAtUtc,
            expiresAtUtc
        );
        if (!string.Equals(clientHash, expectedPreview.PreviewHash, StringComparison.Ordinal))
        {
            // Underlying impacts/balances/schedules/versions changed since preview was issued:
            // return a refreshed preview with no mutation.
            var refreshed = BuildReservationImpactPreview(
                gate,
                evidence,
                resolvedChoices,
                resolvedSiblingChoices,
                nowUtc,
                nowUtc + impactConfirmationLifetime
            );
            return (null, refreshed, null);
        }

        return (
            new VerifiedUsageConfirmation(
                expectedPreview.PreviewHash,
                issuedAtUtc,
                expiresAtUtc,
                confirmedAtUtc,
                nowUtc,
                verifiedSourceMessageId,
                verifiedCallbackDigestCopy
            ),
            null,
            null
        );
    }
}
