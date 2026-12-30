namespace BrewBotApp.Infrastructure.Telegram;

/// <summary>
/// Immutable lease fence issued when claiming a Telegram reply delivery attempt.
/// </summary>
internal sealed record TelegramReplyDeliveryLeaseFence(
    Guid MessageId,
    long Version,
    Guid LeaseToken,
    DateTimeOffset LeaseUntil
)
{
    public override string ToString()
    {
        return $"{nameof(TelegramReplyDeliveryLeaseFence)} {{ "
            + $"{nameof(this.MessageId)} = {this.MessageId}, "
            + $"{nameof(this.Version)} = {this.Version}, "
            + $"HasLeaseToken = {this.LeaseToken != Guid.Empty}, "
            + $"{nameof(this.LeaseToken)} = [redacted], "
            + $"{nameof(this.LeaseUntil)} = {this.LeaseUntil:O} }}";
    }
}
