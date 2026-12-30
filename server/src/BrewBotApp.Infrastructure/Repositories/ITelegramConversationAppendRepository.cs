namespace BrewBotApp.Infrastructure.Repositories;

internal interface ITelegramConversationAppendRepository
{
    Task<TelegramConversationAppendReceipt?> TryAppendAsync(
        string botKey,
        TelegramInboxBindReceipt receipt,
        Guid conversationId,
        CancellationToken cancellationToken = default
    );

    Task<TelegramConversationAppendReceipt?> TryAppendPrivateAsync(
        string botKey,
        TelegramInboxBindReceipt receipt,
        CancellationToken cancellationToken = default
    );
}
