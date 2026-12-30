namespace BrewBotApp.Infrastructure.Repositories;

/// <summary>
/// Compact immutable projection of a <c>brew.conversation_message</c> row matched by either
/// unique index (<c>inbox_id</c> or User incoming Telegram tuple).
/// </summary>
internal sealed record TelegramConversationMatchCandidate(
    Guid MessageId,
    Guid ConversationId,
    Guid IdentityId,
    Guid UserId,
    Guid? InboxId,
    string Role,
    string Kind,
    string? BotKey,
    long? ChatId,
    long? TelegramMessageId,
    string Text
)
{
    public override string ToString()
    {
        return $"{nameof(TelegramConversationMatchCandidate)} {{ "
            + $"{nameof(this.MessageId)} = {this.MessageId}, "
            + $"{nameof(this.ConversationId)} = {this.ConversationId}, "
            + $"{nameof(this.IdentityId)} = {this.IdentityId}, "
            + $"{nameof(this.UserId)} = {this.UserId}, "
            + $"{nameof(this.InboxId)} = {this.InboxId}, "
            + $"{nameof(this.Role)} = {this.Role}, "
            + $"{nameof(this.Kind)} = {this.Kind}, "
            + $"HasBotKey = {this.BotKey is not null}, "
            + $"{nameof(this.ChatId)} = {this.ChatId}, "
            + $"{nameof(this.TelegramMessageId)} = {this.TelegramMessageId}, "
            + "Text = [redacted] }";
    }
}
