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
                "g"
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
            "g"
        );
        Assert.Equal(2, reservations.Count);

        var emptyReservations = await this.repository.ListActiveReservationsForCanonicalsAsync(
            this.ownerA,
            [],
            [],
            "g"
        );
        Assert.Empty(emptyReservations);

        var tags = await this.repository.ListCanonicalTagsAsync([target.Id, activeSub.Id]);
        Assert.Equal(2, tags.Count);
        Assert.All(tags, t => Assert.Equal("base_malt", t.TagKey));
        Assert.Empty(await this.repository.ListCanonicalTagsAsync([]));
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
