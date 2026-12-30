namespace BrewBotApp.Infrastructure.Repositories;

internal sealed record TelegramInboxReceiveRequest(
    string BotKey,
    long UpdateId,
    long TelegramUserId,
    long ChatId,
    long TelegramMessageId,
    string Text
);
