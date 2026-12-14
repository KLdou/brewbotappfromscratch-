using BrewBotApp.Application.BrewSessions;
using BrewBotApp.Application.Inventory.Balances;

namespace BrewBotApp.Application.Tests.BrewSessions;

public sealed class BrewSessionReservationImpactCalculatorTests
{
    private static readonly Guid sessionPlanId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaa1");
    private static readonly Guid otherPlanEarlyId = Guid.Parse(
        "aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaa2"
    );
    private static readonly Guid otherPlanLateId = Guid.Parse(
        "aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaa3"
    );
    private static readonly Guid canonicalId = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbb1");
    private static readonly Guid package1Id = Guid.Parse("cccccccc-cccc-cccc-cccc-ccccccccccc1");
    private static readonly Guid package2Id = Guid.Parse("cccccccc-cccc-cccc-cccc-ccccccccccc2");

    [Fact]
    public void ComputeForStockDeduction_fulfills_own_plan_reservation_without_false_cross_plan_conflict()
    {
        var ownRes = new BrewSessionReservationImpactCalculator.OwnPlanReservationSnapshot(
            Guid.NewGuid(),
            sessionPlanId,
            Guid.NewGuid(),
            canonicalId,
            null,
            RequiredAmount: 5000m,
            FulfilledAmount: 0m,
            ReservedAmount: 5000m,
            RequiredUnit: "g",
            Status: "Active"
        );
        var otherRes = new BrewSessionReservationImpactCalculator.OtherPlanReservationSnapshot(
            Guid.NewGuid(),
            otherPlanLateId,
            "Late Pilsner",
            new DateTimeOffset(2026, 12, 20, 10, 0, 0, TimeSpan.Zero),
            null,
            null,
            canonicalId,
            RequiredAmount: 3000m,
            FulfilledAmount: 0m,
            ReservedAmount: 3000m,
            RequiredUnit: "g"
        );

        // Pool has 8000g total; we deduct 5000g for own plan (which had 5000g reserved).
        // Remaining free stock = 3000g, which still covers otherPlanLateId (3000g) -> zero cross-plan impact!
        var plan = BrewSessionReservationImpactCalculator.ComputeForStockDeduction(
            sessionPlanId,
            package1Id,
            canonicalId,
            "g",
            previousPackageAmount: 8000m,
            resultingPackageAmount: 3000m,
            [new InventoryReservationShortfallCalculator.PoolPackageBalance(package1Id, 8000m)],
            ownRes,
            [otherRes]
        );

        Assert.NotNull(plan.OwnPlanAdjustment);
        Assert.Equal(5000m, plan.OwnPlanAdjustment!.FulfilledDelta);
        Assert.Equal(-5000m, plan.OwnPlanAdjustment.ReservedDelta);
        Assert.Equal(5000m, plan.OwnPlanAdjustment.NewFulfilledAmount);
        Assert.Equal(0m, plan.OwnPlanAdjustment.NewReservedAmount);
        Assert.Equal("Fulfilled", plan.OwnPlanAdjustment.ResultingStatus);

        Assert.False(plan.RequiresCrossPlanConfirmation);
        Assert.False(plan.RequiresTargetPlanClarification);
        Assert.Null(plan.ProposedAffectedPlanId);
        Assert.Empty(plan.AffectedPlans);
        Assert.Empty(plan.OtherPlanReductions);
    }

    [Fact]
    public void ComputeForStockDeduction_prefers_latest_scheduled_other_plan_first()
    {
        var earlyResId = Guid.NewGuid();
        var lateResId = Guid.NewGuid();
        var early = new BrewSessionReservationImpactCalculator.OtherPlanReservationSnapshot(
            earlyResId,
            otherPlanEarlyId,
            "Early IPA",
            new DateTimeOffset(2026, 12, 16, 10, 0, 0, TimeSpan.Zero),
            null,
            null,
            canonicalId,
            RequiredAmount: 1000m,
            FulfilledAmount: 0m,
            ReservedAmount: 1000m,
            RequiredUnit: "g"
        );
        var late = new BrewSessionReservationImpactCalculator.OtherPlanReservationSnapshot(
            lateResId,
            otherPlanLateId,
            "Late Stout",
            new DateTimeOffset(2026, 12, 25, 10, 0, 0, TimeSpan.Zero),
            null,
            null,
            canonicalId,
            RequiredAmount: 1000m,
            FulfilledAmount: 0m,
            ReservedAmount: 1000m,
            RequiredUnit: "g"
        );

        // Pool has 2000g, own plan has NO reservation, other plans reserve 2000g total.
        // We consume 600g -> shortfall is 600g, should reduce late plan first.
        var plan = BrewSessionReservationImpactCalculator.ComputeForStockDeduction(
            sessionPlanId,
            package1Id,
            canonicalId,
            "g",
            previousPackageAmount: 2000m,
            resultingPackageAmount: 1400m,
            [new InventoryReservationShortfallCalculator.PoolPackageBalance(package1Id, 2000m)],
            ownPlanReservation: null,
            [early, late]
        );

        Assert.True(plan.RequiresCrossPlanConfirmation);
        Assert.False(plan.RequiresTargetPlanClarification);
        Assert.Equal(otherPlanLateId, plan.ProposedAffectedPlanId);

        var impact = Assert.Single(plan.AffectedPlans);
        Assert.Equal(otherPlanLateId, impact.BrewPlanId);
        Assert.Equal(600m, impact.ProposedReductionAmount);
        Assert.Equal(600m, impact.ResultingDeficitAmount);

        var reduction = Assert.Single(plan.OtherPlanReductions);
        Assert.Equal(lateResId, reduction.ReservationId);
        Assert.Equal(400m, reduction.ResultingReservedAmount);
        Assert.Equal(600m, reduction.ResultingDeficitAmount);
        Assert.Equal("Active", reduction.ResultingStatus);
    }

    [Fact]
    public void ComputeForStockDeduction_keeps_other_plan_reservation_active_when_reserved_drops_to_zero()
    {
        var lateResId = Guid.NewGuid();
        var late = new BrewSessionReservationImpactCalculator.OtherPlanReservationSnapshot(
            lateResId,
            otherPlanLateId,
            "Late Stout",
            new DateTimeOffset(2026, 12, 25, 10, 0, 0, TimeSpan.Zero),
            null,
            null,
            canonicalId,
            RequiredAmount: 500m,
            FulfilledAmount: 0m,
            ReservedAmount: 500m,
            RequiredUnit: "g"
        );

        var plan = BrewSessionReservationImpactCalculator.ComputeForStockDeduction(
            sessionPlanId,
            package1Id,
            canonicalId,
            "g",
            previousPackageAmount: 500m,
            resultingPackageAmount: 0m,
            [new InventoryReservationShortfallCalculator.PoolPackageBalance(package1Id, 500m)],
            ownPlanReservation: null,
            [late]
        );

        var reduction = Assert.Single(plan.OtherPlanReductions);
        Assert.Equal(0m, reduction.ResultingReservedAmount);
        Assert.Equal(500m, reduction.ResultingDeficitAmount);
        Assert.Equal("Active", reduction.ResultingStatus);
    }

    [Fact]
    public void ComputeForStockDeduction_requests_clarification_when_top_other_plans_tie_on_date_and_respects_explicit_choice()
    {
        var sameDate = new DateOnly(2026, 12, 22);
        var res1 = new BrewSessionReservationImpactCalculator.OtherPlanReservationSnapshot(
            Guid.NewGuid(),
            otherPlanEarlyId,
            "Plan 1",
            null,
            sameDate,
            null,
            canonicalId,
            RequiredAmount: 1000m,
            FulfilledAmount: 0m,
            ReservedAmount: 1000m,
            RequiredUnit: "g"
        );
        var res2 = new BrewSessionReservationImpactCalculator.OtherPlanReservationSnapshot(
            Guid.NewGuid(),
            otherPlanLateId,
            "Plan 2",
            null,
            sameDate,
            null,
            canonicalId,
            RequiredAmount: 1000m,
            FulfilledAmount: 0m,
            ReservedAmount: 1000m,
            RequiredUnit: "g"
        );

        var ambiguous = BrewSessionReservationImpactCalculator.ComputeForStockDeduction(
            sessionPlanId,
            package1Id,
            canonicalId,
            "g",
            previousPackageAmount: 2000m,
            resultingPackageAmount: 1500m,
            [new InventoryReservationShortfallCalculator.PoolPackageBalance(package1Id, 2000m)],
            ownPlanReservation: null,
            [res1, res2]
        );

        Assert.True(ambiguous.RequiresCrossPlanConfirmation);
        Assert.True(ambiguous.RequiresTargetPlanClarification);
        Assert.Null(ambiguous.ProposedAffectedPlanId);
        Assert.Equal(2, ambiguous.AffectedPlans.Count);

        var explicitChoice = BrewSessionReservationImpactCalculator.ComputeForStockDeduction(
            sessionPlanId,
            package1Id,
            canonicalId,
            "g",
            previousPackageAmount: 2000m,
            resultingPackageAmount: 1500m,
            [new InventoryReservationShortfallCalculator.PoolPackageBalance(package1Id, 2000m)],
            ownPlanReservation: null,
            [res1, res2],
            targetAffectedPlanId: otherPlanEarlyId
        );

        Assert.True(explicitChoice.RequiresCrossPlanConfirmation);
        Assert.False(explicitChoice.RequiresTargetPlanClarification);
        Assert.Equal(otherPlanEarlyId, explicitChoice.ProposedAffectedPlanId);
        var chosen = Assert.Single(explicitChoice.OtherPlanReductions);
        Assert.Equal(otherPlanEarlyId, chosen.BrewPlanId);
        Assert.Equal(500m, chosen.ReductionAmount);
    }

    [Fact]
    public void ComputeOwnPlanReversal_reverses_fulfilled_back_to_reserved_only_when_session_is_active()
    {
        var ownRes = new BrewSessionReservationImpactCalculator.OwnPlanReservationSnapshot(
            Guid.NewGuid(),
            sessionPlanId,
            Guid.NewGuid(),
            canonicalId,
            null,
            RequiredAmount: 500m,
            FulfilledAmount: 500m,
            ReservedAmount: 0m,
            RequiredUnit: "g",
            Status: "Fulfilled"
        );

        var activeReversal = BrewSessionReservationImpactCalculator.ComputeOwnPlanReversal(
            ownRes,
            returnedAmount: 200m,
            sessionIsActive: true
        );
        Assert.NotNull(activeReversal);
        Assert.Equal(-200m, activeReversal!.FulfilledDelta);
        Assert.Equal(200m, activeReversal.ReservedDelta);
        Assert.Equal(300m, activeReversal.NewFulfilledAmount);
        Assert.Equal(200m, activeReversal.NewReservedAmount);
        Assert.Equal("Active", activeReversal.ResultingStatus);

        var terminalReversal = BrewSessionReservationImpactCalculator.ComputeOwnPlanReversal(
            ownRes,
            returnedAmount: 200m,
            sessionIsActive: false
        );
        Assert.Null(terminalReversal);
    }
}
