using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using BrewBotApp.Infrastructure.Persistence.Models.Inventory;
using Microsoft.EntityFrameworkCore;

namespace BrewBotApp.Infrastructure.Repositories;

public sealed partial class BrewSessionUsageWriteRepository
{
    private const string fulfillmentEventReason = "SessionUsageFulfillment";

    internal sealed record EffectiveTrackedUsageFact(
        Guid UsageId,
        Guid CurrentRevisionId,
        int RevisionNumber,
        Guid? PlanIngredientId,
        Guid InventoryItemId,
        decimal Amount,
        string Unit,
        bool RecoveredFromLegacyEvent
    );

    internal sealed record EffectiveTrackedUsageLoadResult(
        IReadOnlyList<EffectiveTrackedUsageFact> Facts,
        IReadOnlyList<string> LegacyNotes
    );

    internal async Task<
        CommandResult<EffectiveTrackedUsageLoadResult>
    > LoadEffectiveOwnTrackedUsagesAsync(
        Guid ownerId,
        Guid brewSessionId,
        Guid brewPlanId,
        Guid planRevisionId,
        string unit,
        CancellationToken cancellationToken = default
    )
    {
        if (
            ownerId == Guid.Empty
            || brewSessionId == Guid.Empty
            || brewPlanId == Guid.Empty
            || planRevisionId == Guid.Empty
            || string.IsNullOrWhiteSpace(unit)
        )
        {
            return CommandResult<EffectiveTrackedUsageLoadResult>.Failure(
                new CommandError(CommandFailureKind.InvalidData, "ProjectionHistory")
            );
        }

        var usages = await this
            .unitOfWork.GetTable<BrewIngredientUsageRow>()
            .AsNoTracking()
            .Where(u =>
                u.UserId == ownerId
                && u.BrewSessionId == brewSessionId
                && u.BrewPlanId == brewPlanId
                && u.PlanRevisionId == planRevisionId
                && u.StockMode == stockModeTracked
            )
            .Select(u => new
            {
                u.Id,
                u.CurrentRevisionId,
                u.PlanIngredientId,
                u.InventoryItemId,
            })
            .ToListAsync(cancellationToken);

        if (usages.Count == 0)
        {
            return CommandResult<EffectiveTrackedUsageLoadResult>.Success(
                new EffectiveTrackedUsageLoadResult([], [])
            );
        }

        foreach (var u in usages)
        {
            if (!u.CurrentRevisionId.HasValue || !u.InventoryItemId.HasValue)
            {
                return CommandResult<EffectiveTrackedUsageLoadResult>.Failure(
                    new CommandError(CommandFailureKind.InvalidData, "CurrentRevisionId")
                );
            }
        }

        var currentRevIds = usages.Select(u => u.CurrentRevisionId!.Value).Distinct().ToArray();
        var currentRevs = await this
            .unitOfWork.GetTable<BrewUsageRevisionRow>()
            .AsNoTracking()
            .Where(r =>
                r.UserId == ownerId
                && r.BrewSessionId == brewSessionId
                && currentRevIds.Contains(r.Id)
            )
            .Select(r => new
            {
                r.Id,
                r.UsageId,
                r.RevisionNumber,
                r.Amount,
                r.Unit,
                r.IsVoid,
                r.OperationId,
            })
            .ToDictionaryAsync(r => r.Id, cancellationToken);

        var activeRows =
            new List<(
                Guid UsageId,
                Guid CurrentRevisionId,
                int RevisionNumber,
                Guid? PlanIngredientId,
                Guid InventoryItemId,
                decimal Amount,
                string Unit,
                Guid OperationId
            )>();

        foreach (var u in usages)
        {
            if (
                !currentRevs.TryGetValue(u.CurrentRevisionId!.Value, out var rev)
                || rev.UsageId != u.Id
            )
            {
                return CommandResult<EffectiveTrackedUsageLoadResult>.Failure(
                    new CommandError(CommandFailureKind.InvalidData, "CurrentRevisionId")
                );
            }

            if (rev.IsVoid || !string.Equals(rev.Unit, unit, StringComparison.Ordinal))
            {
                continue;
            }

            activeRows.Add(
                (
                    u.Id,
                    rev.Id,
                    rev.RevisionNumber,
                    u.PlanIngredientId,
                    u.InventoryItemId!.Value,
                    rev.Amount,
                    rev.Unit,
                    rev.OperationId
                )
            );
        }

        if (activeRows.Count == 0)
        {
            return CommandResult<EffectiveTrackedUsageLoadResult>.Success(
                new EffectiveTrackedUsageLoadResult([], [])
            );
        }

        // Legacy recovery ONLY for unambiguous positive own fulfillment events tied to rev1.OperationId
        var nullLineUsageIds = activeRows
            .Where(r => !r.PlanIngredientId.HasValue)
            .Select(r => r.UsageId)
            .Distinct()
            .ToArray();

        var legacyNotes = new List<string>();
        var recoveredByUsageId = new Dictionary<Guid, Guid>();

        if (nullLineUsageIds.Length > 0)
        {
            var rev1Rows = await this
                .unitOfWork.GetTable<BrewUsageRevisionRow>()
                .AsNoTracking()
                .Where(r =>
                    r.UserId == ownerId
                    && r.BrewSessionId == brewSessionId
                    && nullLineUsageIds.Contains(r.UsageId)
                    && r.RevisionNumber == 1
                )
                .Select(r => new
                {
                    r.UsageId,
                    r.OperationId,
                    r.Amount,
                    r.Unit,
                })
                .ToListAsync(cancellationToken);

            var rev1ByUsageId =
                new Dictionary<Guid, (Guid OperationId, decimal Amount, string Unit)>();
            foreach (var r in rev1Rows)
            {
                if (!rev1ByUsageId.TryAdd(r.UsageId, (r.OperationId, r.Amount, r.Unit)))
                {
                    return CommandResult<EffectiveTrackedUsageLoadResult>.Failure(
                        new CommandError(CommandFailureKind.InvalidData, "UsageId")
                    );
                }
            }

            foreach (var usageId in nullLineUsageIds)
            {
                if (!rev1ByUsageId.ContainsKey(usageId))
                {
                    return CommandResult<EffectiveTrackedUsageLoadResult>.Failure(
                        new CommandError(CommandFailureKind.InvalidData, "UsageId")
                    );
                }
            }

            var rev1OpIds = rev1ByUsageId.Values.Select(v => v.OperationId).Distinct().ToArray();

            var opUsageCounts = await this
                .unitOfWork.GetTable<BrewUsageRevisionRow>()
                .AsNoTracking()
                .Where(r =>
                    r.UserId == ownerId
                    && r.BrewSessionId == brewSessionId
                    && r.RevisionNumber == 1
                    && rev1OpIds.Contains(r.OperationId)
                )
                .GroupBy(r => r.OperationId)
                .Select(g => new { OperationId = g.Key, UsageCount = g.Count() })
                .ToDictionaryAsync(x => x.OperationId, x => x.UsageCount, cancellationToken);

            var events = await this
                .unitOfWork.GetTable<ReservationEventRow>()
                .AsNoTracking()
                .Where(e =>
                    e.UserId == ownerId
                    && rev1OpIds.Contains(e.OperationId)
                    && e.Reason == fulfillmentEventReason
                    && e.FulfilledDelta > 0m
                )
                .Join(
                    this.unitOfWork.GetTable<InventoryReservationRow>()
                        .AsNoTracking()
                        .Where(r =>
                            r.UserId == ownerId
                            && r.BrewPlanId == brewPlanId
                            && r.PlanRevisionId == planRevisionId
                            && r.RequiredUnit == unit
                        ),
                    e => new { e.UserId, Id = e.ReservationId },
                    r => new { r.UserId, r.Id },
                    (e, r) =>
                        new
                        {
                            e.Id,
                            e.OperationId,
                            e.ReservationId,
                            e.FulfilledDelta,
                            e.ReservedDelta,
                            r.PlanIngredientId,
                        }
                )
                .ToListAsync(cancellationToken);

            var eventsByOp = events
                .GroupBy(x => x.OperationId)
                .ToDictionary(g => g.Key, g => g.ToList());

            foreach (
                var row in activeRows
                    .Where(r => !r.PlanIngredientId.HasValue)
                    .OrderBy(r => r.UsageId)
            )
            {
                var rev1 = rev1ByUsageId[row.UsageId];
                if (
                    !eventsByOp.TryGetValue(rev1.OperationId, out var matches)
                    || matches.Count == 0
                )
                {
                    continue;
                }

                if (matches.Count > 1)
                {
                    return CommandResult<EffectiveTrackedUsageLoadResult>.Failure(
                        new CommandError(CommandFailureKind.InvalidData, "PlanIngredientId")
                    );
                }

                var ev = matches[0];
                if (
                    !string.Equals(rev1.Unit, unit, StringComparison.Ordinal)
                    || rev1.Amount <= 0m
                    || ev.FulfilledDelta <= 0m
                    || ev.FulfilledDelta > rev1.Amount
                    || ev.ReservedDelta > 0m
                    || ev.ReservedDelta < -ev.FulfilledDelta
                )
                {
                    return CommandResult<EffectiveTrackedUsageLoadResult>.Failure(
                        new CommandError(CommandFailureKind.InvalidData, "PlanIngredientId")
                    );
                }

                if (row.RevisionNumber > 1)
                {
                    // Avoid resurrecting associations that may have been explicitly cleared by a later revision.
                    legacyNotes.Add(
                        $"Usage {row.UsageId} has rev1 fulfillment evidence but RevisionNumber={row.RevisionNumber}; not resurrected."
                    );
                    continue;
                }

                if (opUsageCounts.GetValueOrDefault(rev1.OperationId) != 1)
                {
                    return CommandResult<EffectiveTrackedUsageLoadResult>.Failure(
                        new CommandError(CommandFailureKind.InvalidData, "PlanIngredientId")
                    );
                }

                recoveredByUsageId[row.UsageId] = ev.PlanIngredientId;
                legacyNotes.Add(
                    $"Usage {row.UsageId} recovered plan line {ev.PlanIngredientId} from unambiguous rev1 fulfillment event."
                );
            }
        }

        var facts = activeRows
            .OrderBy(r => r.UsageId)
            .Select(r =>
            {
                var hasRecovered = recoveredByUsageId.TryGetValue(r.UsageId, out var recoveredId);
                return new EffectiveTrackedUsageFact(
                    r.UsageId,
                    r.CurrentRevisionId,
                    r.RevisionNumber,
                    hasRecovered ? recoveredId : r.PlanIngredientId,
                    r.InventoryItemId,
                    r.Amount,
                    r.Unit,
                    hasRecovered
                );
            })
            .ToArray();

        return CommandResult<EffectiveTrackedUsageLoadResult>.Success(
            new EffectiveTrackedUsageLoadResult(facts, legacyNotes)
        );
    }
}
