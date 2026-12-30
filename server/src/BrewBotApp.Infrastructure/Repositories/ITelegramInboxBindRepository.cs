namespace BrewBotApp.Infrastructure.Repositories;

internal interface ITelegramInboxBindRepository
{
    Task<TelegramInboxBindReceipt?> TryBindAsync(
        string botKey,
        TelegramInboxLeaseFence fence,
        CancellationToken cancellationToken = default
    );
}
