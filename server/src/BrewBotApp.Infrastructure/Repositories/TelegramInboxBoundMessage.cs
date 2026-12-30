using BrewBotApp.Application.Communication.Telegram;

namespace BrewBotApp.Infrastructure.Repositories;

/// <summary>
/// Verified private text projection loaded from a live bound inbox row without exposing raw JSON.
/// </summary>
internal sealed record TelegramInboxBoundMessage(
    TelegramSlashMessage Message,
    long TelegramMessageId
);
