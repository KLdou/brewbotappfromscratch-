using BrewBotApp.Application.BrewSessions.Models.Results;
using BrewBotApp.Application.Inventory.Balances;
using BrewBotApp.Application.Inventory.Models.Results;

namespace BrewBotApp.Application.BrewSessions;

public static class BrewSessionReservationImpactCalculator
{
    public sealed record OwnPlanReservationSnapshot(
        Guid ReservationId,
        Guid BrewPlanId,
        Guid PlanIngredientId,
        Guid? CanonicalIngredientId,
        Guid? InventoryItemId,
        decimal RequiredAmount,
        decimal FulfilledAmount,
        decimal ReservedAmount,
        string RequiredUnit,
        string Status
    );

    public sealed record OtherPlanReservationSnapshot(
        Guid ReservationId,
        Guid BrewPlanId,
        string? PlanName,
        DateTimeOffset? ScheduledAt,
        DateOnly? ScheduledOn,
        Guid? InventoryItemId,
        Guid? CanonicalIngredientId,
        decimal RequiredAmount,
        decimal FulfilledAmount,
        decimal ReservedAmount,
        string RequiredUnit
    );

    public sealed record OwnPlanFulfillmentAdjustment(
        Guid ReservationId,
        decimal FulfilledDelta,
        decimal ReservedDelta,
        decimal NewFulfilledAmount,
        decimal NewReservedAmount,
        string ResultingStatus,
        string Reason
    );

    public sealed record OtherPlanReservationReduction(
        Guid ReservationId,
        Guid BrewPlanId,
        string? PlanName,
        DateTimeOffset? ScheduledAt,
        DateOnly? ScheduledOn,
        decimal CurrentReservedAmount,
        decimal ReductionAmount,
        decimal ResultingReservedAmount,
        decimal ResultingDeficitAmount,
        string ResultingStatus
    );

    public sealed record ReservationImpactPlan(
        OwnPlanFulfillmentAdjustment? OwnPlanAdjustment,
        bool RequiresCrossPlanConfirmation,
        bool RequiresTargetPlanClarification,
        Guid? ProposedAffectedPlanId,
        IReadOnlyList<AffectedBrewPlanImpact> AffectedPlans,
        IReadOnlyList<OtherPlanReservationReduction> OtherPlanReductions
    );

    public static ReservationImpactPlan ComputeForStockDeduction(
        Guid sessionPlanId,
        Guid selectedPackageId,
        Guid? canonicalIngredientId,
        string unit,
        decimal previousPackageAmount,
        decimal resultingPackageAmount,
        IReadOnlyList<InventoryReservationShortfallCalculator.PoolPackageBalance> canonicalPoolPackages,
        OwnPlanReservationSnapshot? ownPlanReservation,
        IReadOnlyList<OtherPlanReservationSnapshot> otherPlanActiveReservations,
        Guid? targetAffectedPlanId = null
    )
    {
        ArgumentNullException.ThrowIfNull(unit);
        ArgumentNullException.ThrowIfNull(canonicalPoolPackages);
        ArgumentNullException.ThrowIfNull(otherPlanActiveReservations);

        var deductedAmount = Math.Max(0m, previousPackageAmount - resultingPackageAmount);
        OwnPlanFulfillmentAdjustment? ownAdjustment = null;

        if (
            ownPlanReservation is not null
            && deductedAmount > 0m
            && string.Equals(ownPlanReservation.RequiredUnit, unit, StringComparison.Ordinal)
            && string.Equals(ownPlanReservation.Status, "Active", StringComparison.Ordinal)
        )
        {
            var remainingNeeded = Math.Max(
                0m,
                ownPlanReservation.RequiredAmount - ownPlanReservation.FulfilledAmount
            );
            var fulfilledDelta = Math.Min(deductedAmount, remainingNeeded);
            if (fulfilledDelta > 0m)
            {
                var reservedReduction = Math.Min(ownPlanReservation.ReservedAmount, fulfilledDelta);
                var newFulfilled = ownPlanReservation.FulfilledAmount + fulfilledDelta;
                var newReserved = ownPlanReservation.ReservedAmount - reservedReduction;
                var resultingStatus =
                    newFulfilled >= ownPlanReservation.RequiredAmount ? "Fulfilled" : "Active";

                ownAdjustment = new OwnPlanFulfillmentAdjustment(
                    ownPlanReservation.ReservationId,
                    fulfilledDelta,
                    -reservedReduction,
                    newFulfilled,
                    newReserved,
                    resultingStatus,
                    "SessionUsageFulfillment"
                );
            }
        }

        // Compute cross-plan shortfall against OTHER plans only (own-plan reservation is already
        // accounted for above and must never trigger a self-conflict).
        var otherSnapshots = otherPlanActiveReservations
            .Where(r =>
                r.BrewPlanId != sessionPlanId
                && r.ReservedAmount > 0m
                && string.Equals(r.RequiredUnit, unit, StringComparison.Ordinal)
            )
            .ToList();

        if (otherSnapshots.Count == 0 || deductedAmount == 0m)
        {
            return new ReservationImpactPlan(ownAdjustment, false, false, null, [], []);
        }

        var calcSnapshots = otherSnapshots
            .Select(r => new InventoryReservationShortfallCalculator.ActiveReservationSnapshot(
                r.BrewPlanId,
                r.InventoryItemId,
                r.CanonicalIngredientId,
                r.ReservedAmount,
                r.RequiredUnit
            ))
            .ToList();

        var shortfalls = InventoryReservationShortfallCalculator.Calculate(
            selectedPackageId,
            canonicalIngredientId,
            unit,
            previousPackageAmount,
            resultingPackageAmount,
            canonicalPoolPackages,
            calcSnapshots
        );

        var packageShortage = shortfalls
            .Where(s => s.Scope == InventoryBalanceShortfallScope.Package)
            .Sum(s => s.MissingAmount);
        var poolShortage = shortfalls
            .Where(s => s.Scope == InventoryBalanceShortfallScope.CanonicalPool)
            .Sum(s => s.MissingAmount);

        if (packageShortage <= 0m && poolShortage <= 0m)
        {
            return new ReservationImpactPlan(ownAdjustment, false, false, null, [], []);
        }

        var reductions = new List<OtherPlanReservationReduction>();
        var remainingByReservation = otherSnapshots.ToDictionary(
            r => r.ReservationId,
            r => r.ReservedAmount
        );

        var pinnedCandidates = otherSnapshots
            .Where(r => r.InventoryItemId == selectedPackageId)
            .ToList();
        var poolCandidates = canonicalIngredientId is Guid cid
            ? otherSnapshots
                .Where(r => r.InventoryItemId is null && r.CanonicalIngredientId == cid)
                .ToList()
            : [];

        var requiresClarification = false;
        Guid? proposedPlanId = null;

        if (packageShortage > 0m && pinnedCandidates.Count > 0)
        {
            ApplyShortageReductions(
                pinnedCandidates,
                packageShortage,
                targetAffectedPlanId,
                remainingByReservation,
                reductions,
                ref requiresClarification,
                ref proposedPlanId
            );
        }

        if (poolShortage > 0m && poolCandidates.Count > 0)
        {
            ApplyShortageReductions(
                poolCandidates,
                poolShortage,
                targetAffectedPlanId,
                remainingByReservation,
                reductions,
                ref requiresClarification,
                ref proposedPlanId
            );
        }

        if (reductions.Count == 0)
        {
            return new ReservationImpactPlan(ownAdjustment, false, false, null, [], []);
        }

        var affectedPlans = reductions
            .GroupBy(r => r.BrewPlanId)
            .Select(g =>
            {
                var first = g.First();
                var current = g.Sum(x => x.CurrentReservedAmount);
                var reduction = g.Sum(x => x.ReductionAmount);
                var deficit = g.Sum(x => x.ResultingDeficitAmount);
                return new AffectedBrewPlanImpact(
                    g.Key,
                    first.PlanName,
                    first.ScheduledAt,
                    first.ScheduledOn,
                    current,
                    reduction,
                    deficit
                );
            })
            .ToArray();

        if (requiresClarification && !targetAffectedPlanId.HasValue)
        {
            // When clarification is required across tied/unknown plans, return all candidate plans
            // with their max potential impact so the user can choose explicitly.
            var candidatePlans = pinnedCandidates
                .Concat(poolCandidates)
                .GroupBy(r => r.BrewPlanId)
                .Select(g =>
                {
                    var first = g.First();
                    var current = g.Sum(x => x.ReservedAmount);
                    var plannedReduction = reductions
                        .Where(r => r.BrewPlanId == g.Key)
                        .Sum(r => r.ReductionAmount);
                    var resultingDeficit = g.Sum(r =>
                    {
                        var red = reductions
                            .Where(x => x.ReservationId == r.ReservationId)
                            .Sum(x => x.ReductionAmount);
                        var newRes = r.ReservedAmount - red;
                        return Math.Max(0m, r.RequiredAmount - r.FulfilledAmount - newRes);
                    });
                    return new AffectedBrewPlanImpact(
                        g.Key,
                        first.PlanName,
                        first.ScheduledAt,
                        first.ScheduledOn,
                        current,
                        plannedReduction,
                        resultingDeficit
                    );
                })
                .ToArray();

            return new ReservationImpactPlan(
                ownAdjustment,
                RequiresCrossPlanConfirmation: true,
                RequiresTargetPlanClarification: true,
                ProposedAffectedPlanId: null,
                AffectedPlans: candidatePlans,
                OtherPlanReductions: reductions
            );
        }

        return new ReservationImpactPlan(
            ownAdjustment,
            RequiresCrossPlanConfirmation: true,
            RequiresTargetPlanClarification: false,
            ProposedAffectedPlanId: proposedPlanId ?? affectedPlans[0].BrewPlanId,
            AffectedPlans: affectedPlans,
            OtherPlanReductions: reductions
        );
    }

    public static OwnPlanFulfillmentAdjustment? ComputeOwnPlanReversal(
        OwnPlanReservationSnapshot? ownPlanReservation,
        decimal returnedAmount,
        bool sessionIsActive
    )
    {
        if (
            ownPlanReservation is null
            || !sessionIsActive
            || returnedAmount <= 0m
            || ownPlanReservation.FulfilledAmount <= 0m
        )
        {
            return null;
        }

        var reverseAmount = Math.Min(ownPlanReservation.FulfilledAmount, returnedAmount);
        if (reverseAmount <= 0m)
        {
            return null;
        }

        var newFulfilled = ownPlanReservation.FulfilledAmount - reverseAmount;
        var maxAddableReserved = Math.Max(
            0m,
            ownPlanReservation.RequiredAmount - newFulfilled - ownPlanReservation.ReservedAmount
        );
        var reservedIncrease = Math.Min(reverseAmount, maxAddableReserved);
        var newReserved = ownPlanReservation.ReservedAmount + reservedIncrease;
        var resultingStatus =
            newFulfilled >= ownPlanReservation.RequiredAmount ? "Fulfilled" : "Active";

        return new OwnPlanFulfillmentAdjustment(
            ownPlanReservation.ReservationId,
            -reverseAmount,
            reservedIncrease,
            newFulfilled,
            newReserved,
            resultingStatus,
            "SessionUsageCorrectionReversal"
        );
    }

    private static void ApplyShortageReductions(
        List<OtherPlanReservationSnapshot> candidates,
        decimal shortage,
        Guid? targetAffectedPlanId,
        Dictionary<Guid, decimal> remainingByReservation,
        List<OtherPlanReservationReduction> reductions,
        ref bool requiresClarification,
        ref Guid? proposedPlanId
    )
    {
        var ordered = candidates
            .OrderByDescending(c => c.BrewPlanId == targetAffectedPlanId)
            .ThenByDescending(c => GetScheduleSortKey(c).HasValue)
            .ThenByDescending(c => GetScheduleSortKey(c))
            .ThenBy(c => c.BrewPlanId)
            .ToList();

        if (!targetAffectedPlanId.HasValue && ordered.Count > 1)
        {
            var topKey = GetScheduleSortKey(ordered[0]);
            var secondKey = GetScheduleSortKey(ordered[1]);
            if (
                ordered[0].BrewPlanId != ordered[1].BrewPlanId
                && (
                    (topKey is null && secondKey is null)
                    || (topKey.HasValue && topKey == secondKey)
                )
            )
            {
                requiresClarification = true;
            }
        }

        var remainingShortage = shortage;
        foreach (var candidate in ordered)
        {
            if (remainingShortage <= 0m)
            {
                break;
            }

            var currentReserved = remainingByReservation[candidate.ReservationId];
            if (currentReserved <= 0m)
            {
                continue;
            }

            var reduceBy = Math.Min(currentReserved, remainingShortage);
            remainingByReservation[candidate.ReservationId] = currentReserved - reduceBy;
            remainingShortage -= reduceBy;

            var newReserved = currentReserved - reduceBy;
            var resultingDeficit = Math.Max(
                0m,
                candidate.RequiredAmount - candidate.FulfilledAmount - newReserved
            );
            proposedPlanId ??= candidate.BrewPlanId;
            reductions.Add(
                new OtherPlanReservationReduction(
                    candidate.ReservationId,
                    candidate.BrewPlanId,
                    candidate.PlanName,
                    candidate.ScheduledAt,
                    candidate.ScheduledOn,
                    currentReserved,
                    reduceBy,
                    newReserved,
                    resultingDeficit,
                    "Active"
                )
            );
        }
    }

    private static DateTimeOffset? GetScheduleSortKey(OtherPlanReservationSnapshot snapshot)
    {
        if (snapshot.ScheduledAt.HasValue)
        {
            return snapshot.ScheduledAt.Value.ToUniversalTime();
        }

        if (snapshot.ScheduledOn.HasValue)
        {
            return new DateTimeOffset(
                snapshot.ScheduledOn.Value.ToDateTime(TimeOnly.MinValue),
                TimeSpan.Zero
            );
        }

        return null;
    }
}
