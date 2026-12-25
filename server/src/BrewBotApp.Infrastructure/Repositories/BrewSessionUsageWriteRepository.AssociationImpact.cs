using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using BrewBotApp.Infrastructure.Persistence.Models.Inventory;
using Microsoft.EntityFrameworkCore;

namespace BrewBotApp.Infrastructure.Repositories;

public sealed partial class BrewSessionUsageWriteRepository
{
    private sealed record SourceTransactionAllocationCapacity(
        decimal TotalOutgoing,
        decimal AlreadyAllocated,
        decimal RemainingAllocatable
    );

    private async Task<(
        SourceTransactionAllocationCapacity? Capacity,
        CommandError? Error
    )> LoadAndValidateSourceTransactionAllocationAsync(
        Guid ownerId,
        InventoryTransactionRow txRow,
        bool isEachUnit,
        CancellationToken cancellationToken
    )
    {
        decimal totalOutgoing;
        try
        {
            totalOutgoing = checked(-txRow.AmountDelta);
        }
        catch (OverflowException)
        {
            return (
                null,
                new CommandError(CommandFailureKind.InvalidData, "InventoryTransactionId")
            );
        }

        if (totalOutgoing <= 0m)
        {
            return (null, new CommandError(CommandFailureKind.Conflict, "InventoryTransactionId"));
        }

        if (isEachUnit && decimal.Truncate(totalOutgoing) != totalOutgoing)
        {
            return (
                null,
                new CommandError(CommandFailureKind.InvalidData, "InventoryTransactionId")
            );
        }

        var rows = await this
            .unitOfWork.GetTable<UsageLedgerAllocationRow>()
            .AsNoTracking()
            .Where(a => a.UserId == ownerId && a.TransactionId == txRow.Id)
            .Select(a => new
            {
                a.Id,
                a.UserId,
                a.UsageId,
                a.InventoryItemId,
                a.TransactionId,
                a.Kind,
                a.ConsumedDelta,
                a.ReversesId,
            })
            .ToListAsync(cancellationToken);

        var seenIds = new HashSet<Guid>(rows.Count);
        var associatesById =
            new Dictionary<Guid, (Guid UsageId, Guid InventoryItemId, decimal Amount)>();
        var orderedAssociateIds = new List<Guid>();
        var reversals =
            new List<(Guid UsageId, Guid InventoryItemId, decimal Delta, Guid ReversesId)>();
        var hasValidStockEffect = false;

        try
        {
            foreach (var row in rows)
            {
                if (
                    row is null
                    || row.Id == Guid.Empty
                    || row.UserId != ownerId
                    || row.UsageId == Guid.Empty
                    || row.TransactionId != txRow.Id
                    || row.InventoryItemId != txRow.InventoryItemId
                    || (isEachUnit && decimal.Truncate(row.ConsumedDelta) != row.ConsumedDelta)
                    || !seenIds.Add(row.Id)
                )
                {
                    return (
                        null,
                        new CommandError(CommandFailureKind.InvalidData, "UsageLedgerAllocation")
                    );
                }

                if (string.Equals(row.Kind, "StockEffect", StringComparison.Ordinal))
                {
                    if (row.ReversesId.HasValue || row.ConsumedDelta <= 0m)
                    {
                        return (
                            null,
                            new CommandError(
                                CommandFailureKind.InvalidData,
                                "UsageLedgerAllocation"
                            )
                        );
                    }

                    hasValidStockEffect = true;
                }
                else if (string.Equals(row.Kind, "Associate", StringComparison.Ordinal))
                {
                    if (
                        row.ReversesId.HasValue
                        || row.ConsumedDelta <= 0m
                        || row.ConsumedDelta > totalOutgoing
                    )
                    {
                        return (
                            null,
                            new CommandError(
                                CommandFailureKind.InvalidData,
                                "UsageLedgerAllocation"
                            )
                        );
                    }

                    associatesById[row.Id] = (row.UsageId, row.InventoryItemId, row.ConsumedDelta);
                    orderedAssociateIds.Add(row.Id);
                }
                else if (string.Equals(row.Kind, "ReverseAssociation", StringComparison.Ordinal))
                {
                    if (
                        !row.ReversesId.HasValue
                        || row.ReversesId.Value == Guid.Empty
                        || row.ConsumedDelta >= 0m
                    )
                    {
                        return (
                            null,
                            new CommandError(
                                CommandFailureKind.InvalidData,
                                "UsageLedgerAllocation"
                            )
                        );
                    }

                    reversals.Add(
                        (row.UsageId, row.InventoryItemId, row.ConsumedDelta, row.ReversesId.Value)
                    );
                }
                else
                {
                    return (
                        null,
                        new CommandError(CommandFailureKind.InvalidData, "UsageLedgerAllocation")
                    );
                }
            }

            var reversedById = new Dictionary<Guid, decimal>(reversals.Count);
            foreach (var rev in reversals)
            {
                if (!associatesById.TryGetValue(rev.ReversesId, out var target))
                {
                    return (
                        null,
                        new CommandError(CommandFailureKind.InvalidData, "UsageLedgerAllocation")
                    );
                }

                if (rev.UsageId != target.UsageId || rev.InventoryItemId != target.InventoryItemId)
                {
                    return (
                        null,
                        new CommandError(CommandFailureKind.InvalidData, "UsageLedgerAllocation")
                    );
                }

                var mag = checked(-rev.Delta);
                reversedById[rev.ReversesId] = checked(
                    reversedById.GetValueOrDefault(rev.ReversesId) + mag
                );
            }

            decimal netAllocated = 0m;
            foreach (var id in orderedAssociateIds)
            {
                var assoc = associatesById[id];
                var reversed = reversedById.GetValueOrDefault(id);
                if (reversed > assoc.Amount)
                {
                    return (
                        null,
                        new CommandError(CommandFailureKind.InvalidData, "UsageLedgerAllocation")
                    );
                }

                var remaining = checked(assoc.Amount - reversed);
                netAllocated = checked(netAllocated + remaining);
            }

            if (netAllocated < 0m || netAllocated > totalOutgoing)
            {
                return (
                    null,
                    new CommandError(CommandFailureKind.InvalidData, "UsageLedgerAllocation")
                );
            }

            if (isEachUnit && netAllocated != decimal.Truncate(netAllocated))
            {
                return (
                    null,
                    new CommandError(CommandFailureKind.InvalidData, "UsageLedgerAllocation")
                );
            }

            if (hasValidStockEffect)
            {
                return (
                    null,
                    new CommandError(CommandFailureKind.Conflict, "InventoryTransactionId")
                );
            }

            var remainingAllocatable = checked(totalOutgoing - netAllocated);
            return (
                new SourceTransactionAllocationCapacity(
                    totalOutgoing,
                    netAllocated,
                    remainingAllocatable
                ),
                null
            );
        }
        catch (OverflowException)
        {
            return (
                null,
                new CommandError(CommandFailureKind.InvalidData, "UsageLedgerAllocation")
            );
        }
    }
}
