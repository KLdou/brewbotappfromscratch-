using BrewBotApp.Infrastructure.Persistence.Models.Inventory;

namespace BrewBotApp.TestSupport.Fixtures.Reads;

/// <summary>
/// Deterministically encodes inventory movement fixture rows in physical schema column order.
/// </summary>
public static class InventoryHistoryFixtureEncoder
{
    public static string EncodeTransaction(InventoryTransactionRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        return DeterministicRowEncoder.EncodeRow(
            row.Id,
            row.UserId,
            row.InventoryItemId,
            row.OperationId,
            row.LineNumber,
            row.Kind,
            row.AmountDelta,
            row.CorrectionOfId,
            row.OccurredAt,
            row.Reason,
            row.CreatedAt
        );
    }
}
