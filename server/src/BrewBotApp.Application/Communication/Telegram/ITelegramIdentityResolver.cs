namespace BrewBotApp.Application.Communication.Telegram;

/// <summary>
/// Read-only internal transport port that resolves a trusted Telegram numeric sender ID
/// to an existing active and currently allowed internal user identity.
/// </summary>
public interface ITelegramIdentityResolver
{
    Task<TelegramIdentityLink?> ResolveAsync(
        long telegramUserId,
        CancellationToken cancellationToken = default
    );
}
