using BrewBotApp.Application.Communication.Telegram;

namespace BrewBotApp.Infrastructure.Repositories;

/// <summary>
/// Verified private text projection loaded from a live bound inbox row without exposing raw JSON.
/// </summary>
internal sealed record TelegramInboxBoundMessage(
    TelegramSlashMessage Message,
    long TelegramMessageId
)
{
    /// <summary>
    /// Persisted Telegram update identifier from the locked inbox row; zero when omitted by older callers.
    /// </summary>
    public long UpdateId { get; init; }
}
