namespace BrewBotApp.Infrastructure.Repositories;

internal sealed record TelegramInboxReceiveReceipt(Guid InboxId, bool Inserted);
