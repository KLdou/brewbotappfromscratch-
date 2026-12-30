using System.Diagnostics.CodeAnalysis;
using BrewBotApp.Application.Communication.Telegram;
using BrewBotApp.Infrastructure.Persistence.Models.Communication;

namespace BrewBotApp.Infrastructure.Repositories;

/// <summary>
/// Deterministic in-memory row transitions for <see cref="TelegramInboxRow"/> quarantine leases,
/// intended for execution inside a short EF Core transaction with optimistic concurrency.
/// </summary>
internal static class TelegramInboxLeaseTransitions
{
    internal const string ReceivedStatus = "Received";
    internal const string ClaimedStatus = "Claimed";
    internal const string ProcessedStatus = "Processed";
    internal const string RejectedStatus = "Rejected";
    internal const string FailedStatus = "Failed";
    internal const string AccessDeniedErrorCode = "access_denied";

    private const long postgresMicrosecondTicks = 10L;
    private const long claimRequiredVersionHeadroom = 3L;
    private const long bindRequiredVersionHeadroom = 2L;
    private const long finalizeRequiredVersionHeadroom = 1L;

    internal static bool TryClaim(
        TelegramInboxRow row,
        Guid leaseToken,
        DateTimeOffset nowUtc,
        DateTimeOffset leaseUntilUtc,
        [NotNullWhen(true)] out TelegramInboxLeaseFence? fence
    )
    {
        ArgumentNullException.ThrowIfNull(row);
        fence = null;

        if (
            leaseToken == Guid.Empty
            || nowUtc.Offset != TimeSpan.Zero
            || leaseUntilUtc.Offset != TimeSpan.Zero
        )
        {
            return false;
        }

        var normalizedNow = TelegramInboxLeaseTransitions.TruncateToPostgresMicroseconds(nowUtc);
        var normalizedLeaseUntil = TelegramInboxLeaseTransitions.TruncateToPostgresMicroseconds(
            leaseUntilUtc
        );
        if (normalizedLeaseUntil <= normalizedNow)
        {
            return false;
        }

        if (
            !TelegramInboxLeaseTransitions.HasValidBaseFields(row)
            || normalizedNow
                < TelegramInboxLeaseTransitions.TruncateToPostgresMicroseconds(row.UpdatedAt)
            || row.Attempts > int.MaxValue - 1
            || row.ConcurrencyVersion
                > long.MaxValue - TelegramInboxLeaseTransitions.claimRequiredVersionHeadroom
        )
        {
            return false;
        }

        if (
            string.Equals(
                row.Status,
                TelegramInboxLeaseTransitions.ReceivedStatus,
                StringComparison.Ordinal
            )
        )
        {
            if (row.LeaseOwner.HasValue || row.LeaseUntil.HasValue)
            {
                return false;
            }
        }
        else if (
            string.Equals(
                row.Status,
                TelegramInboxLeaseTransitions.ClaimedStatus,
                StringComparison.Ordinal
            )
        )
        {
            if (
                !row.LeaseOwner.HasValue
                || row.LeaseOwner.Value == Guid.Empty
                || !row.LeaseUntil.HasValue
                || row.Attempts < 1
                || row.LeaseOwner.Value == leaseToken
            )
            {
                return false;
            }

            var currentLeaseUntil = TelegramInboxLeaseTransitions.TruncateToPostgresMicroseconds(
                row.LeaseUntil.Value
            );
            if (normalizedNow < currentLeaseUntil)
            {
                return false;
            }
        }
        else
        {
            return false;
        }

        row.Status = TelegramInboxLeaseTransitions.ClaimedStatus;
        row.LeaseOwner = leaseToken;
        row.LeaseUntil = normalizedLeaseUntil;
        row.Attempts += 1;
        row.ConcurrencyVersion += 1L;
        row.UpdatedAt = normalizedNow;

        fence = new TelegramInboxLeaseFence(
            row.Id,
            leaseToken,
            row.ConcurrencyVersion,
            normalizedLeaseUntil
        );
        return true;
    }

    internal static bool TryBind(
        TelegramInboxRow row,
        TelegramInboxLeaseFence? fence,
        long telegramUserId,
        TelegramIdentityLink? identityLink,
        DateTimeOffset nowUtc,
        [NotNullWhen(true)] out TelegramInboxLeaseFence? refreshedFence
    )
    {
        ArgumentNullException.ThrowIfNull(row);
        refreshedFence = null;

        if (
            identityLink is null
            || identityLink.UserId == Guid.Empty
            || identityLink.IdentityId == Guid.Empty
            || telegramUserId <= 0L
            || !row.TelegramUserId.HasValue
            || row.TelegramUserId.Value <= 0L
            || row.TelegramUserId.Value != telegramUserId
        )
        {
            return false;
        }

        if (
            !TelegramInboxLeaseTransitions.HasLiveMatchingFence(
                row,
                fence,
                nowUtc,
                out var normalizedNow,
                out var normalizedLeaseUntil
            )
        )
        {
            return false;
        }

        if (
            (row.VerifiedUserId.HasValue && row.VerifiedUserId.Value != identityLink.UserId)
            || row.ConcurrencyVersion
                > long.MaxValue - TelegramInboxLeaseTransitions.bindRequiredVersionHeadroom
        )
        {
            return false;
        }

        row.VerifiedUserId = identityLink.UserId;
        row.ConcurrencyVersion += 1L;
        row.UpdatedAt = normalizedNow;

        refreshedFence = new TelegramInboxLeaseFence(
            row.Id,
            fence!.LeaseToken,
            row.ConcurrencyVersion,
            normalizedLeaseUntil
        );
        return true;
    }

    internal static bool TryReject(
        TelegramInboxRow row,
        TelegramInboxLeaseFence? fence,
        DateTimeOffset nowUtc
    )
    {
        ArgumentNullException.ThrowIfNull(row);

        if (
            !TelegramInboxLeaseTransitions.HasLiveMatchingFence(
                row,
                fence,
                nowUtc,
                out var normalizedNow,
                out _
            )
        )
        {
            return false;
        }

        if (
            row.ConcurrencyVersion
            > long.MaxValue - TelegramInboxLeaseTransitions.finalizeRequiredVersionHeadroom
        )
        {
            return false;
        }

        row.Status = TelegramInboxLeaseTransitions.RejectedStatus;
        row.LeaseOwner = null;
        row.LeaseUntil = null;
        row.ErrorCode = TelegramInboxLeaseTransitions.AccessDeniedErrorCode;
        row.ConcurrencyVersion += 1L;
        row.UpdatedAt = normalizedNow;
        return true;
    }

    internal static bool TryProcess(
        TelegramInboxRow row,
        TelegramInboxLeaseFence? fence,
        DateTimeOffset nowUtc
    )
    {
        ArgumentNullException.ThrowIfNull(row);

        if (
            !TelegramInboxLeaseTransitions.HasLiveMatchingFence(
                row,
                fence,
                nowUtc,
                out var normalizedNow,
                out _
            )
            || !row.VerifiedUserId.HasValue
            || row.VerifiedUserId.Value == Guid.Empty
            || row.ConcurrencyVersion
                > long.MaxValue - TelegramInboxLeaseTransitions.finalizeRequiredVersionHeadroom
        )
        {
            return false;
        }

        row.Status = TelegramInboxLeaseTransitions.ProcessedStatus;
        row.LeaseOwner = null;
        row.LeaseUntil = null;
        row.ErrorCode = null;
        row.ConcurrencyVersion += 1L;
        row.UpdatedAt = normalizedNow;
        return true;
    }

    internal static bool HasLiveMatchingFence(
        TelegramInboxRow row,
        TelegramInboxLeaseFence? fence,
        DateTimeOffset nowUtc,
        out DateTimeOffset normalizedNow,
        out DateTimeOffset normalizedLeaseUntil
    )
    {
        normalizedNow = default;
        normalizedLeaseUntil = default;

        if (
            fence is null
            || nowUtc.Offset != TimeSpan.Zero
            || fence.LeaseUntil.Offset != TimeSpan.Zero
            || !TelegramInboxLeaseTransitions.HasValidBaseFields(row)
            || row.Attempts < 1
            || !string.Equals(
                row.Status,
                TelegramInboxLeaseTransitions.ClaimedStatus,
                StringComparison.Ordinal
            )
            || !row.LeaseOwner.HasValue
            || row.LeaseOwner.Value == Guid.Empty
            || !row.LeaseUntil.HasValue
        )
        {
            return false;
        }

        normalizedNow = TelegramInboxLeaseTransitions.TruncateToPostgresMicroseconds(nowUtc);
        normalizedLeaseUntil = TelegramInboxLeaseTransitions.TruncateToPostgresMicroseconds(
            row.LeaseUntil.Value
        );
        var normalizedFenceLeaseUntil =
            TelegramInboxLeaseTransitions.TruncateToPostgresMicroseconds(fence.LeaseUntil);

        if (
            fence.InboxId != row.Id
            || fence.LeaseToken != row.LeaseOwner.Value
            || fence.ConcurrencyVersion != row.ConcurrencyVersion
            || normalizedFenceLeaseUntil != normalizedLeaseUntil
            || normalizedNow
                < TelegramInboxLeaseTransitions.TruncateToPostgresMicroseconds(row.UpdatedAt)
            || normalizedNow >= normalizedLeaseUntil
        )
        {
            return false;
        }

        return true;
    }

    private static bool HasValidBaseFields(TelegramInboxRow row)
    {
        return row.Id != Guid.Empty
            && !string.IsNullOrWhiteSpace(row.BotKey)
            && row.Attempts >= 0
            && row.ConcurrencyVersion >= 1L
            && (!row.VerifiedUserId.HasValue || row.VerifiedUserId.Value != Guid.Empty)
            && row.ErrorCode is null;
    }

    private static DateTimeOffset TruncateToPostgresMicroseconds(DateTimeOffset value)
    {
        var utcTicks = value.UtcTicks;
        var truncatedTicks =
            utcTicks - (utcTicks % TelegramInboxLeaseTransitions.postgresMicrosecondTicks);
        return new DateTimeOffset(truncatedTicks, TimeSpan.Zero);
    }
}
