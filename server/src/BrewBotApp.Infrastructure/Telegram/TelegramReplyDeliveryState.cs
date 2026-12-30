namespace BrewBotApp.Infrastructure.Telegram;

/// <summary>
/// Immutable state snapshot of a durable Telegram reply outbox delivery entry.
/// </summary>
internal sealed record TelegramReplyDeliveryState(
    Guid MessageId,
    TelegramReplyDeliveryStatus Status,
    long Version,
    int Attempts,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    Guid? LeaseToken,
    DateTimeOffset? LeaseUntil,
    long? SentTelegramMessageId
)
{
    public override string ToString()
    {
        var tokenDisplay = this.LeaseToken.HasValue ? "[redacted]" : "null";
        var leaseUntilDisplay = this.LeaseUntil.HasValue ? $"{this.LeaseUntil.Value:O}" : "null";
        var sentIdDisplay = this.SentTelegramMessageId.HasValue
            ? this.SentTelegramMessageId.Value.ToString(
                System.Globalization.CultureInfo.InvariantCulture
            )
            : "null";

        return $"{nameof(TelegramReplyDeliveryState)} {{ "
            + $"{nameof(this.MessageId)} = {this.MessageId}, "
            + $"{nameof(this.Status)} = {this.Status}, "
            + $"{nameof(this.Version)} = {this.Version}, "
            + $"{nameof(this.Attempts)} = {this.Attempts}, "
            + $"{nameof(this.CreatedAt)} = {this.CreatedAt:O}, "
            + $"{nameof(this.UpdatedAt)} = {this.UpdatedAt:O}, "
            + $"HasLeaseToken = {this.LeaseToken.HasValue}, "
            + $"{nameof(this.LeaseToken)} = {tokenDisplay}, "
            + $"{nameof(this.LeaseUntil)} = {leaseUntilDisplay}, "
            + $"{nameof(this.SentTelegramMessageId)} = {sentIdDisplay} }}";
    }
}
