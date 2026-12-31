using System.Diagnostics.CodeAnalysis;
using BrewBotApp.Infrastructure.Repositories;

namespace BrewBotApp.Infrastructure.Telegram;

/// <summary>
/// Shared validation checks for bound private Telegram text messages.
/// </summary>
internal static class TelegramBoundTextValidation
{
    public static bool IsUsableBoundMessage(
        [NotNullWhen(true)] TelegramInboxBoundMessage? bound,
        TelegramInboxBindReceipt? receipt
    ) =>
        receipt is not null
        && receipt.Fence is not null
        && receipt.Fence.InboxId != Guid.Empty
        && receipt.VerifiedOwnerUserId != Guid.Empty
        && bound is not null
        && bound.TelegramMessageId > 0L
        && bound.Message is not null
        && bound.Message.CorrelationId == receipt.Fence.InboxId
        && bound.Message.VerifiedOwnerUserId == receipt.VerifiedOwnerUserId
        && bound.Message.SenderTelegramUserId > 0L
        && bound.Message.PrivateChatId == bound.Message.SenderTelegramUserId
        && !string.IsNullOrWhiteSpace(bound.Message.Text);

    public static bool IsUsableOrdinaryBoundMessage(
        [NotNullWhen(true)] TelegramInboxBoundMessage? bound,
        TelegramInboxBindReceipt? receipt,
        string botKey
    ) =>
        TelegramInboxBoundVerification.IsValidReceipt(receipt)
        && TelegramBoundTextValidation.IsUsableBoundMessage(bound, receipt)
        && (
            bound.Message.VerifiedBotKey is null
            || string.Equals(bound.Message.VerifiedBotKey, botKey, StringComparison.Ordinal)
        )
        && !bound.Message.Text!.Contains('\0', StringComparison.Ordinal)
        && !bound.Message.Text.TrimStart().StartsWith('/');

    public static bool MatchesOriginalBoundMessage(
        TelegramInboxBoundMessage initial,
        [NotNullWhen(true)] TelegramInboxBoundMessage? rechecked
    ) =>
        rechecked is not null
        && rechecked.Message is not null
        && rechecked.UpdateId == initial.UpdateId
        && rechecked.TelegramMessageId == initial.TelegramMessageId
        && rechecked.Message.CorrelationId == initial.Message.CorrelationId
        && rechecked.Message.SenderTelegramUserId == initial.Message.SenderTelegramUserId
        && rechecked.Message.PrivateChatId == initial.Message.PrivateChatId
        && rechecked.Message.VerifiedOwnerUserId == initial.Message.VerifiedOwnerUserId
        && string.Equals(rechecked.Message.Text, initial.Message.Text, StringComparison.Ordinal);

    public static bool MatchesOriginalOrdinaryBoundMessage(
        TelegramInboxBoundMessage initial,
        [NotNullWhen(true)] TelegramInboxBoundMessage? rechecked,
        TelegramInboxBindReceipt receipt,
        string botKey
    ) =>
        TelegramBoundTextValidation.IsUsableOrdinaryBoundMessage(rechecked, receipt, botKey)
        && TelegramBoundTextValidation.MatchesOriginalBoundMessage(initial, rechecked)
        && string.Equals(
            rechecked.Message.VerifiedBotKey,
            initial.Message.VerifiedBotKey,
            StringComparison.Ordinal
        );
}
