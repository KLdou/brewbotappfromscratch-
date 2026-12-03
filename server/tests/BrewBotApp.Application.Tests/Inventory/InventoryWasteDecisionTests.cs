using BrewBotApp.Application.Inventory.Balances;
using BrewBotApp.Application.Inventory.Models.Commands;
using BrewBotApp.Application.Inventory.Models.Results;
using BrewBotApp.Application.Inventory.Waste;

namespace BrewBotApp.Application.Tests.Inventory;

public sealed class InventoryWasteDecisionTests
{
    private static readonly Guid canonicalId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid package1 = Guid.Parse("aaaaaaaa-0000-0000-0000-000000000001");
    private static readonly Guid package2 = Guid.Parse("aaaaaaaa-0000-0000-0000-000000000002");
    private static readonly Guid planA = Guid.Parse("bbbbbbbb-0000-0000-0000-000000000001");
    private static readonly Guid planB = Guid.Parse("bbbbbbbb-0000-0000-0000-000000000002");
    private static readonly Guid planC = Guid.Parse("bbbbbbbb-0000-0000-0000-000000000003");
    private static readonly Guid planD = Guid.Parse("bbbbbbbb-0000-0000-0000-000000000004");

    [Fact]
    public void Six_acceptance_cases_on_100g_with_60g_pinned_produce_exact_outcomes()
    {
        InventoryReservationShortfallCalculator.PoolPackageBalance[] pool = [new(package1, 100m)];
        InventoryReservationShortfallCalculator.ActiveReservationSnapshot[] reservations =
        [
            new(planA, package1, canonicalId, 60m, "g"),
        ];

        // 1. Requested(30 g) commits 70 g without a warning
        var req30 = Evaluate(
            package1,
            canonicalId,
            "g",
            100m,
            30m,
            InventoryWasteIntent.Requested,
            pool,
            reservations
        );
        Assert.Equal(RecordInventoryWasteStatus.Committed, req30.Status);
        Assert.Equal(70m, req30.RemainingAmount);
        Assert.Null(req30.MissingPhysicalAmount);
        Assert.Empty(req30.Shortfalls);

        // 2. Requested(40 g) commits 60 g at exact coverage
        var req40 = Evaluate(
            package1,
            canonicalId,
            "g",
            100m,
            40m,
            InventoryWasteIntent.Requested,
            pool,
            reservations
        );
        Assert.Equal(RecordInventoryWasteStatus.Committed, req40.Status);
        Assert.Equal(60m, req40.RemainingAmount);
        Assert.Null(req40.MissingPhysicalAmount);
        Assert.Empty(req40.Shortfalls);

        // 3. Requested(50 g) returns ConfirmationRequired with 10 g shortage for plan A
        var req50 = Evaluate(
            package1,
            canonicalId,
            "g",
            100m,
            50m,
            InventoryWasteIntent.Requested,
            pool,
            reservations
        );
        Assert.Equal(RecordInventoryWasteStatus.ConfirmationRequired, req50.Status);
        Assert.Null(req50.RemainingAmount);
        Assert.Null(req50.MissingPhysicalAmount);
        var req50Shortfall = Assert.Single(req50.Shortfalls);
        Assert.Equal(InventoryBalanceShortfallScope.Package, req50Shortfall.Scope);
        Assert.Equal(10m, req50Shortfall.MissingAmount);
        Assert.Equal([planA], req50Shortfall.BrewPlanIds);

        // 4. AlreadyDiscarded(50 g) commits 50 g and returns 10 g shortage for plan A
        var disc50 = Evaluate(
            package1,
            canonicalId,
            "g",
            100m,
            50m,
            InventoryWasteIntent.AlreadyDiscarded,
            pool,
            reservations
        );
        Assert.Equal(RecordInventoryWasteStatus.Committed, disc50.Status);
        Assert.Equal(50m, disc50.RemainingAmount);
        Assert.Null(disc50.MissingPhysicalAmount);
        var disc50Shortfall = Assert.Single(disc50.Shortfalls);
        Assert.Equal(InventoryBalanceShortfallScope.Package, disc50Shortfall.Scope);
        Assert.Equal(10m, disc50Shortfall.MissingAmount);
        Assert.Equal([planA], disc50Shortfall.BrewPlanIds);

        // 5. AlreadyDiscarded(110 g) reports physical shortage of 10 g with empty shortfalls
        var disc110 = Evaluate(
            package1,
            canonicalId,
            "g",
            100m,
            110m,
            InventoryWasteIntent.AlreadyDiscarded,
            pool,
            reservations
        );
        Assert.Equal(RecordInventoryWasteStatus.InsufficientPhysicalStock, disc110.Status);
        Assert.Null(disc110.RemainingAmount);
        Assert.Equal(10m, disc110.MissingPhysicalAmount);
        Assert.Empty(disc110.Shortfalls);

        // 6. Requested(110 g) reports physical insufficiency before reserve shortage
        var req110 = Evaluate(
            package1,
            canonicalId,
            "g",
            100m,
            110m,
            InventoryWasteIntent.Requested,
            pool,
            reservations
        );
        Assert.Equal(RecordInventoryWasteStatus.InsufficientPhysicalStock, req110.Status);
        Assert.Null(req110.RemainingAmount);
        Assert.Equal(10m, req110.MissingPhysicalAmount);
        Assert.Empty(req110.Shortfalls);
    }

    [Fact]
    public void Shared_pool_20g_from_P1_creates_10g_pooled_shortage_for_plans_B_and_C()
    {
        // P1: 100 g (40 g pinned -> 60 g free); P2: 70 g (30 g pinned -> 40 g free); total free = 100 g.
        // Unbound plans B (60 g) and C (30 g) -> demand = 90 g.
        // Taking 20 g from P1 leaves 80 g free -> 10 g CanonicalPool shortage covering B and C.
        InventoryReservationShortfallCalculator.PoolPackageBalance[] pool =
        [
            new(package1, 100m),
            new(package2, 70m),
        ];
        InventoryReservationShortfallCalculator.ActiveReservationSnapshot[] reservations =
        [
            new(planA, package1, canonicalId, 40m, "g"),
            new(planD, package2, canonicalId, 30m, "g"),
            new(planC, null, canonicalId, 30m, "g"),
            new(planB, null, canonicalId, 60m, "g"),
        ];
        Guid[] expectedPoolPlans = [.. new[] { planB, planC }.OrderBy(id => id)];

        var requested = Evaluate(
            package1,
            canonicalId,
            "g",
            100m,
            20m,
            InventoryWasteIntent.Requested,
            pool,
            reservations
        );
        Assert.Equal(RecordInventoryWasteStatus.ConfirmationRequired, requested.Status);
        Assert.Null(requested.RemainingAmount);
        var reqShortfall = Assert.Single(requested.Shortfalls);
        Assert.Equal(InventoryBalanceShortfallScope.CanonicalPool, reqShortfall.Scope);
        Assert.Equal(10m, reqShortfall.MissingAmount);
        Assert.Equal(expectedPoolPlans, reqShortfall.BrewPlanIds);

        var discarded = Evaluate(
            package1,
            canonicalId,
            "g",
            100m,
            20m,
            InventoryWasteIntent.AlreadyDiscarded,
            pool,
            reservations
        );
        Assert.Equal(RecordInventoryWasteStatus.Committed, discarded.Status);
        Assert.Equal(80m, discarded.RemainingAmount);
        var discShortfall = Assert.Single(discarded.Shortfalls);
        Assert.Equal(InventoryBalanceShortfallScope.CanonicalPool, discShortfall.Scope);
        Assert.Equal(10m, discShortfall.MissingAmount);
        Assert.Equal(expectedPoolPlans, discShortfall.BrewPlanIds);
    }

    [Fact]
    public void Exact_drain_to_zero_and_worsened_preexisting_deficit_behave_per_policy()
    {
        var zeroDrain = Evaluate(
            package1,
            null,
            "g",
            30m,
            30m,
            InventoryWasteIntent.Requested,
            [new(package1, 30m)],
            []
        );
        Assert.Equal(RecordInventoryWasteStatus.Committed, zeroDrain.Status);
        Assert.Equal(0m, zeroDrain.RemainingAmount);
        Assert.Null(zeroDrain.MissingPhysicalAmount);
        Assert.Empty(zeroDrain.Shortfalls);

        // Pre-existing deficit: 50 g on hand with 70 g pinned (20 g deficit) -> waste 15 g => 35 g deficit
        InventoryReservationShortfallCalculator.PoolPackageBalance[] deficitPool =
        [
            new(package1, 50m),
        ];
        InventoryReservationShortfallCalculator.ActiveReservationSnapshot[] deficitRes =
        [
            new(planA, package1, canonicalId, 70m, "g"),
        ];

        var reqDeficit = Evaluate(
            package1,
            canonicalId,
            "g",
            50m,
            15m,
            InventoryWasteIntent.Requested,
            deficitPool,
            deficitRes
        );
        Assert.Equal(RecordInventoryWasteStatus.ConfirmationRequired, reqDeficit.Status);
        var reqShortfall = Assert.Single(reqDeficit.Shortfalls);
        Assert.Equal(35m, reqShortfall.MissingAmount);

        var discDeficit = Evaluate(
            package1,
            canonicalId,
            "g",
            50m,
            15m,
            InventoryWasteIntent.AlreadyDiscarded,
            deficitPool,
            deficitRes
        );
        Assert.Equal(RecordInventoryWasteStatus.Committed, discDeficit.Status);
        Assert.Equal(35m, discDeficit.RemainingAmount);
        var discShortfall = Assert.Single(discDeficit.Shortfalls);
        Assert.Equal(35m, discShortfall.MissingAmount);
    }

    [Fact]
    public void Decision_helpers_enforce_bounds_and_reject_invalid_inputs()
    {
        Assert.False(
            InventoryWasteDecision.TryCheckPhysicalStock(
                20m,
                25m,
                out var remainingInsufficient,
                out var missing
            )
        );
        Assert.Equal(0m, remainingInsufficient);
        Assert.Equal(5m, missing);

        Assert.True(
            InventoryWasteDecision.TryCheckPhysicalStock(
                20m,
                20m,
                out var remainingExact,
                out var missingZero
            )
        );
        Assert.Equal(0m, remainingExact);
        Assert.Equal(0m, missingZero);

        InventoryBalanceShortfall[] nonEmptyShortfalls =
        [
            new(InventoryBalanceShortfallScope.Package, 10m, [planA]),
        ];

        Assert.Equal(
            RecordInventoryWasteStatus.Committed,
            InventoryWasteDecision.DecidePostPhysicalStatus(InventoryWasteIntent.Requested, [])
        );
        Assert.Equal(
            RecordInventoryWasteStatus.ConfirmationRequired,
            InventoryWasteDecision.DecidePostPhysicalStatus(
                InventoryWasteIntent.Requested,
                nonEmptyShortfalls
            )
        );
        Assert.Equal(
            RecordInventoryWasteStatus.Committed,
            InventoryWasteDecision.DecidePostPhysicalStatus(
                InventoryWasteIntent.AlreadyDiscarded,
                nonEmptyShortfalls
            )
        );

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            InventoryWasteDecision.DecidePostPhysicalStatus((InventoryWasteIntent)0, [])
        );
        Assert.Throws<ArgumentNullException>(() =>
            InventoryWasteDecision.DecidePostPhysicalStatus(InventoryWasteIntent.Requested, null!)
        );
    }

    private static WasteEvaluation Evaluate(
        Guid packageId,
        Guid? canonicalIngredientId,
        string unit,
        decimal previousAmount,
        decimal requestedAmount,
        InventoryWasteIntent intent,
        IReadOnlyList<InventoryReservationShortfallCalculator.PoolPackageBalance> poolPackages,
        IReadOnlyList<InventoryReservationShortfallCalculator.ActiveReservationSnapshot> reservations
    )
    {
        if (
            !InventoryWasteDecision.TryCheckPhysicalStock(
                previousAmount,
                requestedAmount,
                out var remainingAmount,
                out var missingPhysicalAmount
            )
        )
        {
            return new(
                RecordInventoryWasteStatus.InsufficientPhysicalStock,
                null,
                missingPhysicalAmount,
                []
            );
        }

        var shortfalls = InventoryReservationShortfallCalculator.Calculate(
            packageId,
            canonicalIngredientId,
            unit,
            previousAmount,
            remainingAmount,
            poolPackages,
            reservations
        );
        var status = InventoryWasteDecision.DecidePostPhysicalStatus(intent, shortfalls);
        return new(
            status,
            status == RecordInventoryWasteStatus.Committed ? remainingAmount : null,
            null,
            shortfalls
        );
    }

    private sealed record WasteEvaluation(
        RecordInventoryWasteStatus Status,
        decimal? RemainingAmount,
        decimal? MissingPhysicalAmount,
        IReadOnlyList<InventoryBalanceShortfall> Shortfalls
    );
}
