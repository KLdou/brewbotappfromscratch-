namespace BrewBotApp.Infrastructure.Repositories;

internal interface ITelegramInboxClaimRepository
{
    Task<TelegramInboxLeaseFence?> TryClaimAsync(
        string botKey,
        Guid inboxId,
        TimeSpan leaseDuration,
        CancellationToken cancellationToken = default
    );
}
