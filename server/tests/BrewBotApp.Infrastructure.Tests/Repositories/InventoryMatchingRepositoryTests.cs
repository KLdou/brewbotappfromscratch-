using BrewBotApp.Application.Canonical;
using BrewBotApp.Application.Common.Identity;
using BrewBotApp.Application.Inventory.Matching;
using BrewBotApp.Application.Inventory.Models.Queries;
using BrewBotApp.BrewingCalculations.Recipes;
using BrewBotApp.Infrastructure.Persistence.Models.Dictionary;
using BrewBotApp.Infrastructure.Persistence.Models.Identity;
using BrewBotApp.Infrastructure.Persistence.Models.Inventory;
using BrewBotApp.Infrastructure.Repositories;

namespace BrewBotApp.Infrastructure.Tests.Repositories;

public sealed class InventoryMatchingRepositoryTests
{
    private readonly RepositoryTestUnitOfWork uow = new();
    private readonly InventoryMatchingRepository repository;
    private readonly Guid ownerA = Guid.NewGuid();
    private readonly Guid ownerB = Guid.NewGuid();

    public InventoryMatchingRepositoryTests()
    {
        this.repository = new InventoryMatchingRepository(this.uow);
    }

    [Fact]
    public async Task Boundary_guards_reject_cancelled_or_invalid_inputs()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        var canonicalId = Guid.NewGuid();
        var asOf = new DateOnly(2026, 12, 6);

        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            this.repository.GetOwnerTimeZoneAsync(this.ownerA, cts.Token)
        );
        await Assert.ThrowsAsync<ArgumentException>(() =>
            this.repository.GetOwnerTimeZoneAsync(Guid.Empty)
        );
        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            this.repository.GetCanonicalIngredientAsync(canonicalId, cts.Token)
        );
        await Assert.ThrowsAsync<ArgumentException>(() =>
            this.repository.GetCanonicalIngredientAsync(Guid.Empty)
        );
        await Assert.ThrowsAsync<ArgumentException>(() =>
            this.repository.ListCanonicalPackagesAsync(Guid.Empty, canonicalId, "g")
        );
        await Assert.ThrowsAsync<ArgumentException>(() =>
            this.repository.ListCanonicalPackagesAsync(this.ownerA, Guid.Empty, "g")
        );
        await Assert.ThrowsAsync<ArgumentException>(() =>
            this.repository.ListOtherActiveCanonicalPackagesAsync(
                Guid.Empty,
                "Malt",
                canonicalId,
                "g",
                asOf
            )
        );
        await Assert.ThrowsAsync<ArgumentException>(() =>
            this.repository.ListActiveReservationsForCanonicalsAsync(
                Guid.Empty,
                [canonicalId],
                [],
                "g",
                asOf
            )
        );
        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            this.repository.ListCanonicalTagsAsync([canonicalId], cts.Token)
        );
    }

    [Fact]
    public async Task Queries_isolate_owners_exclude_inactive_expired_empty_archived_and_join_tags()
    {
        var now = new DateTimeOffset(2026, 12, 6, 12, 0, 0, TimeSpan.Zero);
        var asOf = new DateOnly(2026, 12, 6);

        var target = CreateCanonical(Guid.NewGuid(), null, "Malt", "Pilsner", isActive: true, now);
        var activeSub = CreateCanonical(
            Guid.NewGuid(),
            target.Id,
            "Malt",
            "Bohemian Pilsner",
            isActive: true,
            now
        );
        var inactiveSub = CreateCanonical(
            Guid.NewGuid(),
            target.Id,
            "Malt",
            "Discontinued Pilsner",
            isActive: false,
            now
        );
        var hopCanonical = CreateCanonical(
            Guid.NewGuid(),
            null,
            "Hop",
            "Saaz",
            isActive: true,
            now
        );

        this.uow.RegisterTable([target, activeSub, inactiveSub, hopCanonical]);

        var targetPkg = CreateItem(
            Guid.NewGuid(),
            this.ownerA,
            target,
            500m,
            "g",
            bestBefore: asOf.AddDays(-1)
        );
        var targetMlPkg = CreateItem(Guid.NewGuid(), this.ownerA, target, 100m, "ml");
        var subActivePkg = CreateItem(
            Guid.NewGuid(),
            this.ownerA,
            activeSub,
            300m,
            "g",
            bestBefore: asOf
        );
        var subExpiredPkg = CreateItem(
            Guid.NewGuid(),
            this.ownerA,
            activeSub,
            300m,
            "g",
            bestBefore: asOf.AddDays(-1)
        );
        var subInactiveCanonicalPkg = CreateItem(
            Guid.NewGuid(),
            this.ownerA,
            inactiveSub,
            300m,
            "g"
        );
        var subArchivedPkg = CreateItem(
            Guid.NewGuid(),
            this.ownerA,
            activeSub,
            300m,
            "g",
            archivedAt: now
        );
        var subZeroPkg = CreateItem(Guid.NewGuid(), this.ownerA, activeSub, 0m, "g");
        var hopPkg = CreateItem(Guid.NewGuid(), this.ownerA, hopCanonical, 100m, "g");
        var foreignPkg = CreateItem(Guid.NewGuid(), this.ownerB, activeSub, 900m, "g");

        this.uow.RegisterTable([
            targetPkg,
            targetMlPkg,
            subActivePkg,
            subExpiredPkg,
            subInactiveCanonicalPkg,
            subArchivedPkg,
            subZeroPkg,
            hopPkg,
            foreignPkg,
        ]);

        var resPinned = new InventoryReservationRow
        {
            Id = Guid.NewGuid(),
            UserId = this.ownerA,
            BrewPlanId = Guid.NewGuid(),
            PlanRevisionId = Guid.NewGuid(),
            PlanIngredientId = Guid.NewGuid(),
            InventoryItemId = targetPkg.Id,
            CanonicalIngredientId = target.Id,
            RequiredAmount = 200m,
            RequiredUnit = "g",
            FulfilledAmount = 0m,
            ReservedAmount = 200m,
            Status = "Active",
            CreatedAt = now,
            UpdatedAt = now,
            ConcurrencyVersion = 1,
        };
        var resUnbound = new InventoryReservationRow
        {
            Id = Guid.NewGuid(),
            UserId = this.ownerA,
            BrewPlanId = Guid.NewGuid(),
            PlanRevisionId = Guid.NewGuid(),
            PlanIngredientId = Guid.NewGuid(),
            InventoryItemId = null,
            CanonicalIngredientId = activeSub.Id,
            RequiredAmount = 100m,
            RequiredUnit = "g",
            FulfilledAmount = 0m,
            ReservedAmount = 100m,
            Status = "Active",
            CreatedAt = now,
            UpdatedAt = now,
            ConcurrencyVersion = 1,
        };
        var resFulfilled = new InventoryReservationRow
        {
            Id = Guid.NewGuid(),
            UserId = this.ownerA,
            BrewPlanId = Guid.NewGuid(),
            PlanRevisionId = Guid.NewGuid(),
            PlanIngredientId = Guid.NewGuid(),
            InventoryItemId = subActivePkg.Id,
            CanonicalIngredientId = activeSub.Id,
            RequiredAmount = 100m,
            RequiredUnit = "g",
            FulfilledAmount = 100m,
            ReservedAmount = 0m,
            Status = "Fulfilled",
            CreatedAt = now,
            UpdatedAt = now,
            ConcurrencyVersion = 1,
        };
        var resForeign = new InventoryReservationRow
        {
            Id = Guid.NewGuid(),
            UserId = this.ownerB,
            BrewPlanId = Guid.NewGuid(),
            PlanRevisionId = Guid.NewGuid(),
            PlanIngredientId = Guid.NewGuid(),
            InventoryItemId = null,
            CanonicalIngredientId = target.Id,
            RequiredAmount = 500m,
            RequiredUnit = "g",
            FulfilledAmount = 0m,
            ReservedAmount = 500m,
            Status = "Active",
            CreatedAt = now,
            UpdatedAt = now,
            ConcurrencyVersion = 1,
        };

        this.uow.RegisterTable([resPinned, resUnbound, resFulfilled, resForeign]);

        var tag = new IngredientTagRow
        {
            Id = Guid.NewGuid(),
            Key = "base_malt",
            Name = "Base Malt",
            CreatedAt = now,
            UpdatedAt = now,
            ConcurrencyVersion = 1,
        };
        this.uow.RegisterTable([tag]);
        this.uow.RegisterTable([
            new CanonicalIngredientTagRow
            {
                CanonicalIngredientId = target.Id,
                TagId = tag.Id,
                CreatedAt = now,
                IngredientTag = tag,
            },
            new CanonicalIngredientTagRow
            {
                CanonicalIngredientId = activeSub.Id,
                TagId = tag.Id,
                CreatedAt = now,
                IngredientTag = tag,
            },
        ]);

        var canonicalInfo = await this.repository.GetCanonicalIngredientAsync(target.Id);
        Assert.NotNull(canonicalInfo);
        Assert.Equal("Pilsner", canonicalInfo!.Name);

        var samePkgs = await this.repository.ListCanonicalPackagesAsync(
            this.ownerA,
            target.Id,
            "g"
        );
        Assert.Equal(targetPkg.Id, Assert.Single(samePkgs).Details.Package.Id);

        var otherPkgs = await this.repository.ListOtherActiveCanonicalPackagesAsync(
            this.ownerA,
            "Malt",
            target.Id,
            "g",
            asOf
        );
        Assert.Equal(subActivePkg.Id, Assert.Single(otherPkgs).Details.Package.Id);

        var reservations = await this.repository.ListActiveReservationsForCanonicalsAsync(
            this.ownerA,
            [target.Id, activeSub.Id],
            [targetPkg.Id, subActivePkg.Id],
            "g",
            asOf
        );
        Assert.Equal(2, reservations.Count);

        var emptyReservations = await this.repository.ListActiveReservationsForCanonicalsAsync(
            this.ownerA,
            [],
            [],
            "g",
            asOf
        );
        Assert.Empty(emptyReservations);

        var tags = await this.repository.ListCanonicalTagsAsync([target.Id, activeSub.Id]);
        Assert.Equal(2, tags.Count);
        Assert.All(tags, t => Assert.Equal("base_malt", t.TagKey));
        Assert.Empty(await this.repository.ListCanonicalTagsAsync([]));
    }

    [Fact]
    public async Task ListActiveReservationsForCanonicalsAsync_includes_pinned_on_zero_stock_non_archived_packages_and_excludes_archived_and_foreign()
    {
        var now = new DateTimeOffset(2026, 12, 23, 0, 0, 0, TimeSpan.Zero);
        var canonical = CreateCanonical(Guid.NewGuid(), null, "Hop", "Cascade", true, now);
        var positivePkgId = Guid.NewGuid();
        var zeroStockPkgId = Guid.NewGuid();
        var archivedPkgId = Guid.NewGuid();
        var foreignZeroPkgId = Guid.NewGuid();

        this.uow.RegisterTable([
            CreateItem(positivePkgId, this.ownerA, canonical, 100m, "g"),
            CreateItem(zeroStockPkgId, this.ownerA, canonical, 0m, "g"),
            CreateItem(archivedPkgId, this.ownerA, canonical, 0m, "g", archivedAt: now),
            CreateItem(foreignZeroPkgId, this.ownerB, canonical, 0m, "g"),
        ]);

        this.uow.RegisterTable([
            new InventoryReservationRow
            {
                Id = Guid.NewGuid(),
                UserId = this.ownerA,
                BrewPlanId = Guid.NewGuid(),
                PlanIngredientId = Guid.NewGuid(),
                InventoryItemId = zeroStockPkgId,
                CanonicalIngredientId = canonical.Id,
                RequiredAmount = 40m,
                ReservedAmount = 40m,
                RequiredUnit = "g",
                Status = "Active",
                CreatedAt = now,
                UpdatedAt = now,
            },
            new InventoryReservationRow
            {
                Id = Guid.NewGuid(),
                UserId = this.ownerA,
                BrewPlanId = Guid.NewGuid(),
                PlanIngredientId = Guid.NewGuid(),
                InventoryItemId = zeroStockPkgId,
                CanonicalIngredientId = null,
                RequiredAmount = 15m,
                ReservedAmount = 15m,
                RequiredUnit = "g",
                Status = "Active",
                CreatedAt = now,
                UpdatedAt = now,
            },
            new InventoryReservationRow
            {
                Id = Guid.NewGuid(),
                UserId = this.ownerA,
                BrewPlanId = Guid.NewGuid(),
                PlanIngredientId = Guid.NewGuid(),
                InventoryItemId = archivedPkgId,
                CanonicalIngredientId = canonical.Id,
                RequiredAmount = 99m,
                ReservedAmount = 99m,
                RequiredUnit = "g",
                Status = "Active",
                CreatedAt = now,
                UpdatedAt = now,
            },
            new InventoryReservationRow
            {
                Id = Guid.NewGuid(),
                UserId = this.ownerB,
                BrewPlanId = Guid.NewGuid(),
                PlanIngredientId = Guid.NewGuid(),
                InventoryItemId = foreignZeroPkgId,
                CanonicalIngredientId = canonical.Id,
                RequiredAmount = 77m,
                ReservedAmount = 77m,
                RequiredUnit = "g",
                Status = "Active",
                CreatedAt = now,
                UpdatedAt = now,
            },
        ]);

        var candidates = await this.repository.ListCanonicalPackagesAsync(
            this.ownerA,
            canonical.Id,
            "g"
        );
        Assert.Equal([positivePkgId], candidates.Select(c => c.Details.Package.Id).ToArray());

        var reservations = await this.repository.ListActiveReservationsForCanonicalsAsync(
            this.ownerA,
            [canonical.Id],
            [positivePkgId],
            "g",
            new DateOnly(2026, 12, 23)
        );
        Assert.Equal(2, reservations.Count);
        Assert.All(reservations, r => Assert.Equal(zeroStockPkgId, r.InventoryItemId));
        Assert.All(reservations, r => Assert.Equal(canonical.Id, r.CanonicalIngredientId));
        Assert.Equal(55m, reservations.Sum(r => r.ReservedAmount));
    }

    [Theory]
    [InlineData(50, true)]
    [InlineData(50, false)]
    [InlineData(0, true)]
    [InlineData(0, false)]
    public async Task MatchPackagesAsync_excludes_expired_pinned_reservations_from_usable_pool_for_same_and_substitute_groups(
        decimal expiredAmount,
        bool includeCanonicalIdOnReservation
    )
    {
        var now = new DateTimeOffset(2026, 12, 10, 12, 0, 0, TimeSpan.Zero);
        // Deliberately different from TimeProvider UTC date to prove asOfDate governs expiry.
        var asOfDate = new DateOnly(2026, 12, 23);
        var yesterday = asOfDate.AddDays(-1);

        var parent = CreateCanonical(Guid.NewGuid(), null, "Hop", "Citrus Hops", true, now);
        var target = CreateCanonical(Guid.NewGuid(), parent.Id, "Hop", "Cascade", true, now);
        var sub = CreateCanonical(Guid.NewGuid(), parent.Id, "Hop", "Centennial", true, now);

        var targetUsableB = Guid.NewGuid();
        var targetExpiredA = Guid.NewGuid();
        var subUsableB = Guid.NewGuid();
        var subExpiredA = Guid.NewGuid();

        this.uow.RegisterTable([parent, target, sub]);
        this.uow.RegisterTable([
            CreateItem(targetUsableB, this.ownerA, target, 100m, "g", bestBefore: asOfDate),
            CreateItem(
                targetExpiredA,
                this.ownerA,
                target,
                expiredAmount,
                "g",
                bestBefore: yesterday
            ),
            CreateItem(subUsableB, this.ownerA, sub, 100m, "g", bestBefore: asOfDate),
            CreateItem(subExpiredA, this.ownerA, sub, expiredAmount, "g", bestBefore: yesterday),
        ]);
        this.uow.RegisterTable([
            new InventoryReservationRow
            {
                Id = Guid.NewGuid(),
                UserId = this.ownerA,
                BrewPlanId = Guid.NewGuid(),
                PlanIngredientId = Guid.NewGuid(),
                InventoryItemId = targetExpiredA,
                CanonicalIngredientId = includeCanonicalIdOnReservation ? target.Id : null,
                RequiredAmount = 60m,
                ReservedAmount = 60m,
                RequiredUnit = "g",
                Status = "Active",
                CreatedAt = now,
                UpdatedAt = now,
            },
            new InventoryReservationRow
            {
                Id = Guid.NewGuid(),
                UserId = this.ownerA,
                BrewPlanId = Guid.NewGuid(),
                PlanIngredientId = Guid.NewGuid(),
                InventoryItemId = subExpiredA,
                CanonicalIngredientId = includeCanonicalIdOnReservation ? sub.Id : null,
                RequiredAmount = 60m,
                ReservedAmount = 60m,
                RequiredUnit = "g",
                Status = "Active",
                CreatedAt = now,
                UpdatedAt = now,
            },
        ]);
        this.uow.RegisterTable<CanonicalIngredientTagRow>([]);
        this.uow.RegisterTable<IngredientTagRow>([]);

        var queries = new InventoryMatchingQueries(
            this.repository,
            new StubCanonicalHierarchyRepository([
                new CanonicalHierarchyNode(parent.Id, null, "Hop", parent.Name),
                new CanonicalHierarchyNode(target.Id, parent.Id, "Hop", target.Name),
                new CanonicalHierarchyNode(sub.Id, parent.Id, "Hop", sub.Name),
            ]),
            new BrewRecipeAndBatchCalculator(),
            new QueryAccessService(new StubActorContext(this.ownerA)),
            new StubTimeProvider(now)
        );

        var result = await queries.MatchPackagesAsync(
            new InventoryPackageMatchQuery(
                target.Id,
                50m,
                "g",
                AsOfDate: asOfDate,
                IncludeSubstitutes: true
            )
        );

        Assert.True(result.IsSuccess, $"Unexpected error: {result.Error}");
        Assert.Equal(100m, result.Value!.SameCanonicalUsablePhysicalAmount);
        Assert.Equal(0m, result.Value.SameCanonicalReservedAmount);
        Assert.Equal(100m, result.Value.SameCanonicalFreeUsableAmount);
        Assert.Equal(
            [targetUsableB],
            result.Value.SameCanonicalPackages.Select(c => c.Package.Package.Id).ToArray()
        );

        var subGroup = Assert.Single(result.Value.Substitutes);
        Assert.Equal(sub.Id, subGroup.CanonicalIngredientId);
        Assert.Equal(100m, subGroup.TotalUsablePhysicalAmount);
        Assert.Equal(0m, subGroup.TotalReservedAmount);
        Assert.Equal(100m, subGroup.FreeUsableAmount);
        Assert.Equal([subUsableB], subGroup.Packages.Select(c => c.Package.Package.Id).ToArray());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task MatchPackagesAsync_includes_pinned_on_zero_stock_package_expiring_today_without_listing_as_candidate(
        bool includeCanonicalIdOnReservation
    )
    {
        var now = new DateTimeOffset(2026, 12, 10, 12, 0, 0, TimeSpan.Zero);
        var asOfDate = new DateOnly(2026, 12, 23);

        var parent = CreateCanonical(Guid.NewGuid(), null, "Hop", "Citrus Hops", true, now);
        var target = CreateCanonical(Guid.NewGuid(), parent.Id, "Hop", "Cascade", true, now);
        var sub = CreateCanonical(Guid.NewGuid(), parent.Id, "Hop", "Centennial", true, now);

        var targetUsableB = Guid.NewGuid();
        var targetZeroTodayA = Guid.NewGuid();
        var subUsableB = Guid.NewGuid();
        var subZeroTodayA = Guid.NewGuid();

        this.uow.RegisterTable([parent, target, sub]);
        this.uow.RegisterTable([
            CreateItem(targetUsableB, this.ownerA, target, 100m, "g"),
            CreateItem(targetZeroTodayA, this.ownerA, target, 0m, "g", bestBefore: asOfDate),
            CreateItem(subUsableB, this.ownerA, sub, 100m, "g"),
            CreateItem(subZeroTodayA, this.ownerA, sub, 0m, "g", bestBefore: asOfDate),
        ]);
        this.uow.RegisterTable([
            new InventoryReservationRow
            {
                Id = Guid.NewGuid(),
                UserId = this.ownerA,
                BrewPlanId = Guid.NewGuid(),
                PlanIngredientId = Guid.NewGuid(),
                InventoryItemId = targetZeroTodayA,
                CanonicalIngredientId = includeCanonicalIdOnReservation ? target.Id : null,
                RequiredAmount = 60m,
                ReservedAmount = 60m,
                RequiredUnit = "g",
                Status = "Active",
                CreatedAt = now,
                UpdatedAt = now,
            },
            new InventoryReservationRow
            {
                Id = Guid.NewGuid(),
                UserId = this.ownerA,
                BrewPlanId = Guid.NewGuid(),
                PlanIngredientId = Guid.NewGuid(),
                InventoryItemId = subZeroTodayA,
                CanonicalIngredientId = includeCanonicalIdOnReservation ? sub.Id : null,
                RequiredAmount = 60m,
                ReservedAmount = 60m,
                RequiredUnit = "g",
                Status = "Active",
                CreatedAt = now,
                UpdatedAt = now,
            },
        ]);
        this.uow.RegisterTable<CanonicalIngredientTagRow>([]);
        this.uow.RegisterTable<IngredientTagRow>([]);

        var queries = new InventoryMatchingQueries(
            this.repository,
            new StubCanonicalHierarchyRepository([
                new CanonicalHierarchyNode(parent.Id, null, "Hop", parent.Name),
                new CanonicalHierarchyNode(target.Id, parent.Id, "Hop", target.Name),
                new CanonicalHierarchyNode(sub.Id, parent.Id, "Hop", sub.Name),
            ]),
            new BrewRecipeAndBatchCalculator(),
            new QueryAccessService(new StubActorContext(this.ownerA)),
            new StubTimeProvider(now)
        );

        var result = await queries.MatchPackagesAsync(
            new InventoryPackageMatchQuery(
                target.Id,
                50m,
                "g",
                AsOfDate: asOfDate,
                IncludeSubstitutes: true
            )
        );

        Assert.True(result.IsSuccess, $"Unexpected error: {result.Error}");
        Assert.Equal(60m, result.Value!.SameCanonicalReservedAmount);
        Assert.Equal(40m, result.Value.SameCanonicalFreeUsableAmount);
        Assert.Equal(
            [targetUsableB],
            result.Value.SameCanonicalPackages.Select(c => c.Package.Package.Id).ToArray()
        );

        var subGroup = Assert.Single(result.Value.Substitutes);
        Assert.Equal(60m, subGroup.TotalReservedAmount);
        Assert.Equal(40m, subGroup.FreeUsableAmount);
        Assert.Equal([subUsableB], subGroup.Packages.Select(c => c.Package.Package.Id).ToArray());
    }

    [Fact]
    public async Task MatchPackagesAsync_attributes_pinned_reservation_exclusively_to_actual_package_canonical_without_cross_group_or_leak()
    {
        var now = new DateTimeOffset(2026, 12, 23, 0, 0, 0, TimeSpan.Zero);
        var asOfDate = new DateOnly(2026, 12, 23);

        var parent = CreateCanonical(Guid.NewGuid(), null, "Hop", "Citrus Hops", true, now);
        var target = CreateCanonical(Guid.NewGuid(), parent.Id, "Hop", "Cascade", true, now);
        var sub1 = CreateCanonical(Guid.NewGuid(), parent.Id, "Hop", "Centennial", true, now);
        var sub2 = CreateCanonical(Guid.NewGuid(), parent.Id, "Hop", "Chinook", true, now);

        var sub1Pkg = Guid.NewGuid();
        var sub2Pkg = Guid.NewGuid();

        this.uow.RegisterTable([parent, target, sub1, sub2]);
        this.uow.RegisterTable([
            CreateItem(sub1Pkg, this.ownerA, sub1, 100m, "g"),
            CreateItem(sub2Pkg, this.ownerA, sub2, 100m, "g"),
        ]);
        this.uow.RegisterTable([
            // Pinned to sub1Pkg (actual canonical = sub1) with mismatched CanonicalIngredientId = sub2.Id:
            // must be counted ONLY in sub1's pool, never duplicated into sub2 via OR.
            new InventoryReservationRow
            {
                Id = Guid.NewGuid(),
                UserId = this.ownerA,
                BrewPlanId = Guid.NewGuid(),
                PlanIngredientId = Guid.NewGuid(),
                InventoryItemId = sub1Pkg,
                CanonicalIngredientId = sub2.Id,
                RequiredAmount = 60m,
                ReservedAmount = 60m,
                RequiredUnit = "g",
                Status = "Active",
                CreatedAt = now,
                UpdatedAt = now,
            },
        ]);
        this.uow.RegisterTable<CanonicalIngredientTagRow>([]);
        this.uow.RegisterTable<IngredientTagRow>([]);

        var queries = new InventoryMatchingQueries(
            this.repository,
            new StubCanonicalHierarchyRepository([
                new CanonicalHierarchyNode(parent.Id, null, "Hop", parent.Name),
                new CanonicalHierarchyNode(target.Id, parent.Id, "Hop", target.Name),
                new CanonicalHierarchyNode(sub1.Id, parent.Id, "Hop", sub1.Name),
                new CanonicalHierarchyNode(sub2.Id, parent.Id, "Hop", sub2.Name),
            ]),
            new BrewRecipeAndBatchCalculator(),
            new QueryAccessService(new StubActorContext(this.ownerA)),
            new StubTimeProvider(now)
        );

        var result = await queries.MatchPackagesAsync(
            new InventoryPackageMatchQuery(
                target.Id,
                50m,
                "g",
                AsOfDate: asOfDate,
                IncludeSubstitutes: true
            )
        );

        Assert.True(result.IsSuccess, $"Unexpected error: {result.Error}");
        var group1 = Assert.Single(
            result.Value!.Substitutes,
            g => g.CanonicalIngredientId == sub1.Id
        );
        var group2 = Assert.Single(
            result.Value.Substitutes,
            g => g.CanonicalIngredientId == sub2.Id
        );
        Assert.Equal(60m, group1.TotalReservedAmount);
        Assert.Equal(40m, group1.FreeUsableAmount);
        Assert.Equal(0m, group2.TotalReservedAmount);
        Assert.Equal(100m, group2.FreeUsableAmount);
    }

    private sealed class StubActorContext(Guid userId) : IApplicationActorContext
    {
        public Guid UserId => userId;

        public bool CanMutateDomain => false;
    }

    private sealed class StubTimeProvider(DateTimeOffset utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => utcNow;
    }

    private sealed class StubCanonicalHierarchyRepository(
        IReadOnlyList<CanonicalHierarchyNode> nodes
    ) : ICanonicalHierarchyRepository
    {
        public Task<IReadOnlyList<CanonicalHierarchyNode>> ListNodesAsync(
            IReadOnlyCollection<string> kinds,
            CancellationToken cancellationToken = default
        ) => Task.FromResult(nodes);
    }

    private static CanonicalIngredientRow CreateCanonical(
        Guid id,
        Guid? parentId,
        string kind,
        string name,
        bool isActive,
        DateTimeOffset now
    ) =>
        new()
        {
            Id = id,
            ParentId = parentId,
            CanonicalKey = $"test.{id:N}",
            Kind = kind,
            Name = name,
            Aliases = [],
            IsActive = isActive,
            DefaultStockMode = "Tracked",
            CreatedAt = now,
            UpdatedAt = now,
            ConcurrencyVersion = 1,
        };

    private static InventoryItemRow CreateItem(
        Guid id,
        Guid ownerId,
        CanonicalIngredientRow canonical,
        decimal amount,
        string unit,
        DateOnly? bestBefore = null,
        DateTimeOffset? archivedAt = null
    ) =>
        new()
        {
            Id = id,
            UserId = ownerId,
            CanonicalIngredientId = canonical.Id,
            CanonicalIngredient = canonical,
            OriginalName = canonical.Name,
            IngredientKind = canonical.Kind,
            InitialAmount = amount > 0 ? amount : 100m,
            InitialUnit = unit,
            CurrentAmount = amount,
            PackageState = "Sealed",
            BestBefore = bestBefore,
            ArchivedAt = archivedAt,
            CreatedAt = DateTimeOffset.UtcNow,
            UpdatedAt = DateTimeOffset.UtcNow,
            ConcurrencyVersion = 1,
        };
}
