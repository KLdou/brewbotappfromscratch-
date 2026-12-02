using BrewBotApp.Application.Inventory.Balances;
using BrewBotApp.Application.Inventory.Models.Results;

namespace BrewBotApp.Application.Tests.Inventory;

public sealed class InventoryReservationShortfallCalculatorTests
{
    private static readonly Guid canonicalId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid otherCanonicalId = Guid.Parse(
        "22222222-2222-2222-2222-222222222222"
    );
    private static readonly Guid package1 = Guid.Parse("aaaaaaaa-0000-0000-0000-000000000001");
    private static readonly Guid package2 = Guid.Parse("aaaaaaaa-0000-0000-0000-000000000002");
    private static readonly Guid planA = Guid.Parse("bbbbbbbb-0000-0000-0000-000000000001");
    private static readonly Guid planB = Guid.Parse("bbbbbbbb-0000-0000-0000-000000000002");
    private static readonly Guid planC = Guid.Parse("bbbbbbbb-0000-0000-0000-000000000003");
    private static readonly Guid planD = Guid.Parse("bbbbbbbb-0000-0000-0000-000000000004");

    [Fact]
    public void Recount_173_to_73_with_100g_pinned_emits_27g_package_shortfall()
    {
        var shortfalls = InventoryReservationShortfallCalculator.Calculate(
            package1,
            canonicalId,
            "g",
            173m,
            73m,
            [new InventoryReservationShortfallCalculator.PoolPackageBalance(package1, 173m)],
            [
                new InventoryReservationShortfallCalculator.ActiveReservationSnapshot(
                    planA,
                    package1,
                    canonicalId,
                    100m,
                    "g"
                ),
            ]
        );

        var shortfall = Assert.Single(shortfalls);
        Assert.Equal(InventoryBalanceShortfallScope.Package, shortfall.Scope);
        Assert.Equal(27m, shortfall.MissingAmount);
        Assert.Equal([planA], shortfall.BrewPlanIds);
    }

    [Fact]
    public void Combined_package_and_canonical_pool_shortfalls_count_second_package_free_stock_once()
    {
        var shortfalls = InventoryReservationShortfallCalculator.Calculate(
            package1,
            canonicalId,
            "g",
            173m,
            73m,
            [
                new InventoryReservationShortfallCalculator.PoolPackageBalance(package1, 173m),
                new InventoryReservationShortfallCalculator.PoolPackageBalance(package2, 80m),
            ],
            [
                new InventoryReservationShortfallCalculator.ActiveReservationSnapshot(
                    planA,
                    package1,
                    canonicalId,
                    100m,
                    "g"
                ),
                new InventoryReservationShortfallCalculator.ActiveReservationSnapshot(
                    planD,
                    package2,
                    canonicalId,
                    30m,
                    "g"
                ),
                new InventoryReservationShortfallCalculator.ActiveReservationSnapshot(
                    planC,
                    null,
                    canonicalId,
                    50m,
                    "g"
                ),
                new InventoryReservationShortfallCalculator.ActiveReservationSnapshot(
                    planB,
                    null,
                    canonicalId,
                    40m,
                    "g"
                ),
            ]
        );

        Assert.Equal(2, shortfalls.Count);
        Assert.Equal(InventoryBalanceShortfallScope.Package, shortfalls[0].Scope);
        Assert.Equal(27m, shortfalls[0].MissingAmount);
        Assert.Equal([planA], shortfalls[0].BrewPlanIds);

        Assert.Equal(InventoryBalanceShortfallScope.CanonicalPool, shortfalls[1].Scope);
        Assert.Equal(40m, shortfalls[1].MissingAmount);
        Assert.Equal(new[] { planC, planB }.OrderBy(id => id).ToArray(), shortfalls[1].BrewPlanIds);
    }

    [Fact]
    public void Multiple_pinned_plans_are_deduplicated_and_sorted_without_allocation()
    {
        var shortfalls = InventoryReservationShortfallCalculator.Calculate(
            package1,
            null,
            "g",
            173m,
            73m,
            [new InventoryReservationShortfallCalculator.PoolPackageBalance(package1, 173m)],
            [
                new InventoryReservationShortfallCalculator.ActiveReservationSnapshot(
                    planC,
                    package1,
                    null,
                    40m,
                    "g"
                ),
                new InventoryReservationShortfallCalculator.ActiveReservationSnapshot(
                    planA,
                    package1,
                    null,
                    35m,
                    "g"
                ),
                new InventoryReservationShortfallCalculator.ActiveReservationSnapshot(
                    planC,
                    package1,
                    null,
                    35m,
                    "g"
                ),
            ]
        );

        var shortfall = Assert.Single(shortfalls);
        Assert.Equal(InventoryBalanceShortfallScope.Package, shortfall.Scope);
        Assert.Equal(37m, shortfall.MissingAmount);
        Assert.Equal(new[] { planC, planA }.OrderBy(id => id).ToArray(), shortfall.BrewPlanIds);
    }

    [Fact]
    public void Exact_boundary_and_positive_corrections_emit_no_shortfall()
    {
        var atBoundary = InventoryReservationShortfallCalculator.Calculate(
            package1,
            canonicalId,
            "g",
            173m,
            100m,
            [new InventoryReservationShortfallCalculator.PoolPackageBalance(package1, 173m)],
            [
                new InventoryReservationShortfallCalculator.ActiveReservationSnapshot(
                    planA,
                    package1,
                    canonicalId,
                    100m,
                    "g"
                ),
            ]
        );
        Assert.Empty(atBoundary);

        var positiveStillShort = InventoryReservationShortfallCalculator.Calculate(
            package1,
            canonicalId,
            "g",
            50m,
            80m,
            [new InventoryReservationShortfallCalculator.PoolPackageBalance(package1, 50m)],
            [
                new InventoryReservationShortfallCalculator.ActiveReservationSnapshot(
                    planA,
                    package1,
                    canonicalId,
                    100m,
                    "g"
                ),
                new InventoryReservationShortfallCalculator.ActiveReservationSnapshot(
                    planB,
                    null,
                    canonicalId,
                    40m,
                    "g"
                ),
            ]
        );
        Assert.Empty(positiveStillShort);
    }

    [Fact]
    public void Existing_package_deficit_worsens_while_unchanged_pool_deficit_is_not_reemitted()
    {
        var shortfalls = InventoryReservationShortfallCalculator.Calculate(
            package1,
            canonicalId,
            "g",
            100m,
            80m,
            [new InventoryReservationShortfallCalculator.PoolPackageBalance(package1, 100m)],
            [
                new InventoryReservationShortfallCalculator.ActiveReservationSnapshot(
                    planA,
                    package1,
                    canonicalId,
                    120m,
                    "g"
                ),
                new InventoryReservationShortfallCalculator.ActiveReservationSnapshot(
                    planB,
                    null,
                    canonicalId,
                    50m,
                    "g"
                ),
            ]
        );

        var shortfall = Assert.Single(shortfalls);
        Assert.Equal(InventoryBalanceShortfallScope.Package, shortfall.Scope);
        Assert.Equal(40m, shortfall.MissingAmount);
        Assert.Equal([planA], shortfall.BrewPlanIds);
    }

    [Fact]
    public void Second_package_deficit_floors_at_zero_and_does_not_reduce_first_package_free_stock()
    {
        var shortfalls = InventoryReservationShortfallCalculator.Calculate(
            package1,
            canonicalId,
            "g",
            100m,
            60m,
            [
                new InventoryReservationShortfallCalculator.PoolPackageBalance(package1, 100m),
                new InventoryReservationShortfallCalculator.PoolPackageBalance(package2, 20m),
            ],
            [
                new InventoryReservationShortfallCalculator.ActiveReservationSnapshot(
                    planD,
                    package2,
                    canonicalId,
                    50m,
                    "g"
                ),
                new InventoryReservationShortfallCalculator.ActiveReservationSnapshot(
                    planB,
                    null,
                    canonicalId,
                    60m,
                    "g"
                ),
            ]
        );

        Assert.Empty(shortfalls);
    }

    [Fact]
    public void Unmapped_package_other_canonical_zero_reserved_and_wrong_unit_are_excluded()
    {
        var unmappedShortfalls = InventoryReservationShortfallCalculator.Calculate(
            package1,
            null,
            "g",
            100m,
            0m,
            [new InventoryReservationShortfallCalculator.PoolPackageBalance(package1, 100m)],
            [
                new InventoryReservationShortfallCalculator.ActiveReservationSnapshot(
                    planA,
                    package1,
                    null,
                    40m,
                    "g"
                ),
                new InventoryReservationShortfallCalculator.ActiveReservationSnapshot(
                    planB,
                    package1,
                    null,
                    0m,
                    "g"
                ),
                new InventoryReservationShortfallCalculator.ActiveReservationSnapshot(
                    planC,
                    package1,
                    null,
                    90m,
                    "ml"
                ),
                new InventoryReservationShortfallCalculator.ActiveReservationSnapshot(
                    planD,
                    null,
                    canonicalId,
                    200m,
                    "g"
                ),
            ]
        );

        var unmapped = Assert.Single(unmappedShortfalls);
        Assert.Equal(InventoryBalanceShortfallScope.Package, unmapped.Scope);
        Assert.Equal(40m, unmapped.MissingAmount);
        Assert.Equal([planA], unmapped.BrewPlanIds);

        var mappedWrongCanonical = InventoryReservationShortfallCalculator.Calculate(
            package1,
            canonicalId,
            "g",
            100m,
            0m,
            [new InventoryReservationShortfallCalculator.PoolPackageBalance(package1, 100m)],
            [
                new InventoryReservationShortfallCalculator.ActiveReservationSnapshot(
                    planD,
                    null,
                    otherCanonicalId,
                    200m,
                    "g"
                ),
            ]
        );

        Assert.Empty(mappedWrongCanonical);
    }
}
