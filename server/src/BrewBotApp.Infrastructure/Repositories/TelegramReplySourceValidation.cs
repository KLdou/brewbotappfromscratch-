using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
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
    private const string expectedRole = "User";
    private const string expectedKind = "Text";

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
        var matchesImmutableFields =
            messageRow.MessageId == appendReceipt.MessageId
            && messageRow.ConversationId == appendReceipt.ConversationId
            && messageRow.UserId == verified.VerifiedOwnerUserId
            && string.Equals(
                messageRow.Role,
                TelegramReplySourceValidation.expectedRole,
                StringComparison.Ordinal
            )
            && string.Equals(
                messageRow.Kind,
                TelegramReplySourceValidation.expectedKind,
                StringComparison.Ordinal
            )
            && string.Equals(messageRow.BotKey, botKey, StringComparison.Ordinal)
            && messageRow.ChatId.HasValue
            && messageRow.ChatId.Value == message.PrivateChatId
            && messageRow.TelegramMessageId.HasValue
            && messageRow.TelegramMessageId.Value == verified.BoundMessage.TelegramMessageId
            && string.Equals(messageRow.Text, message.Text, StringComparison.Ordinal);

        if (!matchesImmutableFields)
        {
            return false;
        }

        return expectSameInbox
            ? messageRow.InboxId.Value == message.CorrelationId
            : messageRow.InboxId.Value != message.CorrelationId;
    }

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

        var originalInboxValid =
            snapshot.OriginalInboxId == expectedOriginalInboxId
            && string.Equals(snapshot.OriginalBotKey, botKey, StringComparison.Ordinal)
            && snapshot.OriginalTelegramUserId.HasValue
            && snapshot.OriginalTelegramUserId.Value == verified.SenderUserId
            && snapshot.OriginalVerifiedUserId.HasValue
            && snapshot.OriginalVerifiedUserId.Value == verified.VerifiedOwnerUserId
            && snapshot.OriginalChatId.HasValue
            && snapshot.OriginalChatId.Value == currentMessage.PrivateChatId
            && string.Equals(
                snapshot.OriginalStatus,
                TelegramInboxLeaseTransitions.ProcessedStatus,
                StringComparison.Ordinal
            )
            && !snapshot.OriginalLeaseOwner.HasValue
            && !snapshot.OriginalLeaseUntil.HasValue
            && snapshot.OriginalAttempts >= 1
            && snapshot.OriginalErrorCode is null
            && snapshot.OriginalConcurrencyVersion >= 1L;

        if (!originalInboxValid)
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

        return TelegramReplySourceValidation.IsValidDurableOutboxRow(
            snapshot,
            verified.VerifiedOwnerUserId,
            expectedMessageId
        );
    }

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

    private static bool IsValidDurableOutboxRow(
        TelegramReplyOriginalOutcomeRow snapshot,
        Guid expectedUserId,
        Guid expectedMessageId
    )
    {
        if (
            snapshot.OutboxId == Guid.Empty
            || snapshot.OutboxUserId != expectedUserId
            || snapshot.OutboxMessageId != expectedMessageId
            || !TelegramPlainTextSendRequest.IsValidPlainText(snapshot.OutboxPlainText)
            || snapshot.OutboxAttempts < 0
            || snapshot.OutboxConcurrencyVersion < 1L
            || snapshot.OutboxCreatedAt.Offset != TimeSpan.Zero
            || snapshot.OutboxUpdatedAt.Offset != TimeSpan.Zero
        )
        {
            return false;
        }

        var normalizedCreatedAt = TelegramInboxLockedRow.TruncateToPostgresMicroseconds(
            snapshot.OutboxCreatedAt
        );
        var normalizedUpdatedAt = TelegramInboxLockedRow.TruncateToPostgresMicroseconds(
            snapshot.OutboxUpdatedAt
        );
        if (normalizedUpdatedAt < normalizedCreatedAt)
        {
            return false;
        }

        if (
            string.Equals(
                snapshot.OutboxStatus,
                nameof(TelegramReplyDeliveryStatus.Pending),
                StringComparison.Ordinal
            )
        )
        {
            return !snapshot.OutboxLeaseToken.HasValue
                && !snapshot.OutboxLeaseUntil.HasValue
                && !snapshot.OutboxSentTelegramMessageId.HasValue;
        }

        if (
            string.Equals(
                snapshot.OutboxStatus,
                nameof(TelegramReplyDeliveryStatus.Claimed),
                StringComparison.Ordinal
            )
        )
        {
            if (
                snapshot.OutboxAttempts < 1
                || !snapshot.OutboxLeaseToken.HasValue
                || snapshot.OutboxLeaseToken.Value == Guid.Empty
                || !snapshot.OutboxLeaseUntil.HasValue
                || snapshot.OutboxLeaseUntil.Value.Offset != TimeSpan.Zero
                || snapshot.OutboxSentTelegramMessageId.HasValue
            )
            {
                return false;
            }

            var normalizedLeaseUntil = TelegramInboxLockedRow.TruncateToPostgresMicroseconds(
                snapshot.OutboxLeaseUntil.Value
            );
            return normalizedLeaseUntil > normalizedUpdatedAt;
        }

        if (
            string.Equals(
                snapshot.OutboxStatus,
                nameof(TelegramReplyDeliveryStatus.Sent),
                StringComparison.Ordinal
            )
        )
        {
            return snapshot.OutboxAttempts >= 1
                && !snapshot.OutboxLeaseToken.HasValue
                && !snapshot.OutboxLeaseUntil.HasValue
                && snapshot.OutboxSentTelegramMessageId.HasValue
                && snapshot.OutboxSentTelegramMessageId.Value > 0L;
        }

        if (
            string.Equals(
                snapshot.OutboxStatus,
                nameof(TelegramReplyDeliveryStatus.Suppressed),
                StringComparison.Ordinal
            )
        )
        {
            return snapshot.OutboxAttempts >= 1
                && !snapshot.OutboxLeaseToken.HasValue
                && !snapshot.OutboxLeaseUntil.HasValue
                && !snapshot.OutboxSentTelegramMessageId.HasValue;
        }

        return false;
    }
}
