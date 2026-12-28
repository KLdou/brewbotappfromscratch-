using BrewBotApp.Application.BrewSessions;
using BrewBotApp.Application.BrewSessions.Commands;
using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Application.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using BrewBotApp.Infrastructure.Persistence.Models.Inventory;
using Microsoft.EntityFrameworkCore;

namespace BrewBotApp.Infrastructure.Repositories;

public sealed partial class BrewSessionUsageWriteRepository
{
    private sealed record AssociateAllocationBalance(
        Guid AllocId,
        Guid TransactionId,
        Guid InventoryItemId,
        decimal RemainingAmount
    );

    private const int stockEffectValidationBatchSize = 200;

    private sealed record ValidatedAllocationBalances(
        decimal NetStockEffect,
        Guid? LastStockEffectTxId,
        IReadOnlyList<AssociateAllocationBalance> ActiveAssociates,
        IReadOnlyList<UsageLedgerAllocationRow> StockEffectAllocations
    );

    private sealed record AssociateReversalPlan(
        Guid ReversesAllocationId,
        Guid TransactionId,
        Guid InventoryItemId,
        decimal Amount
    );

    private sealed record CorrectionDeltaPlan(
        decimal StockReturnAmount,
        decimal StockIncreaseAmount,
        IReadOnlyList<AssociateReversalPlan> AssociateReversals,
        IReadOnlyList<KeyValuePair<Guid, decimal>> PackageDeltas
    );

    private static (
        ValidatedAllocationBalances? Balances,
        CommandError? Error
    ) ValidateAndComputeAllocationBalances(
        BrewIngredientUsageRow usage,
        bool isTracked,
        decimal currentRevisionAmount,
        IReadOnlyList<UsageLedgerAllocationRow> allocations
    )
    {
        var seenIds = new HashSet<Guid>(allocations.Count);
        var seenStockEffectTxIds = new HashSet<Guid>();
        var stockEffectAllocations = new List<UsageLedgerAllocationRow>();
        var associatesById = new Dictionary<Guid, UsageLedgerAllocationRow>();
        var orderedAssociates = new List<UsageLedgerAllocationRow>();
        var reversals = new List<UsageLedgerAllocationRow>();

        decimal netStockEffect = 0m;
        Guid? lastStockEffectTxId = null;

        try
        {
            foreach (var alloc in allocations)
            {
                if (
                    alloc is null
                    || alloc.Id == Guid.Empty
                    || alloc.UserId != usage.UserId
                    || alloc.UsageId != usage.Id
                    || alloc.TransactionId == Guid.Empty
                    || !seenIds.Add(alloc.Id)
                )
                {
                    return (
                        null,
                        new CommandError(CommandFailureKind.InvalidData, "UsageLedgerAllocation")
                    );
                }

                if (string.Equals(alloc.Kind, "StockEffect", StringComparison.Ordinal))
                {
                    if (
                        !usage.InventoryItemId.HasValue
                        || alloc.InventoryItemId != usage.InventoryItemId.Value
                        || alloc.OperationId == Guid.Empty
                        || alloc.ReversesId.HasValue
                        || alloc.ConsumedDelta == 0m
                        || !seenStockEffectTxIds.Add(alloc.TransactionId)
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

                    stockEffectAllocations.Add(alloc);
                    netStockEffect = checked(netStockEffect + alloc.ConsumedDelta);
                    lastStockEffectTxId = alloc.TransactionId;
                }
                else if (string.Equals(alloc.Kind, "Associate", StringComparison.Ordinal))
                {
                    if (
                        !usage.InventoryItemId.HasValue
                        || alloc.InventoryItemId != usage.InventoryItemId.Value
                        || alloc.ReversesId.HasValue
                        || alloc.ConsumedDelta <= 0m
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

                    associatesById[alloc.Id] = alloc;
                    orderedAssociates.Add(alloc);
                }
                else if (string.Equals(alloc.Kind, "ReverseAssociation", StringComparison.Ordinal))
                {
                    if (
                        !alloc.ReversesId.HasValue
                        || alloc.ReversesId.Value == Guid.Empty
                        || alloc.ConsumedDelta >= 0m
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

                    reversals.Add(alloc);
                }
                else
                {
                    return (
                        null,
                        new CommandError(CommandFailureKind.InvalidData, "UsageLedgerAllocation")
                    );
                }
            }

            if (netStockEffect < 0m)
            {
                return (
                    null,
                    new CommandError(CommandFailureKind.InvalidData, "UsageLedgerAllocation")
                );
            }

            var reversedById = new Dictionary<Guid, decimal>(reversals.Count);
            foreach (var rev in reversals)
            {
                var targetId = rev.ReversesId!.Value;
                if (!associatesById.TryGetValue(targetId, out var target))
                {
                    return (
                        null,
                        new CommandError(CommandFailureKind.InvalidData, "UsageLedgerAllocation")
                    );
                }

                if (
                    rev.InventoryItemId != target.InventoryItemId
                    || rev.TransactionId != target.TransactionId
                )
                {
                    return (
                        null,
                        new CommandError(CommandFailureKind.InvalidData, "UsageLedgerAllocation")
                    );
                }

                var mag = checked(-rev.ConsumedDelta);
                reversedById[targetId] = checked(reversedById.GetValueOrDefault(targetId) + mag);
            }

            var activeAssociates = new List<AssociateAllocationBalance>(orderedAssociates.Count);
            decimal netAssociate = 0m;
            foreach (var assoc in orderedAssociates)
            {
                var reversed = reversedById.GetValueOrDefault(assoc.Id);
                if (reversed > assoc.ConsumedDelta)
                {
                    return (
                        null,
                        new CommandError(CommandFailureKind.InvalidData, "UsageLedgerAllocation")
                    );
                }

                var remaining = checked(assoc.ConsumedDelta - reversed);
                if (remaining > 0m)
                {
                    activeAssociates.Add(
                        new AssociateAllocationBalance(
                            assoc.Id,
                            assoc.TransactionId,
                            assoc.InventoryItemId,
                            remaining
                        )
                    );
                    netAssociate = checked(netAssociate + remaining);
                }
            }

            if (isTracked)
            {
                var totalTrackedNet = checked(netStockEffect + netAssociate);
                if (totalTrackedNet != currentRevisionAmount)
                {
                    return (
                        null,
                        new CommandError(CommandFailureKind.InvalidData, "UsageLedgerAllocation")
                    );
                }
            }
            else if (netStockEffect != 0m || activeAssociates.Count != 0)
            {
                return (
                    null,
                    new CommandError(CommandFailureKind.InvalidData, "UsageLedgerAllocation")
                );
            }

            return (
                new ValidatedAllocationBalances(
                    netStockEffect,
                    lastStockEffectTxId,
                    activeAssociates,
                    stockEffectAllocations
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

    private async Task<CommandError?> ValidateStockEffectTransactionsAsync(
        Guid ownerId,
        IReadOnlyList<UsageLedgerAllocationRow> stockEffectAllocations,
        CancellationToken cancellationToken
    )
    {
        if (stockEffectAllocations.Count == 0)
        {
            return null;
        }

        for (
            var offset = 0;
            offset < stockEffectAllocations.Count;
            offset += stockEffectValidationBatchSize
        )
        {
            var count = Math.Min(
                stockEffectValidationBatchSize,
                stockEffectAllocations.Count - offset
            );
            var batch = new List<UsageLedgerAllocationRow>(count);
            var batchTxIds = new List<Guid>(count);
            var batchAllocIds = new List<Guid>(count);
            var batchTxIdSet = new HashSet<Guid>(count);

            for (var i = 0; i < count; i++)
            {
                var alloc = stockEffectAllocations[offset + i];
                if (
                    alloc.Id == Guid.Empty
                    || alloc.UserId != ownerId
                    || alloc.TransactionId == Guid.Empty
                    || alloc.OperationId == Guid.Empty
                    || alloc.ConsumedDelta == 0m
                    || !batchTxIdSet.Add(alloc.TransactionId)
                )
                {
                    return new CommandError(
                        CommandFailureKind.InvalidData,
                        "UsageLedgerAllocation"
                    );
                }

                batch.Add(alloc);
                batchTxIds.Add(alloc.TransactionId);
                batchAllocIds.Add(alloc.Id);
            }

            var transactions = await this
                .unitOfWork.GetTable<InventoryTransactionRow>()
                .AsNoTracking()
                .Where(t => t.UserId == ownerId && batchTxIds.Contains(t.Id))
                .Select(t => new
                {
                    t.Id,
                    t.UserId,
                    t.InventoryItemId,
                    t.OperationId,
                    t.Kind,
                    t.AmountDelta,
                })
                .ToListAsync(cancellationToken);

            if (transactions.Count != batchTxIds.Count)
            {
                return new CommandError(CommandFailureKind.InvalidData, "UsageLedgerAllocation");
            }

            var txById = new Dictionary<
                Guid,
                (
                    Guid UserId,
                    Guid InventoryItemId,
                    Guid OperationId,
                    string Kind,
                    decimal AmountDelta
                )
            >(transactions.Count);
            foreach (var tx in transactions)
            {
                if (
                    tx is null
                    || !txById.TryAdd(
                        tx.Id,
                        (tx.UserId, tx.InventoryItemId, tx.OperationId, tx.Kind, tx.AmountDelta)
                    )
                )
                {
                    return new CommandError(
                        CommandFailureKind.InvalidData,
                        "UsageLedgerAllocation"
                    );
                }
            }

            foreach (var alloc in batch)
            {
                if (!txById.TryGetValue(alloc.TransactionId, out var tx))
                {
                    return new CommandError(
                        CommandFailureKind.InvalidData,
                        "UsageLedgerAllocation"
                    );
                }

                if (
                    tx.UserId != ownerId
                    || tx.InventoryItemId != alloc.InventoryItemId
                    || tx.OperationId == Guid.Empty
                    || tx.OperationId != alloc.OperationId
                    || tx.AmountDelta == 0m
                )
                {
                    return new CommandError(
                        CommandFailureKind.InvalidData,
                        "UsageLedgerAllocation"
                    );
                }

                decimal expectedConsumedDelta;
                try
                {
                    expectedConsumedDelta = checked(-tx.AmountDelta);
                }
                catch (OverflowException)
                {
                    return new CommandError(
                        CommandFailureKind.InvalidData,
                        "UsageLedgerAllocation"
                    );
                }

                if (expectedConsumedDelta != alloc.ConsumedDelta)
                {
                    return new CommandError(
                        CommandFailureKind.InvalidData,
                        "UsageLedgerAllocation"
                    );
                }

                var validKind =
                    (
                        string.Equals(tx.Kind, "BrewUsage", StringComparison.Ordinal)
                        && tx.AmountDelta < 0m
                    ) || string.Equals(tx.Kind, "Correction", StringComparison.Ordinal);

                if (!validKind)
                {
                    return new CommandError(
                        CommandFailureKind.InvalidData,
                        "UsageLedgerAllocation"
                    );
                }
            }

            var hasOtherAllocation = await this
                .unitOfWork.GetTable<UsageLedgerAllocationRow>()
                .AsNoTracking()
                .Where(a =>
                    a.UserId == ownerId
                    && batchTxIds.Contains(a.TransactionId)
                    && !batchAllocIds.Contains(a.Id)
                )
                .AnyAsync(cancellationToken);

            if (hasOtherAllocation)
            {
                return new CommandError(CommandFailureKind.InvalidData, "UsageLedgerAllocation");
            }
        }

        return null;
    }

    private static (CorrectionDeltaPlan? Plan, CommandError? Error) ComputeCorrectionDeltaPlan(
        bool voidUsage,
        bool isTracked,
        InventoryItemRow? oldPackage,
        InventoryItemRow? replacementPackage,
        decimal currentAmount,
        decimal targetAmount,
        ValidatedAllocationBalances balances
    )
    {
        if (voidUsage)
        {
            var reversals = balances
                .ActiveAssociates.Select(a => new AssociateReversalPlan(
                    a.AllocId,
                    a.TransactionId,
                    a.InventoryItemId,
                    a.RemainingAmount
                ))
                .ToArray();
            var deltas =
                isTracked && oldPackage is not null
                    ? new[]
                    {
                        new KeyValuePair<Guid, decimal>(oldPackage.Id, balances.NetStockEffect),
                    }
                    : [];
            return (new CorrectionDeltaPlan(balances.NetStockEffect, 0m, reversals, deltas), null);
        }

        if (replacementPackage is not null)
        {
            var reversals = balances
                .ActiveAssociates.Select(a => new AssociateReversalPlan(
                    a.AllocId,
                    a.TransactionId,
                    a.InventoryItemId,
                    a.RemainingAmount
                ))
                .ToArray();
            IReadOnlyList<KeyValuePair<Guid, decimal>> deltas =
                isTracked && oldPackage is not null
                    ?
                    [
                        new KeyValuePair<Guid, decimal>(oldPackage.Id, balances.NetStockEffect),
                        new KeyValuePair<Guid, decimal>(replacementPackage.Id, -targetAmount),
                    ]
                    : [new KeyValuePair<Guid, decimal>(replacementPackage.Id, -targetAmount)];
            return (new CorrectionDeltaPlan(balances.NetStockEffect, 0m, reversals, deltas), null);
        }

        // AssumedAvailable has no stock or association balance to unwind.
        if (!isTracked)
        {
            return (new CorrectionDeltaPlan(0m, 0m, [], []), null);
        }

        var deltaAmount = targetAmount - currentAmount;
        if (deltaAmount > 0m)
        {
            IReadOnlyList<KeyValuePair<Guid, decimal>> deltas =
                isTracked && oldPackage is not null
                    ? [new KeyValuePair<Guid, decimal>(oldPackage.Id, -deltaAmount)]
                    : [];
            return (new CorrectionDeltaPlan(0m, deltaAmount, [], deltas), null);
        }

        if (deltaAmount < 0m)
        {
            var returnRemaining = -deltaAmount;
            var stockReturn = Math.Min(balances.NetStockEffect, returnRemaining);
            returnRemaining -= stockReturn;

            var reversals = new List<AssociateReversalPlan>();
            foreach (var assoc in balances.ActiveAssociates)
            {
                if (returnRemaining <= 0m)
                {
                    break;
                }

                var revAmount = Math.Min(assoc.RemainingAmount, returnRemaining);
                reversals.Add(
                    new AssociateReversalPlan(
                        assoc.AllocId,
                        assoc.TransactionId,
                        assoc.InventoryItemId,
                        revAmount
                    )
                );
                returnRemaining -= revAmount;
            }

            if (returnRemaining != 0m)
            {
                return (
                    null,
                    new CommandError(CommandFailureKind.InvalidData, "UsageLedgerAllocation")
                );
            }

            IReadOnlyList<KeyValuePair<Guid, decimal>> deltas =
                isTracked && oldPackage is not null
                    ? [new KeyValuePair<Guid, decimal>(oldPackage.Id, stockReturn)]
                    : [];
            return (new CorrectionDeltaPlan(stockReturn, 0m, reversals, deltas), null);
        }

        IReadOnlyList<KeyValuePair<Guid, decimal>> zeroDeltas =
            isTracked && oldPackage is not null
                ? [new KeyValuePair<Guid, decimal>(oldPackage.Id, 0m)]
                : [];
        return (new CorrectionDeltaPlan(0m, 0m, [], zeroDeltas), null);
    }

    private async Task<bool> VerifyUsageNotStaleAsync(
        Guid ownerId,
        BrewIngredientUsageRow usage,
        CancellationToken cancellationToken
    )
    {
        var entry = this.dbContext.Entry(usage);
        if (entry.State == EntityState.Detached)
        {
            return true;
        }

        if (entry.State != EntityState.Unchanged)
        {
            return false;
        }

        var fresh = await this
            .unitOfWork.GetTable<BrewIngredientUsageRow>()
            .AsNoTracking()
            .Where(u => u.UserId == ownerId && u.Id == usage.Id)
            .Select(u => new
            {
                u.BrewSessionId,
                u.BrewPlanId,
                u.PlanRevisionId,
                u.PlanIngredientId,
                u.InventoryItemId,
                u.StockMode,
                u.CurrentRevisionId,
                u.ConcurrencyVersion,
            })
            .SingleOrDefaultAsync(cancellationToken);

        return fresh is not null
            && fresh.BrewSessionId == usage.BrewSessionId
            && fresh.BrewPlanId == usage.BrewPlanId
            && fresh.PlanRevisionId == usage.PlanRevisionId
            && fresh.PlanIngredientId == usage.PlanIngredientId
            && fresh.InventoryItemId == usage.InventoryItemId
            && string.Equals(fresh.StockMode, usage.StockMode, StringComparison.Ordinal)
            && fresh.CurrentRevisionId == usage.CurrentRevisionId
            && fresh.ConcurrencyVersion == usage.ConcurrencyVersion
            && fresh.ConcurrencyVersion < long.MaxValue;
    }

    private static string BuildCorrectionIntentHash(
        BrewBotApp.Application.BrewSessions.Models.Commands.PreparedCorrectBrewIngredientUsage command,
        string correctionKind,
        BrewIngredientUsageRow usage,
        BrewUsageRevisionRow currentRev,
        Guid? oldEffectivePlanIngredientId,
        bool oldRecoveredFromLegacyEvent,
        InventoryItemRow? oldPackage,
        InventoryItemRow? replacementPackage,
        Guid? newEffectivePlanIngredientId,
        decimal newAmount,
        bool isVoid,
        CorrectionDeltaPlan deltaPlan,
        Guid? stockCorrectionOfTxId
    )
    {
        var orderedDeltas = deltaPlan.PackageDeltas.OrderBy(p => p.Key).ToArray();
        var orderedReversals = deltaPlan
            .AssociateReversals.Select(r => new BrewUsageCorrectionAssociateReversalBinding(
                r.ReversesAllocationId,
                r.TransactionId,
                r.InventoryItemId,
                r.Amount
            ))
            .ToArray();

        var binding = new BrewUsageCorrectionPreviewBinding(
            CorrectionKind: correctionKind,
            OldUsageId: usage.Id,
            OldCurrentRevisionId: currentRev.Id,
            OldRevisionNumber: currentRev.RevisionNumber,
            OldUsageConcurrencyVersion: usage.ConcurrencyVersion,
            OldPersistedPlanIngredientId: usage.PlanIngredientId,
            OldEffectivePlanIngredientId: oldEffectivePlanIngredientId,
            OldRecoveredFromLegacyEvent: oldRecoveredFromLegacyEvent,
            OldInventoryItemId: usage.InventoryItemId,
            OldPackageConcurrencyVersion: oldPackage?.ConcurrencyVersion,
            OldAmount: currentRev.Amount,
            Unit: currentRev.Unit,
            NewEffectivePlanIngredientId: newEffectivePlanIngredientId,
            NewInventoryItemId: isVoid ? null : (replacementPackage?.Id ?? usage.InventoryItemId),
            NewPackageConcurrencyVersion: isVoid
                ? null
                : (replacementPackage?.ConcurrencyVersion ?? oldPackage?.ConcurrencyVersion),
            NewAmount: newAmount,
            IsVoid: isVoid,
            StockReturnAmount: deltaPlan.StockReturnAmount,
            StockIncreaseAmount: deltaPlan.StockIncreaseAmount,
            StockCorrectionOfTransactionId: stockCorrectionOfTxId,
            OrderedPackageDeltas: orderedDeltas,
            OrderedAssociateReversals: orderedReversals
        );

        return BrewSessionUsageCorrectionRequestHash.ComputeImpactPreviewIntentHash(
            command,
            binding
        );
    }

    private async Task<CommandError?> CommitWithConfirmationExpiryGuardAsync(
        IUnitOfWorkTransaction transaction,
        DateTimeOffset? confirmationExpiresAtUtc,
        CancellationToken cancellationToken
    )
    {
        if (confirmationExpiresAtUtc is DateTimeOffset expiresAt)
        {
            var commitNow = BrewSessionBoilStepValidation.NormalizeUtcToMicroseconds(
                this.timeProvider.GetUtcNow()
            );
            if (commitNow >= expiresAt)
            {
                await transaction.DisposeAsync();
                return new CommandError(CommandFailureKind.Conflict, "ConfirmedPreviewHash");
            }

            if (
                !await transaction.TryCommitBeforeAsync(
                    expiresAt,
                    this.timeProvider,
                    cancellationToken
                )
            )
            {
                return new CommandError(CommandFailureKind.Conflict, "ConfirmedPreviewHash");
            }

            return null;
        }

        await transaction.CommitAsync(cancellationToken);
        return null;
    }
}
