namespace BrewBotApp.Infrastructure.Repositories;

internal sealed record TelegramConversationPrivateCandidate(
    Guid ConversationId,
    bool HasOtherUserHistory
);

internal enum TelegramConversationPrivateSelectionOutcome
{
    CreateNew = 1,
    ReuseExisting = 2,
    Reject = 3,
}

/// <summary>
/// Pure internal selector classifying up to two active private-conversation candidates
/// for one verified owner/identity and Telegram (BotKey, ChatId) channel.
/// </summary>
internal static class TelegramConversationPrivateSelection
{
    internal static TelegramConversationPrivateSelectionOutcome Classify(
        IReadOnlyList<TelegramConversationPrivateCandidate?>? candidates,
        out Guid? conversationId
    )
    {
        conversationId = null;
        if (candidates is null)
        {
            return TelegramConversationPrivateSelectionOutcome.Reject;
        }

        if (candidates.Count == 0)
        {
            return TelegramConversationPrivateSelectionOutcome.CreateNew;
        }

        if (candidates.Count != 1)
        {
            return TelegramConversationPrivateSelectionOutcome.Reject;
        }

        var candidate = candidates[0];
        if (
            candidate is null
            || candidate.ConversationId == Guid.Empty
            || candidate.HasOtherUserHistory
        )
        {
            return TelegramConversationPrivateSelectionOutcome.Reject;
        }

        conversationId = candidate.ConversationId;
        return TelegramConversationPrivateSelectionOutcome.ReuseExisting;
    }
}
