using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Inventory;
using Microsoft.EntityFrameworkCore;

namespace BrewBotApp.TestSupport.Postgres.Reads;

/// <summary>
/// Untracked scalar projections used by inventory history fixture preflight.
/// </summary>
public static class InventoryHistoryFixtureQueries
{
    public static IQueryable<InventoryTransactionRow> Transactions(BrewBotDbContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return context
            .Set<InventoryTransactionRow>()
            .AsNoTracking()
            .Select(row => new InventoryTransactionRow
            {
                Id = row.Id,
                UserId = row.UserId,
                InventoryItemId = row.InventoryItemId,
                OperationId = row.OperationId,
                LineNumber = row.LineNumber,
                Kind = row.Kind,
                AmountDelta = row.AmountDelta,
                CorrectionOfId = row.CorrectionOfId,
                OccurredAt = row.OccurredAt,
                Reason = row.Reason,
                CreatedAt = row.CreatedAt,
            });
    }
}
