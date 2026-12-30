namespace BrewBotApp.Infrastructure.Repositories;

internal enum TelegramConversationAppendDisposition
{
    Inserted = 1,
    SameInbox = 2,
    DuplicateUpdate = 3,
}
