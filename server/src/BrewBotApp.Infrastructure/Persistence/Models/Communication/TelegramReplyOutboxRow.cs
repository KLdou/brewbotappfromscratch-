using BrewBotApp.Infrastructure.Persistence.Models.Identity;

namespace BrewBotApp.Infrastructure.Persistence.Models.Communication;

public sealed class TelegramReplyOutboxRow
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public Guid MessageId { get; set; }
    public string PlainText { get; set; } = null!;
    public string Status { get; set; } = null!;
    public int Attempts { get; set; }
    public Guid? LeaseToken { get; set; }
    public DateTimeOffset? LeaseUntil { get; set; }
    public long? SentTelegramMessageId { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public long ConcurrencyVersion { get; set; }
    public Guid? ReceiptJournalId { get; set; }
    public AppUserRow AppUser { get; set; } = null!;
    public ConversationMessageRow ConversationMessage { get; set; } = null!;
    public InventoryReceiptJournalRow? InventoryReceiptJournal { get; set; }
}
