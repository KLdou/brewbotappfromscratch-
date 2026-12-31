namespace BrewBotApp.Infrastructure.Persistence.Models.Communication;

public sealed class InventoryReceiptJournalUpdateRow
{
    public string BotKey { get; set; } = null!;
    public long UpdateId { get; set; }
    public Guid JournalId { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public InventoryReceiptJournalRow InventoryReceiptJournal { get; set; } = null!;
}
