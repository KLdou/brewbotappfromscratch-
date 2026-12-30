using System.Diagnostics.CodeAnalysis;

namespace BrewBotApp.Infrastructure.Repositories;

/// <summary>
/// Pure internal classifier comparing a verified bound Telegram message against candidate rows
/// retrieved after an <c>ON CONFLICT</c> insert loss or recovery lookup.
/// Does not infer authorization; live lease and identity must be resolved independently.
/// A <see cref="TelegramConversationMatchOutcome.NoMatch"/> after an insert conflict cannot
/// authorize a second insert.
/// </summary>
internal static class TelegramConversationMatchClassifier
{
    private const string expectedRole = "User";
    private const string expectedKind = "Text";

    internal static TelegramConversationMatchOutcome Classify(
        string? botKey,
        TelegramInboxBindReceipt? receipt,
        TelegramInboxBoundMessage? boundMessage,
        IReadOnlyList<TelegramConversationMatchCandidate?>? candidates
    )
    {
        if (
            !TelegramConversationMatchClassifier.HasValidInputs(
                botKey,
                receipt,
                boundMessage,
                candidates
            )
        )
        {
            return TelegramConversationMatchOutcome.Conflict;
        }

        if (candidates.Count == 0)
        {
            return TelegramConversationMatchOutcome.NoMatch;
        }

        if (candidates.Count != 1)
        {
            return TelegramConversationMatchOutcome.Conflict;
        }

        var candidate = candidates[0];
        if (candidate is null)
        {
            return TelegramConversationMatchOutcome.Conflict;
        }

        var message = boundMessage.Message;
        if (
            candidate.MessageId == Guid.Empty
            || candidate.ConversationId == Guid.Empty
            || candidate.IdentityId == Guid.Empty
            || candidate.UserId == Guid.Empty
            || !candidate.InboxId.HasValue
            || candidate.InboxId.Value == Guid.Empty
            || candidate.UserId != receipt.VerifiedOwnerUserId
            || candidate.IdentityId != receipt.IdentityId
            || !string.Equals(
                candidate.Role,
                TelegramConversationMatchClassifier.expectedRole,
                StringComparison.Ordinal
            )
            || !string.Equals(
                candidate.Kind,
                TelegramConversationMatchClassifier.expectedKind,
                StringComparison.Ordinal
            )
            || !string.Equals(candidate.BotKey, botKey, StringComparison.Ordinal)
            || !candidate.ChatId.HasValue
            || candidate.ChatId.Value != message.PrivateChatId
            || !candidate.TelegramMessageId.HasValue
            || candidate.TelegramMessageId.Value != boundMessage.TelegramMessageId
            || !string.Equals(candidate.Text, message.Text, StringComparison.Ordinal)
        )
        {
            return TelegramConversationMatchOutcome.Conflict;
        }

        return candidate.InboxId.Value == receipt.Fence.InboxId
            ? TelegramConversationMatchOutcome.SameInbox
            : TelegramConversationMatchOutcome.DuplicateUpdate;
    }

    private static bool HasValidInputs(
        [NotNullWhen(true)] string? botKey,
        [NotNullWhen(true)] TelegramInboxBindReceipt? receipt,
        [NotNullWhen(true)] TelegramInboxBoundMessage? boundMessage,
        [NotNullWhen(true)] IReadOnlyList<TelegramConversationMatchCandidate?>? candidates
    )
    {
        if (
            !TelegramConversationMatchClassifier.IsValidBotKey(botKey)
            || receipt is null
            || receipt.Fence is null
            || receipt.Fence.InboxId == Guid.Empty
            || receipt.Fence.LeaseToken == Guid.Empty
            || receipt.Fence.ConcurrencyVersion < 1L
            || receipt.Fence.LeaseUntil.Offset != TimeSpan.Zero
            || receipt.VerifiedOwnerUserId == Guid.Empty
            || receipt.IdentityId == Guid.Empty
            || boundMessage is null
            || boundMessage.Message is null
            || boundMessage.TelegramMessageId <= 0L
            || candidates is null
        )
        {
            return false;
        }

        var message = boundMessage.Message;
        return message.CorrelationId == receipt.Fence.InboxId
            && message.VerifiedOwnerUserId == receipt.VerifiedOwnerUserId
            && message.SenderTelegramUserId > 0L
            && message.PrivateChatId > 0L
            && message.PrivateChatId == message.SenderTelegramUserId
            && (
                message.VerifiedBotKey is null
                || string.Equals(message.VerifiedBotKey, botKey, StringComparison.Ordinal)
            )
            && TelegramConversationMatchClassifier.IsValidText(message.Text);
    }

    private static bool IsValidBotKey([NotNullWhen(true)] string? botKey) =>
        !string.IsNullOrWhiteSpace(botKey)
        && string.Equals(botKey, botKey.Trim(), StringComparison.Ordinal)
        && !botKey.Contains('\0', StringComparison.Ordinal);

    private static bool IsValidText([NotNullWhen(true)] string? text) =>
        !string.IsNullOrWhiteSpace(text) && !text.Contains('\0', StringComparison.Ordinal);
}
