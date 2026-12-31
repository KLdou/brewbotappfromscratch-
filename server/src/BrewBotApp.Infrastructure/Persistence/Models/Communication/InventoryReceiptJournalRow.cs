using System.Text.Json;
using BrewBotApp.Infrastructure.Persistence.Models.Identity;

namespace BrewBotApp.Infrastructure.Persistence.Models.Communication;

public sealed class InventoryReceiptJournalRow
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public string BotKey { get; set; } = null!;
    public string ChatKey { get; set; } = null!;
    public string? ThreadKey { get; set; }
    public long PrimaryUpdateId { get; set; }
    public long TelegramMessageId { get; set; }
    public Guid CorrelationId { get; set; }
    public JsonDocument ArgumentsJson { get; set; } = null!;
    public string IdempotencyKey { get; set; } = null!;
    public string ExecutionState { get; set; } = null!;
    public string DeliveryState { get; set; } = null!;
    public DateTimeOffset? LeaseUntil { get; set; }
    public JsonDocument? ReceiptResultJson { get; set; }
    public JsonDocument? CommandErrorJson { get; set; }
    public string? DeliveryFailureCode { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public long ConcurrencyVersion { get; set; }
    public AppUserRow AppUser { get; set; } = null!;
    public ICollection<InventoryReceiptJournalUpdateRow> InventoryReceiptJournalUpdateItems { get; set; } =
        new List<InventoryReceiptJournalUpdateRow>();
    public ICollection<TelegramReplyOutboxRow> TelegramReplyOutboxItems { get; set; } =
        new List<TelegramReplyOutboxRow>();
}
