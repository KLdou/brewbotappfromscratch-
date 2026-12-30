namespace BrewBotApp.Infrastructure.Repositories;

internal interface ITelegramInboxBoundReader
{
    Task<TelegramInboxBoundMessage?> TryReadAsync(
        string botKey,
        TelegramInboxBindReceipt receipt,
        CancellationToken cancellationToken = default
    );
}
