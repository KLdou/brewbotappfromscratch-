namespace BrewBotApp.Application.Communication.Telegram;

/// <summary>
/// Trusted claimed private Telegram text message delivered after transport verification,
/// deduplication, claim, and initial inbox owner binding.
/// </summary>
public sealed record TelegramSlashMessage(
    Guid CorrelationId,
    long SenderTelegramUserId,
    long PrivateChatId,
    Guid VerifiedOwnerUserId,
    string? Text
)
{
    /// <summary>
    /// Trusted bot key supplied by the bound-message reader lookup; never inferred from a target.
    /// </summary>
    public string? VerifiedBotKey { get; init; }
}
