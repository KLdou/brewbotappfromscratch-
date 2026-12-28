using BrewBotApp.Application.BrewSessions;
using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Infrastructure.Persistence.Models.Identity;
using BrewBotApp.Infrastructure.Persistence.Models.Inventory;
using Microsoft.EntityFrameworkCore;

namespace BrewBotApp.Infrastructure.Repositories;

public sealed partial class BrewSessionUsageWriteRepository
{
    private static readonly HashSet<string> allowedReservationStatuses = new(StringComparer.Ordinal)
    {
        "Active",
        "Fulfilled",
        "Released",
        "Cancelled",
    };

    internal sealed record BrewUsageProjectionApplyResult(
        int UpdatedReservationCount,
        int AddedEventCount,
        int AddedPlanImpactCount,
        IReadOnlyDictionary<Guid, long> NextReservationConcurrencyVersions
    );

    private sealed record StagedReservationPlan(
        Guid ReservationId,
        BrewUsageProjectionReservationEvidence Snapshot,
        IReadOnlyList<BrewSessionUsageProjection.ReservationChange> Changes,
        decimal FinalFulfilledAmount,
        decimal FinalReservedAmount,
        string FinalStatus,
        decimal TotalPoolReduction,
        decimal FinalDeficit
    );

    private sealed record FreshReservationSnapshot(
        Guid Id,
        Guid UserId,
        Guid BrewPlanId,
        Guid PlanRevisionId,
        Guid PlanIngredientId,
        Guid? CanonicalIngredientId,
        Guid? InventoryItemId,
        string RequiredUnit,
        decimal RequiredAmount,
        decimal FulfilledAmount,
        decimal ReservedAmount,
        string Status,
        long ConcurrencyVersion
    );

    internal async Task<
        CommandResult<BrewUsageProjectionApplyResult>
    > ApplyProjectedReservationEffectsAsync(
        Guid ownerId,
        Guid operationId,
        BrewUsageProjectionEvidence evidence,
        DateTimeOffset nowUtc,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentNullException.ThrowIfNull(evidence);

        if (ownerId == Guid.Empty)
        {
            return CommandResult<BrewUsageProjectionApplyResult>.Failure(
                new CommandError(CommandFailureKind.InvalidData, "OwnerId")
            );
        }

        if (operationId == Guid.Empty)
        {
            return CommandResult<BrewUsageProjectionApplyResult>.Failure(
                new CommandError(CommandFailureKind.InvalidData, "OperationId")
            );
        }

        if (nowUtc.Offset != TimeSpan.Zero)
        {
            return CommandResult<BrewUsageProjectionApplyResult>.Failure(
                new CommandError(CommandFailureKind.InvalidData, "Timestamp")
            );
        }

        var (plans, validationError) = BuildAndValidateStagedPlans(evidence);
        if (validationError is not null)
        {
            return CommandResult<BrewUsageProjectionApplyResult>.Failure(validationError);
        }

        if (plans.Count == 0)
        {
            return CommandResult<BrewUsageProjectionApplyResult>.Success(
                new BrewUsageProjectionApplyResult(
                    UpdatedReservationCount: 0,
                    AddedEventCount: 0,
                    AddedPlanImpactCount: 0,
                    NextReservationConcurrencyVersions: new Dictionary<Guid, long>()
                )
            );
        }

        var planById = plans.ToDictionary(p => p.ReservationId);
        var touchedIds = plans.Select(p => p.ReservationId).ToArray();

        // Check ChangeTracker entries for touched reservations only; never detach unrelated entries
        // and never overwrite unexpected dirty or stale tracked state.
        var (trackedById, trackedError) = InspectTrackedReservations(ownerId, planById);
        if (trackedError is not null)
        {
            return CommandResult<BrewUsageProjectionApplyResult>.Failure(trackedError);
        }

        var (rowsToMutate, loadError) = await this.LoadAndVerifyReservationsAsync(
            ownerId,
            touchedIds,
            planById,
            trackedById,
            cancellationToken
        );
        if (loadError is not null)
        {
            return CommandResult<BrewUsageProjectionApplyResult>.Failure(loadError);
        }

        // All batch validations succeeded; stage mutations, events, and grouped plan impacts atomically.
        var nextVersions = new Dictionary<Guid, long>(plans.Count);
        var addedEvents = 0;
        var addedImpacts = 0;

        foreach (var plan in plans)
        {
            var row = rowsToMutate[plan.ReservationId];
            var nextVersion = checked(row.ConcurrencyVersion + 1L);

            row.FulfilledAmount = plan.FinalFulfilledAmount;
            row.ReservedAmount = plan.FinalReservedAmount;
            row.Status = plan.FinalStatus;
            row.UpdatedAt = nowUtc;

            var entry = this.dbContext.Entry(row);
            if (entry.State != EntityState.Detached)
            {
                entry.Property(nameof(InventoryReservationRow.FulfilledAmount)).IsModified = true;
                entry.Property(nameof(InventoryReservationRow.ReservedAmount)).IsModified = true;
                entry.Property(nameof(InventoryReservationRow.Status)).IsModified = true;
                entry.Property(nameof(InventoryReservationRow.UpdatedAt)).IsModified = true;
            }
            else
            {
                row.ConcurrencyVersion = nextVersion;
            }

            nextVersions[row.Id] = nextVersion;

            foreach (var change in plan.Changes)
            {
                this.unitOfWork.Add(
                    new ReservationEventRow
                    {
                        Id = Guid.NewGuid(),
                        UserId = ownerId,
                        ReservationId = row.Id,
                        OperationId = operationId,
                        ReservedDelta = change.ReservedDelta,
                        FulfilledDelta = change.FulfilledDelta,
                        Reason = change.Reason,
                        CreatedAt = nowUtc,
                    }
                );
                addedEvents++;
            }

            if (plan.TotalPoolReduction > 0m)
            {
                this.unitOfWork.Add(
                    new OperationPlanImpactRow
                    {
                        Id = Guid.NewGuid(),
                        UserId = ownerId,
                        OperationId = operationId,
                        ReservationId = row.Id,
                        ReservedReduction = plan.TotalPoolReduction,
                        ResultingDeficit = plan.FinalDeficit,
                        CreatedAt = nowUtc,
                    }
                );
                addedImpacts++;
            }
        }

        return CommandResult<BrewUsageProjectionApplyResult>.Success(
            new BrewUsageProjectionApplyResult(
                UpdatedReservationCount: plans.Count,
                AddedEventCount: addedEvents,
                AddedPlanImpactCount: addedImpacts,
                NextReservationConcurrencyVersions: nextVersions
            )
        );
    }

    private (
        Dictionary<Guid, InventoryReservationRow> TrackedById,
        CommandError? Error
    ) InspectTrackedReservations(Guid ownerId, Dictionary<Guid, StagedReservationPlan> planById)
    {
        var trackedById = new Dictionary<Guid, InventoryReservationRow>();

        foreach (var entry in this.dbContext.ChangeTracker.Entries<InventoryReservationRow>())
        {
            var id = entry.Entity.Id;
            if (!planById.TryGetValue(id, out var plan))
            {
                continue;
            }

            if (entry.State != EntityState.Unchanged || trackedById.ContainsKey(id))
            {
                return (
                    trackedById,
                    new CommandError(CommandFailureKind.Conflict, "InventoryReservation")
                );
            }

            var snap = plan.Snapshot;
            if (
                !MatchesReservation(entry.Entity, ownerId, snap)
                || !OriginalValuesMatch(entry, ownerId, snap)
            )
            {
                return (
                    trackedById,
                    new CommandError(CommandFailureKind.Conflict, "InventoryReservation")
                );
            }

            trackedById[id] = entry.Entity;
        }

        return (trackedById, null);
    }

    private async Task<(
        Dictionary<Guid, InventoryReservationRow> RowsById,
        CommandError? Error
    )> LoadAndVerifyReservationsAsync(
        Guid ownerId,
        Guid[] touchedIds,
        Dictionary<Guid, StagedReservationPlan> planById,
        Dictionary<Guid, InventoryReservationRow> trackedById,
        CancellationToken cancellationToken
    )
    {
        var rowsToMutate = new Dictionary<Guid, InventoryReservationRow>(touchedIds.Length);

        if (trackedById.Count == 0)
        {
            // No identity-map entries exist for any touched ID: a single tracked batch query returns fresh rows.
            var loaded = await this
                .unitOfWork.GetTable<InventoryReservationRow>()
                .Where(r => r.UserId == ownerId && touchedIds.Contains(r.Id))
                .ToListAsync(cancellationToken);

            if (loaded.Count != touchedIds.Length)
            {
                return (
                    rowsToMutate,
                    new CommandError(CommandFailureKind.Conflict, "InventoryReservation")
                );
            }

            foreach (var row in loaded)
            {
                if (
                    !planById.TryGetValue(row.Id, out var plan)
                    || rowsToMutate.ContainsKey(row.Id)
                    || !MatchesReservation(row, ownerId, plan.Snapshot)
                )
                {
                    return (
                        rowsToMutate,
                        new CommandError(CommandFailureKind.Conflict, "InventoryReservation")
                    );
                }

                rowsToMutate[row.Id] = row;
            }

            return (rowsToMutate, null);
        }

        // At least one touched ID is already tracked: verify ALL touched IDs against fresh AsNoTracking snapshots
        // first so stale EF identity-map entries can never hide concurrent DB changes.
        var freshSnapshots = await this
            .unitOfWork.GetTable<InventoryReservationRow>()
            .AsNoTracking()
            .Where(r => r.UserId == ownerId && touchedIds.Contains(r.Id))
            .Select(r => new FreshReservationSnapshot(
                r.Id,
                r.UserId,
                r.BrewPlanId,
                r.PlanRevisionId,
                r.PlanIngredientId,
                r.CanonicalIngredientId,
                r.InventoryItemId,
                r.RequiredUnit,
                r.RequiredAmount,
                r.FulfilledAmount,
                r.ReservedAmount,
                r.Status,
                r.ConcurrencyVersion
            ))
            .ToListAsync(cancellationToken);

        if (freshSnapshots.Count != touchedIds.Length)
        {
            return (
                rowsToMutate,
                new CommandError(CommandFailureKind.Conflict, "InventoryReservation")
            );
        }

        var seenFresh = new HashSet<Guid>();
        foreach (var fresh in freshSnapshots)
        {
            if (
                !planById.TryGetValue(fresh.Id, out var plan)
                || !seenFresh.Add(fresh.Id)
                || !MatchesFreshSnapshot(fresh, ownerId, plan.Snapshot)
            )
            {
                return (
                    rowsToMutate,
                    new CommandError(CommandFailureKind.Conflict, "InventoryReservation")
                );
            }
        }

        foreach (var (id, trackedRow) in trackedById)
        {
            rowsToMutate[id] = trackedRow;
        }

        var untrackedIds = touchedIds.Where(id => !trackedById.ContainsKey(id)).ToArray();
        if (untrackedIds.Length > 0)
        {
            var loadedUntracked = await this
                .unitOfWork.GetTable<InventoryReservationRow>()
                .Where(r => r.UserId == ownerId && untrackedIds.Contains(r.Id))
                .ToListAsync(cancellationToken);

            if (loadedUntracked.Count != untrackedIds.Length)
            {
                return (
                    rowsToMutate,
                    new CommandError(CommandFailureKind.Conflict, "InventoryReservation")
                );
            }

            foreach (var row in loadedUntracked)
            {
                if (
                    !planById.TryGetValue(row.Id, out var plan)
                    || rowsToMutate.ContainsKey(row.Id)
                    || !MatchesReservation(row, ownerId, plan.Snapshot)
                )
                {
                    return (
                        rowsToMutate,
                        new CommandError(CommandFailureKind.Conflict, "InventoryReservation")
                    );
                }

                rowsToMutate[row.Id] = row;
            }
        }

        return (rowsToMutate, null);
    }

    private static (
        IReadOnlyList<StagedReservationPlan> Plans,
        CommandError? Error
    ) BuildAndValidateStagedPlans(BrewUsageProjectionEvidence evidence)
    {
        var result = evidence.Result;
        if (
            evidence.BrewPlanId == Guid.Empty
            || evidence.PlanRevisionId == Guid.Empty
            || evidence.Reservations is null
            || result is null
            || result.OwnChanges is null
            || result.OtherPlanChanges is null
            || result.SiblingChanges is null
            || result.OwnReservationReductions is null
            || result.AllChanges is null
        )
        {
            return ([], new CommandError(CommandFailureKind.InvalidData, "ProjectionResult"));
        }

        if (
            result.Status != BrewSessionUsageProjection.UsageProjectionStatus.Valid
            || result.Clarification is not null
            || result.ErrorCode is not null
            || result.ErrorField is not null
        )
        {
            return ([], new CommandError(CommandFailureKind.InvalidData, "ProjectionResult"));
        }

        if (!VerifyCategorizedChangesMatchAll(result))
        {
            return ([], new CommandError(CommandFailureKind.InvalidData, "ProjectionResult"));
        }

        var snapshotsById = new Dictionary<Guid, BrewUsageProjectionReservationEvidence>(
            evidence.Reservations.Count
        );
        foreach (var snap in evidence.Reservations)
        {
            if (
                snap is null
                || !IsValidSnapshot(snap)
                || !snapshotsById.TryAdd(snap.ReservationId, snap)
            )
            {
                return ([], new CommandError(CommandFailureKind.InvalidData, "Reservations"));
            }
        }

        if (result.AllChanges.Count == 0)
        {
            return ([], null);
        }

        var changesByRes =
            new Dictionary<Guid, List<BrewSessionUsageProjection.ReservationChange>>();

        foreach (var change in result.AllChanges)
        {
            if (change is null || !snapshotsById.TryGetValue(change.ReservationId, out var snap))
            {
                return ([], new CommandError(CommandFailureKind.InvalidData, "ReservationId"));
            }

            if (
                change.BrewPlanId != snap.BrewPlanId
                || change.PlanIngredientId != snap.PlanIngredientId
                || !string.Equals(change.PlanName, snap.PlanName, StringComparison.Ordinal)
                || change.ScheduledAt != snap.ScheduledAt
                || change.ScheduledOn != snap.ScheduledOn
                || string.IsNullOrWhiteSpace(change.Reason)
            )
            {
                return ([], new CommandError(CommandFailureKind.InvalidData, "ProjectionResult"));
            }

            if (
                snap.BrewPlanId == evidence.BrewPlanId
                && snap.PlanRevisionId != evidence.PlanRevisionId
            )
            {
                return ([], new CommandError(CommandFailureKind.InvalidData, "PlanRevisionId"));
            }

            if (!changesByRes.TryGetValue(change.ReservationId, out var list))
            {
                list = [];
                changesByRes[change.ReservationId] = list;
            }

            list.Add(change);
        }

        var plans = new List<StagedReservationPlan>(changesByRes.Count);
        foreach (var resId in changesByRes.Keys.OrderBy(id => id))
        {
            var snap = snapshotsById[resId];
            if (snap.ConcurrencyVersion >= long.MaxValue)
            {
                return ([], new CommandError(CommandFailureKind.Conflict, "InventoryReservation"));
            }

            var resChanges = changesByRes[resId];
            var (plan, planError) = ValidateSequentialTransitions(evidence, snap, resChanges);
            if (planError is not null)
            {
                return ([], planError);
            }

            plans.Add(plan!);
        }

        return (plans, null);
    }

    private static bool VerifyCategorizedChangesMatchAll(
        BrewSessionUsageProjection.UsageProjectionResult result
    )
    {
        foreach (var c in result.OwnChanges)
        {
            if (
                c is null
                || (
                    c.Kind != BrewSessionUsageProjection.UsageReservationChangeKind.OwnFulfillment
                    && c.Kind
                        != BrewSessionUsageProjection
                            .UsageReservationChangeKind
                            .OwnFulfillmentReversal
                )
            )
            {
                return false;
            }
        }

        foreach (var c in result.OtherPlanChanges)
        {
            if (
                c is null
                || c.Kind
                    != BrewSessionUsageProjection.UsageReservationChangeKind.OtherPlanReduction
            )
            {
                return false;
            }
        }

        foreach (var c in result.SiblingChanges)
        {
            if (
                c is null
                || c.Kind != BrewSessionUsageProjection.UsageReservationChangeKind.SiblingReduction
            )
            {
                return false;
            }
        }

        foreach (var c in result.OwnReservationReductions)
        {
            if (
                c is null
                || c.Kind
                    != BrewSessionUsageProjection.UsageReservationChangeKind.OwnReservationReduction
            )
            {
                return false;
            }
        }

        var expectedCount =
            result.OwnChanges.Count
            + result.OtherPlanChanges.Count
            + result.SiblingChanges.Count
            + result.OwnReservationReductions.Count;
        if (result.AllChanges.Count != expectedCount)
        {
            return false;
        }

        var idx = 0;
        foreach (var c in result.OwnChanges)
        {
            if (!Equals(c, result.AllChanges[idx++]))
            {
                return false;
            }
        }

        foreach (var c in result.OtherPlanChanges)
        {
            if (!Equals(c, result.AllChanges[idx++]))
            {
                return false;
            }
        }

        foreach (var c in result.SiblingChanges)
        {
            if (!Equals(c, result.AllChanges[idx++]))
            {
                return false;
            }
        }

        foreach (var c in result.OwnReservationReductions)
        {
            if (!Equals(c, result.AllChanges[idx++]))
            {
                return false;
            }
        }

        return true;
    }

    private static (StagedReservationPlan? Plan, CommandError? Error) ValidateSequentialTransitions(
        BrewUsageProjectionEvidence evidence,
        BrewUsageProjectionReservationEvidence snap,
        List<BrewSessionUsageProjection.ReservationChange> changes
    )
    {
        var curFul = snap.FulfilledAmount;
        var curRes = snap.ReservedAmount;
        var curStatus = snap.Status;
        var totalReduction = 0m;
        var sawPoolCut = false;

        try
        {
            foreach (var c in changes)
            {
                if (c.FulfilledDelta == 0m && c.ReservedDelta == 0m)
                {
                    return (
                        null,
                        new CommandError(CommandFailureKind.InvalidData, "ProjectionResult")
                    );
                }

                if (
                    c.OldFulfilledAmount != curFul
                    || c.OldReservedAmount != curRes
                    || !string.Equals(c.OldStatus, curStatus, StringComparison.Ordinal)
                )
                {
                    return (
                        null,
                        new CommandError(CommandFailureKind.InvalidData, "ProjectionResult")
                    );
                }

                var isOwn =
                    c.Kind == BrewSessionUsageProjection.UsageReservationChangeKind.OwnFulfillment
                    || c.Kind
                        == BrewSessionUsageProjection
                            .UsageReservationChangeKind
                            .OwnFulfillmentReversal;

                if (isOwn)
                {
                    if (
                        !evidence.SessionIsActive
                        || c.BrewPlanId != evidence.BrewPlanId
                        || c.Scope.HasValue
                        || sawPoolCut
                    )
                    {
                        return (
                            null,
                            new CommandError(CommandFailureKind.InvalidData, "ProjectionResult")
                        );
                    }
                }
                else
                {
                    sawPoolCut = true;
                    var isOther =
                        c.Kind
                        == BrewSessionUsageProjection.UsageReservationChangeKind.OtherPlanReduction;
                    var isOwnReduction =
                        c.Kind
                        == BrewSessionUsageProjection
                            .UsageReservationChangeKind
                            .OwnReservationReduction;
                    if (
                        (
                            isOther
                                ? c.BrewPlanId == evidence.BrewPlanId
                                : c.BrewPlanId != evidence.BrewPlanId
                        )
                        || (
                            isOwnReduction
                            && (
                                !evidence.SessionIsActive
                                || evidence.AffectedLines is null
                                || !evidence.AffectedLines.Any(l =>
                                    l.PlanIngredientId == c.PlanIngredientId
                                )
                            )
                        )
                        || c.FulfilledDelta != 0m
                        || c.ReservedDelta >= 0m
                        || c.Scope
                            is not (
                                BrewSessionUsageProjection.UsageReservationPoolScope.Package
                                or BrewSessionUsageProjection
                                    .UsageReservationPoolScope
                                    .CanonicalPool
                            )
                        || !string.Equals(c.NewStatus, "Active", StringComparison.Ordinal)
                    )
                    {
                        return (
                            null,
                            new CommandError(CommandFailureKind.InvalidData, "ProjectionResult")
                        );
                    }

                    totalReduction = checked(totalReduction - c.ReservedDelta);
                }

                var newFul = checked(c.OldFulfilledAmount + c.FulfilledDelta);
                var newRes = checked(c.OldReservedAmount + c.ReservedDelta);
                if (
                    newFul != c.NewFulfilledAmount
                    || newRes != c.NewReservedAmount
                    || newFul < 0m
                    || newRes < 0m
                    || checked(newFul + newRes) > snap.RequiredAmount
                    || !allowedReservationStatuses.Contains(c.NewStatus)
                    || (
                        !string.Equals(c.NewStatus, "Active", StringComparison.Ordinal)
                        && newRes != 0m
                    )
                )
                {
                    return (
                        null,
                        new CommandError(CommandFailureKind.InvalidData, "ProjectionResult")
                    );
                }

                if (
                    string.Equals(snap.Unit, "each", StringComparison.Ordinal)
                    && (newFul != decimal.Truncate(newFul) || newRes != decimal.Truncate(newRes))
                )
                {
                    return (
                        null,
                        new CommandError(CommandFailureKind.InvalidData, "ProjectionResult")
                    );
                }

                if (isOwn)
                {
                    var expectedOwnStatus = newFul >= snap.RequiredAmount ? "Fulfilled" : "Active";
                    if (!string.Equals(c.NewStatus, expectedOwnStatus, StringComparison.Ordinal))
                    {
                        return (
                            null,
                            new CommandError(CommandFailureKind.InvalidData, "ProjectionResult")
                        );
                    }
                }

                var expectedDeficit = Math.Max(0m, checked(snap.RequiredAmount - newFul - newRes));
                if (c.ResultingDeficitAmount != expectedDeficit)
                {
                    return (
                        null,
                        new CommandError(CommandFailureKind.InvalidData, "ProjectionResult")
                    );
                }

                if (
                    !IsRepresentableNumeric18Scale6(c.FulfilledDelta)
                    || !IsRepresentableNumeric18Scale6(c.ReservedDelta)
                    || !IsRepresentableNumeric18Scale6(newFul)
                    || !IsRepresentableNumeric18Scale6(newRes)
                    || !IsRepresentableNumeric18Scale6(totalReduction)
                    || !IsRepresentableNumeric18Scale6(expectedDeficit)
                )
                {
                    return (
                        null,
                        new CommandError(CommandFailureKind.InvalidData, "ProjectionResult")
                    );
                }

                curFul = newFul;
                curRes = newRes;
                curStatus = c.NewStatus;
            }

            var finalDeficit = Math.Max(0m, checked(snap.RequiredAmount - curFul - curRes));
            return (
                new StagedReservationPlan(
                    snap.ReservationId,
                    snap,
                    changes,
                    curFul,
                    curRes,
                    curStatus,
                    totalReduction,
                    finalDeficit
                ),
                null
            );
        }
        catch (OverflowException)
        {
            return (null, new CommandError(CommandFailureKind.InvalidData, "ProjectionResult"));
        }
    }

    private static bool IsValidSnapshot(BrewUsageProjectionReservationEvidence snap)
    {
        if (
            snap.ReservationId == Guid.Empty
            || snap.BrewPlanId == Guid.Empty
            || snap.PlanRevisionId == Guid.Empty
            || snap.PlanIngredientId == Guid.Empty
            || (!snap.CanonicalIngredientId.HasValue && !snap.InventoryItemId.HasValue)
            || !allowedProjectionUnits.Contains(snap.Unit)
            || !allowedReservationStatuses.Contains(snap.Status)
            || snap.RequiredAmount <= 0m
            || snap.FulfilledAmount < 0m
            || snap.ReservedAmount < 0m
            || snap.ConcurrencyVersion < 1L
            || (
                !string.Equals(snap.Status, "Active", StringComparison.Ordinal)
                && snap.ReservedAmount != 0m
            )
        )
        {
            return false;
        }

        try
        {
            if (checked(snap.FulfilledAmount + snap.ReservedAmount) > snap.RequiredAmount)
            {
                return false;
            }
        }
        catch (OverflowException)
        {
            return false;
        }

        if (
            string.Equals(snap.Unit, "each", StringComparison.Ordinal)
            && (
                snap.RequiredAmount != decimal.Truncate(snap.RequiredAmount)
                || snap.FulfilledAmount != decimal.Truncate(snap.FulfilledAmount)
                || snap.ReservedAmount != decimal.Truncate(snap.ReservedAmount)
            )
        )
        {
            return false;
        }

        return true;
    }

    private static bool MatchesReservation(
        InventoryReservationRow row,
        Guid ownerId,
        BrewUsageProjectionReservationEvidence snap
    ) =>
        row.UserId == ownerId
        && row.Id == snap.ReservationId
        && row.BrewPlanId == snap.BrewPlanId
        && row.PlanRevisionId == snap.PlanRevisionId
        && row.PlanIngredientId == snap.PlanIngredientId
        && row.CanonicalIngredientId == snap.CanonicalIngredientId
        && row.InventoryItemId == snap.InventoryItemId
        && string.Equals(row.RequiredUnit, snap.Unit, StringComparison.Ordinal)
        && row.RequiredAmount == snap.RequiredAmount
        && row.FulfilledAmount == snap.FulfilledAmount
        && row.ReservedAmount == snap.ReservedAmount
        && string.Equals(row.Status, snap.Status, StringComparison.Ordinal)
        && row.ConcurrencyVersion == snap.ConcurrencyVersion
        && row.ConcurrencyVersion < long.MaxValue;

    private static bool MatchesFreshSnapshot(
        FreshReservationSnapshot row,
        Guid ownerId,
        BrewUsageProjectionReservationEvidence snap
    ) =>
        row.UserId == ownerId
        && row.Id == snap.ReservationId
        && row.BrewPlanId == snap.BrewPlanId
        && row.PlanRevisionId == snap.PlanRevisionId
        && row.PlanIngredientId == snap.PlanIngredientId
        && row.CanonicalIngredientId == snap.CanonicalIngredientId
        && row.InventoryItemId == snap.InventoryItemId
        && string.Equals(row.RequiredUnit, snap.Unit, StringComparison.Ordinal)
        && row.RequiredAmount == snap.RequiredAmount
        && row.FulfilledAmount == snap.FulfilledAmount
        && row.ReservedAmount == snap.ReservedAmount
        && string.Equals(row.Status, snap.Status, StringComparison.Ordinal)
        && row.ConcurrencyVersion == snap.ConcurrencyVersion
        && row.ConcurrencyVersion < long.MaxValue;

    private static bool OriginalValuesMatch(
        Microsoft.EntityFrameworkCore.ChangeTracking.EntityEntry<InventoryReservationRow> entry,
        Guid ownerId,
        BrewUsageProjectionReservationEvidence snap
    )
    {
        var orig = entry.OriginalValues;
        return orig.GetValue<Guid>(nameof(InventoryReservationRow.UserId)) == ownerId
            && orig.GetValue<Guid>(nameof(InventoryReservationRow.Id)) == snap.ReservationId
            && orig.GetValue<Guid>(nameof(InventoryReservationRow.BrewPlanId)) == snap.BrewPlanId
            && orig.GetValue<Guid>(nameof(InventoryReservationRow.PlanRevisionId))
                == snap.PlanRevisionId
            && orig.GetValue<Guid>(nameof(InventoryReservationRow.PlanIngredientId))
                == snap.PlanIngredientId
            && orig.GetValue<Guid?>(nameof(InventoryReservationRow.CanonicalIngredientId))
                == snap.CanonicalIngredientId
            && orig.GetValue<Guid?>(nameof(InventoryReservationRow.InventoryItemId))
                == snap.InventoryItemId
            && string.Equals(
                orig.GetValue<string>(nameof(InventoryReservationRow.RequiredUnit)),
                snap.Unit,
                StringComparison.Ordinal
            )
            && orig.GetValue<decimal>(nameof(InventoryReservationRow.RequiredAmount))
                == snap.RequiredAmount
            && orig.GetValue<decimal>(nameof(InventoryReservationRow.FulfilledAmount))
                == snap.FulfilledAmount
            && orig.GetValue<decimal>(nameof(InventoryReservationRow.ReservedAmount))
                == snap.ReservedAmount
            && string.Equals(
                orig.GetValue<string>(nameof(InventoryReservationRow.Status)),
                snap.Status,
                StringComparison.Ordinal
            )
            && orig.GetValue<long>(nameof(InventoryReservationRow.ConcurrencyVersion))
                == snap.ConcurrencyVersion;
    }
}
