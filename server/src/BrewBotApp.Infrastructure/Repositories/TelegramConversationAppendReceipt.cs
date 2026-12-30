namespace BrewBotApp.Infrastructure.Repositories;

/// <summary>
/// Result returned after atomically storing or replaying a verified private Telegram User/Text message.
/// Carries no execution or delivery authorization.
/// </summary>
internal sealed record TelegramConversationAppendReceipt(
    Guid MessageId,
    Guid ConversationId,
    TelegramConversationAppendDisposition Disposition
);
