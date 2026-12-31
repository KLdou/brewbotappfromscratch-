using System.Diagnostics.CodeAnalysis;
using BrewBotApp.Application.Communication.Telegram;
using BrewBotApp.Infrastructure.Persistence.Models.Communication;

namespace BrewBotApp.Infrastructure.Repositories;

internal sealed record VerifiedTelegramBoundInbox(
    TelegramInboxBoundMessage BoundMessage,
    DateTimeOffset DeadlineUtc,
    long SenderUserId,
    Guid VerifiedOwnerUserId,
    Guid IdentityId
);

internal static class TelegramInboxBoundVerification
{
    internal static bool IsValidReceipt([NotNullWhen(true)] TelegramInboxBindReceipt? receipt) =>
        receipt is not null
        && receipt.Fence is not null
        && receipt.Fence.InboxId != Guid.Empty
        && receipt.Fence.LeaseToken != Guid.Empty
        && receipt.Fence.ConcurrencyVersion >= 1L
        && receipt.Fence.LeaseUntil.Offset == TimeSpan.Zero
        && receipt.VerifiedOwnerUserId != Guid.Empty
        && receipt.IdentityId != Guid.Empty;

    internal static bool IsFenceLive(
        TelegramInboxRow row,
        TelegramInboxLeaseFence fence,
        TimeProvider timeProvider
    )
    {
        var nowUtc = TelegramInboxLockedRow.TruncateToPostgresMicroseconds(
            timeProvider.GetUtcNow()
        );
        return TelegramInboxLeaseTransitions.HasLiveMatchingFence(row, fence, nowUtc, out _, out _);
    }

    internal static async Task<VerifiedTelegramBoundInbox?> TryVerifyLockedAsync(
        TelegramInboxRow row,
        string botKey,
        TelegramInboxBindReceipt receipt,
        TimeProvider timeProvider,
        ITelegramIdentityResolver identityResolver,
        CancellationToken cancellationToken
    )
    {
        var lockNowUtc = TelegramInboxLockedRow.TruncateToPostgresMicroseconds(
            timeProvider.GetUtcNow()
        );
        if (
            !string.Equals(row.BotKey, botKey, StringComparison.Ordinal)
            || !TelegramInboxLeaseTransitions.HasLiveMatchingFence(
                row,
                receipt.Fence,
                lockNowUtc,
                out _,
                out _
            )
            || !row.VerifiedUserId.HasValue
            || row.VerifiedUserId.Value != receipt.VerifiedOwnerUserId
            || !row.TelegramUserId.HasValue
            || row.TelegramUserId.Value <= 0L
            || !row.ChatId.HasValue
            || row.ChatId.Value != row.TelegramUserId.Value
        )
        {
            return null;
        }

        var senderUserId = row.TelegramUserId.Value;
        var privateChatId = row.ChatId.Value;
        var verifiedOwnerUserId = row.VerifiedUserId.Value;

        var identityLink = await identityResolver.ResolveAsync(senderUserId, cancellationToken);

        var postResolveNowUtc = TelegramInboxLockedRow.TruncateToPostgresMicroseconds(
            timeProvider.GetUtcNow()
        );
        if (
            !TelegramInboxLeaseTransitions.HasLiveMatchingFence(
                row,
                receipt.Fence,
                postResolveNowUtc,
                out _,
                out var deadlineUtc
            )
            || identityLink is null
            || identityLink.UserId != verifiedOwnerUserId
            || identityLink.IdentityId != receipt.IdentityId
        )
        {
            return null;
        }

        if (
            !TelegramInboxBoundPayloadCodec.TryDecode(
                row.RawUpdate,
                out var telegramMessageId,
                out var text
            )
        )
        {
            return null;
        }

        var boundMessage = new TelegramInboxBoundMessage(
            new TelegramSlashMessage(
                receipt.Fence.InboxId,
                senderUserId,
                privateChatId,
                verifiedOwnerUserId,
                text
            ),
            telegramMessageId
        )
        {
            UpdateId = row.UpdateId,
        };
        return new VerifiedTelegramBoundInbox(
            boundMessage,
            deadlineUtc,
            senderUserId,
            verifiedOwnerUserId,
            receipt.IdentityId
        );
    }

    internal static async Task<bool> TryReverifyIdentityAndFenceAsync(
        TelegramInboxRow row,
        TelegramInboxBindReceipt receipt,
        long senderUserId,
        Guid verifiedOwnerUserId,
        Guid identityId,
        TimeProvider timeProvider,
        ITelegramIdentityResolver identityResolver,
        CancellationToken cancellationToken
    )
    {
        if (!TelegramInboxBoundVerification.IsFenceLive(row, receipt.Fence, timeProvider))
        {
            return false;
        }

        var identityLink = await identityResolver.ResolveAsync(senderUserId, cancellationToken);

        return TelegramInboxBoundVerification.IsFenceLive(row, receipt.Fence, timeProvider)
            && identityLink is not null
            && identityLink.UserId == verifiedOwnerUserId
            && identityLink.IdentityId == identityId;
    }
}
