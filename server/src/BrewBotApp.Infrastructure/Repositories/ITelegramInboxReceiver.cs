namespace BrewBotApp.Infrastructure.Repositories;

internal interface ITelegramInboxReceiver
{
    Task<TelegramInboxReceiveReceipt> ReceiveAsync(
        TelegramInboxReceiveRequest request,
        CancellationToken cancellationToken = default
    );
}
