namespace BrewBotApp.Infrastructure.Repositories;

/// <summary>
/// Pure classification outcome for an incoming Telegram message conflict lookup.
/// </summary>
internal enum TelegramConversationMatchOutcome
{
    NoMatch = 0,
    SameInbox = 1,
    DuplicateUpdate = 2,
    Conflict = 3,
}
