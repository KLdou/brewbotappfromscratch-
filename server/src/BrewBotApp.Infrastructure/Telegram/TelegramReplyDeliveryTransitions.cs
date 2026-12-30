using System.Diagnostics.CodeAnalysis;
using BrewBotApp.Infrastructure.Repositories;

namespace BrewBotApp.Infrastructure.Telegram;

/// <summary>
/// Pure deterministic lease transitions for <see cref="TelegramReplyDeliveryState"/>.
/// </summary>
internal static class TelegramReplyDeliveryTransitions
{
    private const long claimRequiredVersionHeadroom = 2L;
    private const long finalizeRequiredVersionHeadroom = 1L;

    public static bool TryCreatePending(
        Guid messageId,
        DateTimeOffset createdAtUtc,
        [NotNullWhen(true)] out TelegramReplyDeliveryState? state
    )
    {
        state = null;

        if (messageId == Guid.Empty || createdAtUtc.Offset != TimeSpan.Zero)
        {
            return false;
        }

        var normalizedCreatedAt = TelegramInboxLockedRow.TruncateToPostgresMicroseconds(
            createdAtUtc
        );
        state = new TelegramReplyDeliveryState(
            messageId,
            TelegramReplyDeliveryStatus.Pending,
            1L,
            0,
            normalizedCreatedAt,
            normalizedCreatedAt,
            null,
            null,
            null
        );
        return true;
    }

    public static bool TryClaim(
        TelegramReplyDeliveryState? state,
        Guid leaseToken,
        DateTimeOffset nowUtc,
        DateTimeOffset leaseUntilUtc,
        [NotNullWhen(true)] out TelegramReplyDeliveryState? updatedState,
        [NotNullWhen(true)] out TelegramReplyDeliveryLeaseFence? fence
    )
    {
        updatedState = null;
        fence = null;

        if (
            leaseToken == Guid.Empty
            || nowUtc.Offset != TimeSpan.Zero
            || leaseUntilUtc.Offset != TimeSpan.Zero
        )
        {
            return false;
        }

        if (
            !TelegramReplyDeliveryTransitions.TryValidateState(
                state,
                out var normalizedCreatedAt,
                out var normalizedUpdatedAt,
                out var normalizedCurrentLeaseUntil
            )
        )
        {
            return false;
        }

        var normalizedNow = TelegramInboxLockedRow.TruncateToPostgresMicroseconds(nowUtc);
        var normalizedLeaseUntil = TelegramInboxLockedRow.TruncateToPostgresMicroseconds(
            leaseUntilUtc
        );
        if (
            normalizedLeaseUntil <= normalizedNow
            || normalizedNow < normalizedUpdatedAt
            || state.Attempts > int.MaxValue - 1
            || state.Version
                > long.MaxValue - TelegramReplyDeliveryTransitions.claimRequiredVersionHeadroom
        )
        {
            return false;
        }

        if (state.Status == TelegramReplyDeliveryStatus.Pending)
        {
            // Allowed.
        }
        else if (state.Status == TelegramReplyDeliveryStatus.Claimed)
        {
            if (
                state.LeaseToken!.Value == leaseToken
                || normalizedNow < normalizedCurrentLeaseUntil!.Value
            )
            {
                return false;
            }
        }
        else
        {
            return false;
        }

        var nextVersion = state.Version + 1L;
        var nextAttempts = state.Attempts + 1;
        updatedState = new TelegramReplyDeliveryState(
            state.MessageId,
            TelegramReplyDeliveryStatus.Claimed,
            nextVersion,
            nextAttempts,
            normalizedCreatedAt,
            normalizedNow,
            leaseToken,
            normalizedLeaseUntil,
            null
        );
        fence = new TelegramReplyDeliveryLeaseFence(
            state.MessageId,
            nextVersion,
            leaseToken,
            normalizedLeaseUntil
        );
        return true;
    }

    public static bool TryMarkSent(
        TelegramReplyDeliveryState? state,
        TelegramReplyDeliveryLeaseFence? fence,
        long telegramMessageId,
        DateTimeOffset nowUtc,
        [NotNullWhen(true)] out TelegramReplyDeliveryState? updatedState
    )
    {
        updatedState = null;

        if (telegramMessageId <= 0L)
        {
            return false;
        }

        if (
            !TelegramReplyDeliveryTransitions.TryValidateLiveCompletion(
                state,
                fence,
                nowUtc,
                out var normalizedCreatedAt,
                out var normalizedNow
            )
        )
        {
            return false;
        }

        updatedState = new TelegramReplyDeliveryState(
            state.MessageId,
            TelegramReplyDeliveryStatus.Sent,
            state.Version + 1L,
            state.Attempts,
            normalizedCreatedAt,
            normalizedNow,
            null,
            null,
            telegramMessageId
        );
        return true;
    }

    public static bool TryReleaseForRetry(
        TelegramReplyDeliveryState? state,
        TelegramReplyDeliveryLeaseFence? fence,
        DateTimeOffset nowUtc,
        [NotNullWhen(true)] out TelegramReplyDeliveryState? updatedState
    )
    {
        updatedState = null;

        if (
            !TelegramReplyDeliveryTransitions.TryValidateLiveCompletion(
                state,
                fence,
                nowUtc,
                out var normalizedCreatedAt,
                out var normalizedNow
            )
        )
        {
            return false;
        }

        updatedState = new TelegramReplyDeliveryState(
            state.MessageId,
            TelegramReplyDeliveryStatus.Pending,
            state.Version + 1L,
            state.Attempts,
            normalizedCreatedAt,
            normalizedNow,
            null,
            null,
            null
        );
        return true;
    }

    public static bool TrySuppress(
        TelegramReplyDeliveryState? state,
        TelegramReplyDeliveryLeaseFence? fence,
        DateTimeOffset nowUtc,
        [NotNullWhen(true)] out TelegramReplyDeliveryState? updatedState
    )
    {
        updatedState = null;

        if (
            !TelegramReplyDeliveryTransitions.TryValidateLiveCompletion(
                state,
                fence,
                nowUtc,
                out var normalizedCreatedAt,
                out var normalizedNow
            )
        )
        {
            return false;
        }

        updatedState = new TelegramReplyDeliveryState(
            state.MessageId,
            TelegramReplyDeliveryStatus.Suppressed,
            state.Version + 1L,
            state.Attempts,
            normalizedCreatedAt,
            normalizedNow,
            null,
            null,
            null
        );
        return true;
    }

    private static bool TryValidateLiveCompletion(
        [NotNullWhen(true)] TelegramReplyDeliveryState? state,
        [NotNullWhen(true)] TelegramReplyDeliveryLeaseFence? fence,
        DateTimeOffset nowUtc,
        out DateTimeOffset normalizedCreatedAt,
        out DateTimeOffset normalizedNow
    )
    {
        normalizedCreatedAt = default;
        normalizedNow = default;

        if (
            !TelegramReplyDeliveryTransitions.HasLiveMatchingFence(
                state,
                fence,
                nowUtc,
                out normalizedCreatedAt,
                out normalizedNow
            )
        )
        {
            return false;
        }

        if (
            state.Version
            > long.MaxValue - TelegramReplyDeliveryTransitions.finalizeRequiredVersionHeadroom
        )
        {
            return false;
        }

        return true;
    }

    private static bool HasLiveMatchingFence(
        [NotNullWhen(true)] TelegramReplyDeliveryState? state,
        [NotNullWhen(true)] TelegramReplyDeliveryLeaseFence? fence,
        DateTimeOffset nowUtc,
        out DateTimeOffset normalizedCreatedAt,
        out DateTimeOffset normalizedNow
    )
    {
        normalizedCreatedAt = default;
        normalizedNow = default;

        if (
            fence is null
            || fence.MessageId == Guid.Empty
            || fence.Version < 1L
            || fence.LeaseToken == Guid.Empty
            || fence.LeaseUntil.Offset != TimeSpan.Zero
            || nowUtc.Offset != TimeSpan.Zero
        )
        {
            return false;
        }

        if (
            !TelegramReplyDeliveryTransitions.TryValidateState(
                state,
                out normalizedCreatedAt,
                out var normalizedUpdatedAt,
                out var normalizedCurrentLeaseUntil
            )
        )
        {
            return false;
        }

        if (state.Status != TelegramReplyDeliveryStatus.Claimed)
        {
            return false;
        }

        normalizedNow = TelegramInboxLockedRow.TruncateToPostgresMicroseconds(nowUtc);
        var normalizedFenceLeaseUntil = TelegramInboxLockedRow.TruncateToPostgresMicroseconds(
            fence.LeaseUntil
        );

        if (
            fence.MessageId != state.MessageId
            || fence.Version != state.Version
            || fence.LeaseToken != state.LeaseToken!.Value
            || normalizedFenceLeaseUntil != normalizedCurrentLeaseUntil!.Value
            || normalizedNow < normalizedUpdatedAt
            || normalizedNow >= normalizedCurrentLeaseUntil.Value
        )
        {
            return false;
        }

        return true;
    }

    private static bool TryValidateState(
        [NotNullWhen(true)] TelegramReplyDeliveryState? state,
        out DateTimeOffset normalizedCreatedAt,
        out DateTimeOffset normalizedUpdatedAt,
        out DateTimeOffset? normalizedLeaseUntil
    )
    {
        normalizedCreatedAt = default;
        normalizedUpdatedAt = default;
        normalizedLeaseUntil = null;

        if (
            state is null
            || state.MessageId == Guid.Empty
            || state.Version < 1L
            || state.Attempts < 0
            || state.CreatedAt.Offset != TimeSpan.Zero
            || state.UpdatedAt.Offset != TimeSpan.Zero
        )
        {
            return false;
        }

        normalizedCreatedAt = TelegramInboxLockedRow.TruncateToPostgresMicroseconds(
            state.CreatedAt
        );
        normalizedUpdatedAt = TelegramInboxLockedRow.TruncateToPostgresMicroseconds(
            state.UpdatedAt
        );
        if (normalizedUpdatedAt < normalizedCreatedAt)
        {
            return false;
        }

        switch (state.Status)
        {
            case TelegramReplyDeliveryStatus.Pending:
                return !state.LeaseToken.HasValue
                    && !state.LeaseUntil.HasValue
                    && !state.SentTelegramMessageId.HasValue;

            case TelegramReplyDeliveryStatus.Claimed:
                if (
                    state.Attempts < 1
                    || !state.LeaseToken.HasValue
                    || state.LeaseToken.Value == Guid.Empty
                    || !state.LeaseUntil.HasValue
                    || state.LeaseUntil.Value.Offset != TimeSpan.Zero
                    || state.SentTelegramMessageId.HasValue
                )
                {
                    return false;
                }

                var truncatedLeaseUntil = TelegramInboxLockedRow.TruncateToPostgresMicroseconds(
                    state.LeaseUntil.Value
                );
                if (truncatedLeaseUntil <= normalizedUpdatedAt)
                {
                    return false;
                }

                normalizedLeaseUntil = truncatedLeaseUntil;
                return true;

            case TelegramReplyDeliveryStatus.Sent:
                return state.Attempts >= 1
                    && !state.LeaseToken.HasValue
                    && !state.LeaseUntil.HasValue
                    && state.SentTelegramMessageId.HasValue
                    && state.SentTelegramMessageId.Value > 0L;

            case TelegramReplyDeliveryStatus.Suppressed:
                return state.Attempts >= 1
                    && !state.LeaseToken.HasValue
                    && !state.LeaseUntil.HasValue
                    && !state.SentTelegramMessageId.HasValue;

            default:
                return false;
        }
    }
}
