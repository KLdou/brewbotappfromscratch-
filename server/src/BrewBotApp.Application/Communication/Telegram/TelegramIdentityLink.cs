namespace BrewBotApp.Application.Communication.Telegram;

/// <summary>
/// Resolved internal user and Telegram identity pair for an authorized Telegram sender.
/// </summary>
public sealed record TelegramIdentityLink(Guid UserId, Guid IdentityId);
