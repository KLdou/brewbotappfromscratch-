using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using BrewBotApp.Infrastructure.Persistence.Models.Communication;
using BrewBotApp.Infrastructure.Telegram;

namespace BrewBotApp.Infrastructure.Repositories;

internal sealed class TelegramReplyConversationLockRow
{
    public Guid ConversationId { get; init; }
    public bool HasOtherUserHistory { get; init; }
}

internal sealed class TelegramReplySourceMessageRow
{
    public Guid MessageId { get; init; }
    public Guid ConversationId { get; init; }
    public Guid UserId { get; init; }
    public Guid? InboxId { get; init; }
    public string Role { get; init; } = string.Empty;
    public string Kind { get; init; } = string.Empty;
    public string? BotKey { get; init; }
    public long? ChatId { get; init; }
    public long? TelegramMessageId { get; init; }
    public string Text { get; init; } = string.Empty;
}

internal sealed class TelegramReplySourceInboxRow
{
    public Guid InboxId { get; init; }
    public string BotKey { get; init; } = string.Empty;
    public long? TelegramUserId { get; init; }
    public Guid? VerifiedUserId { get; init; }
    public long? ChatId { get; init; }
    public string Status { get; init; } = string.Empty;
    public string? RawUpdateJson { get; init; }
    public Guid? LeaseOwner { get; init; }
    public DateTimeOffset? LeaseUntil { get; init; }
    public int Attempts { get; init; }
    public string? ErrorCode { get; init; }
    public long ConcurrencyVersion { get; init; }
}

internal sealed class TelegramReplyUserLockRow
{
    public Guid UserId { get; init; }
    public DateTimeOffset? ArchivedAt { get; init; }
}

internal sealed class TelegramReplyIdentityLockRow
{
    public Guid IdentityId { get; init; }
    public Guid UserId { get; init; }
}

internal sealed class TelegramReplyAccessLockRow
{
    public Guid AccessId { get; init; }
    public bool Allowed { get; init; }
}

internal enum TelegramReplyDeliveryAccessStatus
{
    Unavailable,
    Allowed,
    PermanentDenial,
}

internal sealed class TelegramReplyOriginalOutcomeRow
{
    public Guid OriginalInboxId { get; init; }
    public string OriginalBotKey { get; init; } = string.Empty;
    public long? OriginalTelegramUserId { get; init; }
    public Guid? OriginalVerifiedUserId { get; init; }
    public long? OriginalChatId { get; init; }
    public string OriginalStatus { get; init; } = string.Empty;
    public string? OriginalRawUpdateJson { get; init; }
    public Guid? OriginalLeaseOwner { get; init; }
    public DateTimeOffset? OriginalLeaseUntil { get; init; }
    public int OriginalAttempts { get; init; }
    public string? OriginalErrorCode { get; init; }
    public long OriginalConcurrencyVersion { get; init; }
    public Guid OutboxId { get; init; }
    public Guid OutboxUserId { get; init; }
    public Guid OutboxMessageId { get; init; }
    public string OutboxPlainText { get; init; } = string.Empty;
    public string OutboxStatus { get; init; } = string.Empty;
    public int OutboxAttempts { get; init; }
    public Guid? OutboxLeaseToken { get; init; }
    public DateTimeOffset? OutboxLeaseUntil { get; init; }
    public long? OutboxSentTelegramMessageId { get; init; }
    public DateTimeOffset OutboxCreatedAt { get; init; }
    public DateTimeOffset OutboxUpdatedAt { get; init; }
    public long OutboxConcurrencyVersion { get; init; }
}

internal static class TelegramReplySourceValidation
{
    internal const string ExpectedUserRole = "User";
    internal const string ExpectedTextKind = "Text";
    internal const string AssistantRole = "Assistant";

    internal static bool IsValidStageInput(
        [NotNullWhen(true)] TelegramInboxBindReceipt? bindReceipt,
        [NotNullWhen(true)] TelegramConversationAppendReceipt? appendReceipt,
        [NotNullWhen(true)] string? plainText
    ) =>
        TelegramInboxBoundVerification.IsValidReceipt(bindReceipt)
        && appendReceipt is not null
        && appendReceipt.MessageId != Guid.Empty
        && appendReceipt.ConversationId != Guid.Empty
        && appendReceipt.Disposition
            is TelegramConversationAppendDisposition.Inserted
                or TelegramConversationAppendDisposition.SameInbox
        && TelegramPlainTextSendRequest.IsValidPlainText(plainText);

    internal static bool IsValidDuplicateInput(
        [NotNullWhen(true)] TelegramInboxBindReceipt? bindReceipt,
        [NotNullWhen(true)] TelegramConversationAppendReceipt? appendReceipt
    ) =>
        TelegramInboxBoundVerification.IsValidReceipt(bindReceipt)
        && appendReceipt is not null
        && appendReceipt.MessageId != Guid.Empty
        && appendReceipt.ConversationId != Guid.Empty
        && appendReceipt.Disposition == TelegramConversationAppendDisposition.DuplicateUpdate;

    internal static bool IsMatchingPrivateConversation(
        Guid expectedConversationId,
        [NotNullWhen(true)] TelegramReplyConversationLockRow? conversationRow
    ) =>
        expectedConversationId != Guid.Empty
        && conversationRow is not null
        && conversationRow.ConversationId == expectedConversationId
        && !conversationRow.HasOtherUserHistory;

    internal static bool IsMatchingPrivateSourceMessage(
        string botKey,
        VerifiedTelegramBoundInbox verified,
        TelegramConversationAppendReceipt appendReceipt,
        [NotNullWhen(true)] TelegramReplySourceMessageRow? messageRow,
        bool expectSameInbox
    )
    {
        if (
            messageRow is null
            || !messageRow.InboxId.HasValue
            || messageRow.InboxId.Value == Guid.Empty
        )
        {
            return false;
        }

        var message = verified.BoundMessage.Message;
        if (
            message.Text is null
            || messageRow.ConversationId != appendReceipt.ConversationId
            || !TelegramReplySourceValidation.HasMatchingImmutableSourceMessageFields(
                botKey,
                appendReceipt.MessageId,
                verified.VerifiedOwnerUserId,
                message.PrivateChatId,
                verified.BoundMessage.TelegramMessageId,
                message.Text,
                messageRow
            )
        )
        {
            return false;
        }

        return expectSameInbox
            ? messageRow.InboxId.Value == message.CorrelationId
            : messageRow.InboxId.Value != message.CorrelationId;
    }

    internal static bool IsMatchingDeliverySourceMessage(
        string botKey,
        Guid expectedMessageId,
        Guid expectedInboxId,
        Guid expectedOwnerUserId,
        long expectedChatId,
        long expectedTelegramMessageId,
        string expectedText,
        [NotNullWhen(true)] TelegramReplySourceMessageRow? messageRow
    ) =>
        expectedMessageId != Guid.Empty
        && expectedInboxId != Guid.Empty
        && expectedOwnerUserId != Guid.Empty
        && messageRow is not null
        && messageRow.ConversationId != Guid.Empty
        && messageRow.InboxId.HasValue
        && messageRow.InboxId.Value == expectedInboxId
        && TelegramReplySourceValidation.HasMatchingImmutableSourceMessageFields(
            botKey,
            expectedMessageId,
            expectedOwnerUserId,
            expectedChatId,
            expectedTelegramMessageId,
            expectedText,
            messageRow
        );

    internal static bool IsValidOriginalDuplicateOutcome(
        string botKey,
        VerifiedTelegramBoundInbox verified,
        Guid expectedOriginalInboxId,
        Guid expectedMessageId,
        [NotNullWhen(true)] TelegramReplyOriginalOutcomeRow? snapshot
    )
    {
        var currentMessage = verified.BoundMessage.Message;
        if (
            snapshot is null
            || expectedOriginalInboxId == Guid.Empty
            || expectedOriginalInboxId == currentMessage.CorrelationId
            || expectedMessageId == Guid.Empty
        )
        {
            return false;
        }

        if (
            !TelegramReplySourceValidation.IsValidProcessedInboxFields(
                botKey,
                expectedOriginalInboxId,
                snapshot.OriginalInboxId,
                snapshot.OriginalBotKey,
                snapshot.OriginalTelegramUserId,
                snapshot.OriginalVerifiedUserId,
                snapshot.OriginalChatId,
                snapshot.OriginalStatus,
                snapshot.OriginalLeaseOwner,
                snapshot.OriginalLeaseUntil,
                snapshot.OriginalAttempts,
                snapshot.OriginalErrorCode,
                snapshot.OriginalConcurrencyVersion
            )
            || snapshot.OriginalTelegramUserId!.Value != verified.SenderUserId
            || snapshot.OriginalVerifiedUserId!.Value != verified.VerifiedOwnerUserId
            || snapshot.OriginalChatId!.Value != currentMessage.PrivateChatId
        )
        {
            return false;
        }

        if (
            !TelegramReplySourceValidation.TryDecodeRawUpdateJson(
                snapshot.OriginalRawUpdateJson,
                out var originalTelegramMessageId,
                out var originalText
            )
            || originalTelegramMessageId != verified.BoundMessage.TelegramMessageId
            || !string.Equals(originalText, currentMessage.Text, StringComparison.Ordinal)
        )
        {
            return false;
        }

        return TelegramReplySourceValidation.TryValidateOutboxState(
            snapshot.OutboxId,
            snapshot.OutboxUserId,
            snapshot.OutboxMessageId,
            snapshot.OutboxPlainText,
            snapshot.OutboxStatus,
            snapshot.OutboxAttempts,
            snapshot.OutboxLeaseToken,
            snapshot.OutboxLeaseUntil,
            snapshot.OutboxSentTelegramMessageId,
            snapshot.OutboxCreatedAt,
            snapshot.OutboxUpdatedAt,
            snapshot.OutboxConcurrencyVersion,
            verified.VerifiedOwnerUserId,
            expectedMessageId,
            out _
        );
    }

    internal static bool IsValidSourceInboxRow(
        string botKey,
        Guid expectedInboxId,
        [NotNullWhen(true)] TelegramReplySourceInboxRow? row,
        out long telegramMessageId,
        [NotNullWhen(true)] out string? text
    )
    {
        telegramMessageId = 0L;
        text = null;

        if (
            row is null
            || !TelegramReplySourceValidation.IsValidProcessedInboxFields(
                botKey,
                expectedInboxId,
                row.InboxId,
                row.BotKey,
                row.TelegramUserId,
                row.VerifiedUserId,
                row.ChatId,
                row.Status,
                row.LeaseOwner,
                row.LeaseUntil,
                row.Attempts,
                row.ErrorCode,
                row.ConcurrencyVersion
            )
        )
        {
            return false;
        }

        return TelegramReplySourceValidation.TryDecodeRawUpdateJson(
            row.RawUpdateJson,
            out telegramMessageId,
            out text
        );
    }

    internal static bool TryParseOutboxStatus(
        string? status,
        out TelegramReplyDeliveryStatus parsed
    )
    {
        if (
            string.Equals(
                status,
                nameof(TelegramReplyDeliveryStatus.Pending),
                StringComparison.Ordinal
            )
        )
        {
            parsed = TelegramReplyDeliveryStatus.Pending;
            return true;
        }

        if (
            string.Equals(
                status,
                nameof(TelegramReplyDeliveryStatus.Claimed),
                StringComparison.Ordinal
            )
        )
        {
            parsed = TelegramReplyDeliveryStatus.Claimed;
            return true;
        }

        if (
            string.Equals(
                status,
                nameof(TelegramReplyDeliveryStatus.Sent),
                StringComparison.Ordinal
            )
        )
        {
            parsed = TelegramReplyDeliveryStatus.Sent;
            return true;
        }

        if (
            string.Equals(
                status,
                nameof(TelegramReplyDeliveryStatus.Suppressed),
                StringComparison.Ordinal
            )
        )
        {
            parsed = TelegramReplyDeliveryStatus.Suppressed;
            return true;
        }

        parsed = default;
        return false;
    }

    internal static bool IsValidDeliveryFence(
        [NotNullWhen(true)] TelegramReplyDeliveryLeaseFence? fence
    ) =>
        fence is not null
        && fence.MessageId != Guid.Empty
        && fence.Version >= 1L
        && fence.Version < long.MaxValue
        && fence.LeaseToken != Guid.Empty
        && fence.LeaseUntil.Offset == TimeSpan.Zero
        && (fence.LeaseUntil.UtcTicks % TelegramInboxLockedRow.PostgresMicrosecondTicks) == 0L;

    internal static bool TryMapOutboxState(
        TelegramReplyOutboxRow? row,
        Guid expectedUserId,
        Guid expectedMessageId,
        [NotNullWhen(true)] out TelegramReplyDeliveryState? state
    )
    {
        state = null;
        if (row is null)
        {
            return false;
        }

        return TelegramReplySourceValidation.TryValidateOutboxState(
            row.Id,
            row.UserId,
            row.MessageId,
            row.PlainText,
            row.Status,
            row.Attempts,
            row.LeaseToken,
            row.LeaseUntil,
            row.SentTelegramMessageId,
            row.CreatedAt,
            row.UpdatedAt,
            row.ConcurrencyVersion,
            expectedUserId,
            expectedMessageId,
            out state
        );
    }

    internal static TelegramReplyDeliveryAccessStatus ClassifyDeliveryAccess(
        Guid expectedOwnerUserId,
        IReadOnlyList<TelegramReplyUserLockRow> users,
        IReadOnlyList<TelegramReplyIdentityLockRow> activeIdentities,
        IReadOnlyList<TelegramReplyAccessLockRow> accessRows,
        out Guid? identityId
    )
    {
        identityId = null;

        if (expectedOwnerUserId == Guid.Empty)
        {
            return TelegramReplyDeliveryAccessStatus.Unavailable;
        }

        // Missing, mismatched, or ambiguous owner/identity/allowlist rows, or malformed identifiers,
        // must fail closed as Unavailable, never permanent denial.
        if (
            users.Count != 1
            || users[0].UserId != expectedOwnerUserId
            || activeIdentities.Count > 1
            || accessRows.Count > 1
            || (
                activeIdentities.Count == 1
                && (
                    activeIdentities[0].IdentityId == Guid.Empty
                    || activeIdentities[0].UserId == Guid.Empty
                )
            )
            || (accessRows.Count == 1 && accessRows[0].AccessId == Guid.Empty)
        )
        {
            return TelegramReplyDeliveryAccessStatus.Unavailable;
        }

        if (accessRows.Count == 1 && !accessRows[0].Allowed)
        {
            return TelegramReplyDeliveryAccessStatus.PermanentDenial;
        }

        if (activeIdentities.Count == 1 && activeIdentities[0].UserId != expectedOwnerUserId)
        {
            return TelegramReplyDeliveryAccessStatus.PermanentDenial;
        }

        if (users[0].ArchivedAt.HasValue)
        {
            return TelegramReplyDeliveryAccessStatus.PermanentDenial;
        }

        if (
            activeIdentities.Count == 1
            && activeIdentities[0].UserId == expectedOwnerUserId
            && accessRows.Count == 1
            && accessRows[0].Allowed
        )
        {
            identityId = activeIdentities[0].IdentityId;
            return TelegramReplyDeliveryAccessStatus.Allowed;
        }

        return TelegramReplyDeliveryAccessStatus.Unavailable;
    }

    private static bool HasMatchingImmutableSourceMessageFields(
        string botKey,
        Guid expectedMessageId,
        Guid expectedOwnerUserId,
        long expectedChatId,
        long expectedTelegramMessageId,
        string expectedText,
        TelegramReplySourceMessageRow messageRow
    ) =>
        messageRow.MessageId == expectedMessageId
        && messageRow.UserId == expectedOwnerUserId
        && string.Equals(
            messageRow.Role,
            TelegramReplySourceValidation.ExpectedUserRole,
            StringComparison.Ordinal
        )
        && string.Equals(
            messageRow.Kind,
            TelegramReplySourceValidation.ExpectedTextKind,
            StringComparison.Ordinal
        )
        && string.Equals(messageRow.BotKey, botKey, StringComparison.Ordinal)
        && messageRow.ChatId.HasValue
        && messageRow.ChatId.Value == expectedChatId
        && messageRow.TelegramMessageId.HasValue
        && messageRow.TelegramMessageId.Value == expectedTelegramMessageId
        && string.Equals(messageRow.Text, expectedText, StringComparison.Ordinal);

    private static bool IsValidProcessedInboxFields(
        string expectedBotKey,
        Guid expectedInboxId,
        Guid inboxId,
        string botKey,
        long? telegramUserId,
        Guid? verifiedUserId,
        long? chatId,
        string status,
        Guid? leaseOwner,
        DateTimeOffset? leaseUntil,
        int attempts,
        string? errorCode,
        long concurrencyVersion
    ) =>
        expectedInboxId != Guid.Empty
        && inboxId == expectedInboxId
        && string.Equals(botKey, expectedBotKey, StringComparison.Ordinal)
        && telegramUserId is > 0L
        && verifiedUserId.HasValue
        && verifiedUserId.Value != Guid.Empty
        && chatId.HasValue
        && chatId.Value == telegramUserId.Value
        && string.Equals(
            status,
            TelegramInboxLeaseTransitions.ProcessedStatus,
            StringComparison.Ordinal
        )
        && !leaseOwner.HasValue
        && !leaseUntil.HasValue
        && attempts >= 1
        && errorCode is null
        && concurrencyVersion >= 1L;

    private static bool TryDecodeRawUpdateJson(
        string? rawUpdateJson,
        out long telegramMessageId,
        [NotNullWhen(true)] out string? text
    )
    {
        telegramMessageId = 0L;
        text = null;

        if (string.IsNullOrWhiteSpace(rawUpdateJson))
        {
            return false;
        }

        try
        {
            using var document = JsonDocument.Parse(rawUpdateJson);
            return TelegramInboxBoundPayloadCodec.TryDecode(
                document,
                out telegramMessageId,
                out text
            );
        }
        catch (JsonException)
        {
            return false;
        }
    }

    private static bool TryValidateOutboxState(
        Guid outboxId,
        Guid outboxUserId,
        Guid outboxMessageId,
        string? outboxPlainText,
        string? outboxStatus,
        int outboxAttempts,
        Guid? outboxLeaseToken,
        DateTimeOffset? outboxLeaseUntil,
        long? outboxSentTelegramMessageId,
        DateTimeOffset outboxCreatedAt,
        DateTimeOffset outboxUpdatedAt,
        long outboxConcurrencyVersion,
        Guid expectedUserId,
        Guid expectedMessageId,
        [NotNullWhen(true)] out TelegramReplyDeliveryState? state
    )
    {
        state = null;

        if (
            outboxId == Guid.Empty
            || expectedUserId == Guid.Empty
            || expectedMessageId == Guid.Empty
            || outboxUserId != expectedUserId
            || outboxMessageId != expectedMessageId
            || !TelegramPlainTextSendRequest.IsValidPlainText(outboxPlainText)
            || outboxAttempts < 0
            || outboxConcurrencyVersion < 1L
            || outboxCreatedAt.Offset != TimeSpan.Zero
            || outboxUpdatedAt.Offset != TimeSpan.Zero
            || !TelegramReplySourceValidation.TryParseOutboxStatus(
                outboxStatus,
                out var parsedStatus
            )
        )
        {
            return false;
        }

        var normalizedCreatedAt = TelegramInboxLockedRow.TruncateToPostgresMicroseconds(
            outboxCreatedAt
        );
        var normalizedUpdatedAt = TelegramInboxLockedRow.TruncateToPostgresMicroseconds(
            outboxUpdatedAt
        );
        if (normalizedUpdatedAt < normalizedCreatedAt)
        {
            return false;
        }

        DateTimeOffset? normalizedLeaseUntil = null;
        switch (parsedStatus)
        {
            case TelegramReplyDeliveryStatus.Pending:
                if (
                    outboxLeaseToken.HasValue
                    || outboxLeaseUntil.HasValue
                    || outboxSentTelegramMessageId.HasValue
                )
                {
                    return false;
                }

                break;

            case TelegramReplyDeliveryStatus.Claimed:
                if (
                    outboxAttempts < 1
                    || !outboxLeaseToken.HasValue
                    || outboxLeaseToken.Value == Guid.Empty
                    || !outboxLeaseUntil.HasValue
                    || outboxLeaseUntil.Value.Offset != TimeSpan.Zero
                    || outboxSentTelegramMessageId.HasValue
                )
                {
                    return false;
                }

                normalizedLeaseUntil = TelegramInboxLockedRow.TruncateToPostgresMicroseconds(
                    outboxLeaseUntil.Value
                );
                if (normalizedLeaseUntil.Value <= normalizedUpdatedAt)
                {
                    return false;
                }

                break;

            case TelegramReplyDeliveryStatus.Sent:
                if (
                    outboxAttempts < 1
                    || outboxLeaseToken.HasValue
                    || outboxLeaseUntil.HasValue
                    || !outboxSentTelegramMessageId.HasValue
                    || outboxSentTelegramMessageId.Value <= 0L
                )
                {
                    return false;
                }

                break;

            case TelegramReplyDeliveryStatus.Suppressed:
                if (
                    outboxAttempts < 1
                    || outboxLeaseToken.HasValue
                    || outboxLeaseUntil.HasValue
                    || outboxSentTelegramMessageId.HasValue
                )
                {
                    return false;
                }

                break;

            default:
                return false;
        }

        state = new TelegramReplyDeliveryState(
            outboxMessageId,
            parsedStatus,
            outboxConcurrencyVersion,
            outboxAttempts,
            normalizedCreatedAt,
            normalizedUpdatedAt,
            outboxLeaseToken,
            normalizedLeaseUntil,
            outboxSentTelegramMessageId
        );
        return true;
    }
}
