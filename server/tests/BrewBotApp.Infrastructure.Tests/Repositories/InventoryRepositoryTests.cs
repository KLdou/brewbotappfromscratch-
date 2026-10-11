using BrewBotApp.Application.Inventory;
using BrewBotApp.Application.Inventory.Models.Filters;
using BrewBotApp.Application.Inventory.Models.Ingredients;
using BrewBotApp.Application.Inventory.Models.Results;
using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Dictionary;
using BrewBotApp.Infrastructure.Persistence.Models.Inventory;
using BrewBotApp.Infrastructure.Repositories;

namespace BrewBotApp.Infrastructure.Tests.Repositories;

public sealed class InventoryRepositoryTests
{
    private readonly RepositoryTestUnitOfWork uow = new();
    private readonly Repository<InventoryItemRow> itemRepository;
    private readonly Repository<InventoryReservationRow> reservationRepository;
    private readonly IInventoryRepository repository;

    private readonly Guid ownerA = Guid.NewGuid();
    private readonly Guid ownerB = Guid.NewGuid();

    public InventoryRepositoryTests()
    {
        this.itemRepository =
            (Repository<InventoryItemRow>)this.uow.GetRepository<InventoryItemRow>();
        this.reservationRepository =
            (Repository<InventoryReservationRow>)this.uow.GetRepository<InventoryReservationRow>();
        this.repository = new InventoryRepository(this.uow);
    }

    [Fact]
    public void Constructor_NullUnitOfWork_ThrowsArgumentNullException()
    {
        Assert.Throws<ArgumentNullException>(() => new InventoryRepository(null!));
    }

    private static InventoryItemRow CreateItem(
        Guid id,
        Guid ownerId,
        string name = "Pilsner Malt",
        string initialUnit = "g",
        decimal initialAmount = 5000m,
        decimal currentAmount = 5000m,
        string packageState = "Sealed",
        Guid? canonicalId = null,
        CanonicalIngredientRow? canonical = null,
        string? kind = "Malt",
        DateTimeOffset? createdAt = null,
        DateTimeOffset? archivedAt = null
    )
    {
        var created = createdAt ?? new DateTimeOffset(2026, 10, 10, 12, 0, 0, TimeSpan.Zero);
        return new InventoryItemRow
        {
            Id = id,
            UserId = ownerId,
            OriginalName = name,
            InitialUnit = initialUnit,
            InitialAmount = initialAmount,
            CurrentAmount = currentAmount,
            PackageState = packageState,
            IngredientKind = kind,
            CanonicalIngredientId = canonicalId,
            CanonicalIngredient = canonical,
            CreatedAt = created,
            UpdatedAt = created,
            ArchivedAt = archivedAt,
            ConcurrencyVersion = 1,
            ManufacturerName = "Weyermann",
            CountryOfOrigin = "DE",
            Form = "Whole",
            CropYear = 2025,
            AlphaAcidPercent = 4.5m,
            ColorEbc = 3.5m,
            ExtractPercent = 81.0m,
            ExtractBasis = "DryBasis",
            MoisturePercent = 4.2m,
            ConcentrationPercent = null,
            ConcentrationBasis = null,
            DensityGPerMl = null,
            GrainState = "Unmilled",
            PurchasedOn = new DateOnly(2026, 1, 15),
            OpenedOn = packageState == "Open" ? new DateOnly(2026, 2, 1) : null,
            BestBefore = new DateOnly(2027, 1, 15),
            MilledOn = null,
            StorageLocation = "Shelf A",
            Notes = "Test notes",
        };
    }

    private static InventoryReservationRow CreateReservation(
        Guid id,
        Guid ownerId,
        Guid planId,
        Guid planIngredientId,
        string status = "Active",
        Guid? itemId = null,
        Guid? canonicalId = null,
        decimal requiredAmount = 1000m,
        string requiredUnit = "g",
        decimal fulfilledAmount = 0m,
        decimal reservedAmount = 1000m,
        DateTimeOffset? createdAt = null,
        DateTimeOffset? expiresAt = null
    )
    {
        var created = createdAt ?? new DateTimeOffset(2026, 10, 10, 12, 0, 0, TimeSpan.Zero);
        return new InventoryReservationRow
        {
            Id = id,
            UserId = ownerId,
            BrewPlanId = planId,
            PlanIngredientId = planIngredientId,
            InventoryItemId = itemId,
            CanonicalIngredientId = canonicalId,
            Status = status,
            RequiredAmount = requiredAmount,
            RequiredUnit = requiredUnit,
            FulfilledAmount = fulfilledAmount,
            ReservedAmount = reservedAmount,
            ExpiresAt = expiresAt,
            CreatedAt = created,
            UpdatedAt = created,
            ConcurrencyVersion = 1,
        };
    }

    [Fact]
    public async Task ListPackagesAsync_InvalidArguments_ThrowsExpectedExceptions()
    {
        await Assert.ThrowsAsync<ArgumentException>(() =>
            this.repository.ListPackagesAsync(Guid.Empty, new InventoryPackageFilter())
        );

        await Assert.ThrowsAsync<ArgumentNullException>(() =>
            this.repository.ListPackagesAsync(this.ownerA, null!)
        );

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
            this.repository.ListPackagesAsync(this.ownerA, new InventoryPackageFilter(Offset: -1))
        );

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
            this.repository.ListPackagesAsync(this.ownerA, new InventoryPackageFilter(Limit: 0))
        );

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
            this.repository.ListPackagesAsync(this.ownerA, new InventoryPackageFilter(Limit: 201))
        );
    }

    [Fact]
    public async Task ListPackagesAsync_CancelledToken_ThrowsOperationCanceledException()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        var ex = await Assert.ThrowsAsync<OperationCanceledException>(() =>
            this.repository.ListPackagesAsync(this.ownerA, new InventoryPackageFilter(), cts.Token)
        );

        Assert.Equal(cts.Token, ex.CancellationToken);
    }

    [Fact]
    public async Task ListPackagesAsync_OwnerIsolation_ReturnsOnlyCallerPackages()
    {
        var itemA = CreateItem(Guid.NewGuid(), this.ownerA, "Owner A Item");
        var itemB = CreateItem(Guid.NewGuid(), this.ownerB, "Owner B Item");
        this.uow.RegisterTable(new[] { itemA, itemB });

        var resultsA = await this.repository.ListPackagesAsync(
            this.ownerA,
            new InventoryPackageFilter()
        );
        var resultsB = await this.repository.ListPackagesAsync(
            this.ownerB,
            new InventoryPackageFilter()
        );

        Assert.Single(resultsA);
        Assert.Equal(itemA.Id, resultsA[0].Id);
        Assert.Equal("Owner A Item", resultsA[0].OriginalName);

        Assert.Single(resultsB);
        Assert.Equal(itemB.Id, resultsB[0].Id);
        Assert.Equal("Owner B Item", resultsB[0].OriginalName);

        Assert.Equal(0, this.uow.SaveChangesCallCount);
    }

    [Fact]
    public async Task ListPackagesAsync_ArchivedFiltering_HonorsIncludeArchivedFlag()
    {
        var active = CreateItem(Guid.NewGuid(), this.ownerA, "Active Item", archivedAt: null);
        var archived = CreateItem(
            Guid.NewGuid(),
            this.ownerA,
            "Archived Item",
            archivedAt: DateTimeOffset.UtcNow
        );
        this.uow.RegisterTable(new[] { active, archived });

        var defaultList = await this.repository.ListPackagesAsync(
            this.ownerA,
            new InventoryPackageFilter(IncludeArchived: false)
        );
        var withArchivedList = await this.repository.ListPackagesAsync(
            this.ownerA,
            new InventoryPackageFilter(IncludeArchived: true)
        );

        Assert.Single(defaultList);
        Assert.Equal(active.Id, defaultList[0].Id);

        Assert.Equal(2, withArchivedList.Count);
        Assert.Contains(withArchivedList, x => x.Id == active.Id);
        Assert.Contains(withArchivedList, x => x.Id == archived.Id);
    }

    [Fact]
    public async Task ListPackagesAsync_FilterCombination_FiltersByCanonicalAndKindWithAndLogic()
    {
        var can1 = Guid.NewGuid();
        var can2 = Guid.NewGuid();

        var item1 = CreateItem(
            Guid.NewGuid(),
            this.ownerA,
            "Pilsner",
            canonicalId: can1,
            kind: "Malt"
        );
        var item2 = CreateItem(
            Guid.NewGuid(),
            this.ownerA,
            "Munich",
            canonicalId: can2,
            kind: "Malt"
        );
        var item3 = CreateItem(Guid.NewGuid(), this.ownerA, "Saaz", canonicalId: can1, kind: "Hop");
        this.uow.RegisterTable(new[] { item1, item2, item3 });

        // Filter by CanonicalIngredientId only
        var byCanonical = await this.repository.ListPackagesAsync(
            this.ownerA,
            new InventoryPackageFilter(Ingredients: [new(null, can1)])
        );
        Assert.Equal(2, byCanonical.Count);
        Assert.Contains(byCanonical, x => x.Id == item1.Id);
        Assert.Contains(byCanonical, x => x.Id == item3.Id);

        // Filter by Kind only
        var byKind = await this.repository.ListPackagesAsync(
            this.ownerA,
            new InventoryPackageFilter(Ingredients: [new("Malt", null)])
        );
        Assert.Equal(2, byKind.Count);
        Assert.Contains(byKind, x => x.Id == item1.Id);
        Assert.Contains(byKind, x => x.Id == item2.Id);

        // Combined AND: can1 AND Malt
        var combined = await this.repository.ListPackagesAsync(
            this.ownerA,
            new InventoryPackageFilter(Ingredients: [new("Malt", can1)])
        );
        Assert.Single(combined);
        Assert.Equal(item1.Id, combined[0].Id);
    }

    [Fact]
    public async Task ListPackagesAsync_NullableCanonicalNavigation_HandlesMappedAndUnmappedItems()
    {
        var canonical = new CanonicalIngredientRow
        {
            Id = Guid.NewGuid(),
            Name = "Canonical Pilsner",
            CanonicalKey = "pils",
            Kind = "Malt",
            Aliases = [],
            DefaultStockMode = "Tracked",
        };

        var mapped = CreateItem(
            Guid.NewGuid(),
            this.ownerA,
            "Local Pilsner",
            canonicalId: canonical.Id,
            canonical: canonical
        );
        var unmapped = CreateItem(
            Guid.NewGuid(),
            this.ownerA,
            "Unknown Herb",
            canonicalId: null,
            canonical: null
        );
        this.uow.RegisterTable(new[] { mapped, unmapped });

        var results = await this.repository.ListPackagesAsync(
            this.ownerA,
            new InventoryPackageFilter()
        );

        var mappedSummary = results.Single(x => x.Id == mapped.Id);
        Assert.Equal(canonical.Id, mappedSummary.Ingredient.CanonicalIngredientId);
        Assert.Equal("Canonical Pilsner", mappedSummary.CanonicalName);
        Assert.Equal("g", mappedSummary.Unit); // Mapped from InitialUnit

        var unmappedSummary = results.Single(x => x.Id == unmapped.Id);
        Assert.Null(unmappedSummary.Ingredient.CanonicalIngredientId);
        Assert.Null(unmappedSummary.CanonicalName);
    }

    [Fact]
    public async Task ListPackagesAsync_OrderingAndPagination_OrdersByCreatedAtDescThenIdAsc()
    {
        var t1 = new DateTimeOffset(2026, 10, 10, 10, 0, 0, TimeSpan.Zero);
        var t2 = new DateTimeOffset(2026, 10, 10, 12, 0, 0, TimeSpan.Zero);

        var idOlder = Guid.NewGuid();
        var idNewer1 = Guid.Parse("00000000-0000-0000-0000-000000000001");
        var idNewer2 = Guid.Parse("00000000-0000-0000-0000-000000000002");

        var older = CreateItem(idOlder, this.ownerA, "Older", createdAt: t1);
        var newer1 = CreateItem(idNewer1, this.ownerA, "Newer 1", createdAt: t2);
        var newer2 = CreateItem(idNewer2, this.ownerA, "Newer 2", createdAt: t2);

        this.uow.RegisterTable(new[] { older, newer2, newer1 });

        // First page (limit 2)
        var page1 = await this.repository.ListPackagesAsync(
            this.ownerA,
            new InventoryPackageFilter(Offset: 0, Limit: 2)
        );
        Assert.Equal(2, page1.Count);
        Assert.Equal(idNewer1, page1[0].Id); // Same t2, smaller Guid
        Assert.Equal(idNewer2, page1[1].Id); // Same t2, larger Guid

        // Second page (offset 2, limit 2)
        var page2 = await this.repository.ListPackagesAsync(
            this.ownerA,
            new InventoryPackageFilter(Offset: 2, Limit: 2)
        );
        Assert.Single(page2);
        Assert.Equal(idOlder, page2[0].Id); // t1 older
    }

    [Fact]
    public async Task GetPackageAsync_InvalidArguments_ThrowsArgumentException()
    {
        await Assert.ThrowsAsync<ArgumentException>(() =>
            this.repository.GetPackageAsync(Guid.Empty, Guid.NewGuid())
        );

        await Assert.ThrowsAsync<ArgumentException>(() =>
            this.repository.GetPackageAsync(this.ownerA, Guid.Empty)
        );
    }

    [Fact]
    public async Task GetPackageAsync_OwnerIsolationAndNotFound_ReturnsNull()
    {
        var packageId = Guid.NewGuid();
        var itemA = CreateItem(packageId, this.ownerA);
        this.uow.RegisterTable(new[] { itemA });

        // Missing package
        var notFound = await this.repository.GetPackageAsync(this.ownerA, Guid.NewGuid());
        Assert.Null(notFound);

        // Foreign package (ownerB querying ownerA's package)
        var foreign = await this.repository.GetPackageAsync(this.ownerB, packageId);
        Assert.Null(foreign);

        Assert.Equal(0, this.uow.SaveChangesCallCount);
    }

    [Fact]
    public async Task GetPackageAsync_ArchivedPackage_HonorsIncludeArchivedFlag()
    {
        var packageId = Guid.NewGuid();
        var archived = CreateItem(packageId, this.ownerA, archivedAt: DateTimeOffset.UtcNow);
        this.uow.RegisterTable(new[] { archived });

        var defaultGet = await this.repository.GetPackageAsync(
            this.ownerA,
            packageId,
            includeArchived: false
        );
        Assert.Null(defaultGet);

        var includedGet = await this.repository.GetPackageAsync(
            this.ownerA,
            packageId,
            includeArchived: true
        );
        Assert.NotNull(includedGet);
        Assert.Equal(packageId, includedGet.Package.Id);
    }

    [Fact]
    public async Task GetPackageAsync_MatchingPackage_ProjectsCompleteDetails()
    {
        var packageId = Guid.NewGuid();
        var item = CreateItem(packageId, this.ownerA);
        this.uow.RegisterTable(new[] { item });

        var details = await this.repository.GetPackageAsync(this.ownerA, packageId);

        Assert.NotNull(details);
        Assert.Equal(packageId, details.Package.Id);
        Assert.Equal("Weyermann", details.ManufacturerName);
        Assert.Equal("DE", details.CountryOfOrigin);
        Assert.Equal("Whole", details.Form);
        Assert.Equal(2025, details.CropYear);
        Assert.Equal(3.5m, details.ColorEbc);
        Assert.Equal(81.0m, details.ExtractPercent);
        Assert.Equal("DryBasis", details.ExtractBasis);
        Assert.Equal(4.2m, details.MoisturePercent);
        Assert.Equal("Unmilled", details.GrainState);
        Assert.Equal(new DateOnly(2026, 1, 15), details.PurchasedOn);
        Assert.Equal("Shelf A", details.StorageLocation);
        Assert.Equal("Test notes", details.Notes);
        Assert.Equal(5000m, details.InitialAmount);
        Assert.Equal("g", details.Package.Unit);
    }

    [Fact]
    public async Task ListActiveReservationsAsync_InvalidArguments_ThrowsExpectedExceptions()
    {
        await Assert.ThrowsAsync<ArgumentException>(() =>
            this.repository.ListActiveReservationsAsync(
                Guid.Empty,
                new InventoryReservationFilter()
            )
        );

        await Assert.ThrowsAsync<ArgumentNullException>(() =>
            this.repository.ListActiveReservationsAsync(this.ownerA, null!)
        );

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
            this.repository.ListActiveReservationsAsync(
                this.ownerA,
                new InventoryReservationFilter(Offset: -1)
            )
        );

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
            this.repository.ListActiveReservationsAsync(
                this.ownerA,
                new InventoryReservationFilter(Limit: 0)
            )
        );

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
            this.repository.ListActiveReservationsAsync(
                this.ownerA,
                new InventoryReservationFilter(Limit: 201)
            )
        );
    }

    [Fact]
    public async Task ListActiveReservationsAsync_OwnerIsolation_ReturnsOnlyCallerReservations()
    {
        var planId = Guid.NewGuid();
        var planIngId = Guid.NewGuid();
        var resA = CreateReservation(Guid.NewGuid(), this.ownerA, planId, planIngId);
        var resB = CreateReservation(Guid.NewGuid(), this.ownerB, planId, planIngId);
        this.uow.RegisterTable(new[] { resA, resB });

        var resultsA = await this.repository.ListActiveReservationsAsync(
            this.ownerA,
            new InventoryReservationFilter()
        );
        var resultsB = await this.repository.ListActiveReservationsAsync(
            this.ownerB,
            new InventoryReservationFilter()
        );

        Assert.Single(resultsA);
        Assert.Equal(resA.Id, resultsA[0].Id);

        Assert.Single(resultsB);
        Assert.Equal(resB.Id, resultsB[0].Id);
    }

    [Fact]
    public async Task ListActiveReservationsAsync_StatusFiltering_ReturnsOnlyActiveStatus()
    {
        var planId = Guid.NewGuid();
        var planIngId = Guid.NewGuid();

        var pastExpiry = new DateTimeOffset(2025, 1, 1, 0, 0, 0, TimeSpan.Zero);
        var active = CreateReservation(
            Guid.NewGuid(),
            this.ownerA,
            planId,
            planIngId,
            status: "Active",
            requiredAmount: 500m,
            requiredUnit: "ml",
            fulfilledAmount: 100m,
            reservedAmount: 400m,
            expiresAt: pastExpiry
        );
        var fulfilled = CreateReservation(
            Guid.NewGuid(),
            this.ownerA,
            planId,
            planIngId,
            status: "Fulfilled"
        );
        var released = CreateReservation(
            Guid.NewGuid(),
            this.ownerA,
            planId,
            planIngId,
            status: "Released"
        );
        var cancelled = CreateReservation(
            Guid.NewGuid(),
            this.ownerA,
            planId,
            planIngId,
            status: "Cancelled"
        );

        this.uow.RegisterTable(new[] { active, fulfilled, released, cancelled });

        var results = await this.repository.ListActiveReservationsAsync(
            this.ownerA,
            new InventoryReservationFilter()
        );

        Assert.Single(results);
        Assert.Equal(active.Id, results[0].Id);
        Assert.Equal(500m, results[0].RequiredAmount);
        Assert.Equal("ml", results[0].RequiredUnit);
        Assert.Equal(100m, results[0].FulfilledAmount);
        Assert.Equal(400m, results[0].ReservedAmount);
        Assert.Equal(pastExpiry, results[0].ExpiresAt);
    }

    [Fact]
    public async Task ListActiveReservationsAsync_BoundAndCanonicalOnlyReservations_FiltersCorrectly()
    {
        var planId = Guid.NewGuid();
        var planIngId = Guid.NewGuid();
        var itemId = Guid.NewGuid();
        var canonicalId = Guid.NewGuid();

        // 1. Bound reservation (has itemId and canonicalId)
        var bound = CreateReservation(
            Guid.NewGuid(),
            this.ownerA,
            planId,
            planIngId,
            itemId: itemId,
            canonicalId: canonicalId
        );
        // 2. Canonical-only reservation (itemId is null)
        var canonicalOnly = CreateReservation(
            Guid.NewGuid(),
            this.ownerA,
            planId,
            planIngId,
            itemId: null,
            canonicalId: canonicalId
        );
        // 3. Different canonical reservation
        var other = CreateReservation(
            Guid.NewGuid(),
            this.ownerA,
            planId,
            planIngId,
            itemId: null,
            canonicalId: Guid.NewGuid()
        );

        this.uow.RegisterTable(new[] { bound, canonicalOnly, other });

        // Filter by CanonicalId
        var byCanonical = await this.repository.ListActiveReservationsAsync(
            this.ownerA,
            new InventoryReservationFilter(Ingredients: [new(null, canonicalId)])
        );
        Assert.Equal(2, byCanonical.Count);
        Assert.Contains(byCanonical, x => x.InventoryItemId == itemId);
        Assert.Contains(byCanonical, x => x.InventoryItemId is null);

        // Filter by InventoryItemId
        var byItem = await this.repository.ListActiveReservationsAsync(
            this.ownerA,
            new InventoryReservationFilter(InventoryItemId: itemId)
        );
        Assert.Single(byItem);
        Assert.Equal(bound.Id, byItem[0].Id);

        // Combined AND
        var combined = await this.repository.ListActiveReservationsAsync(
            this.ownerA,
            new InventoryReservationFilter(
                InventoryItemId: itemId,
                Ingredients: [new(null, canonicalId)]
            )
        );
        Assert.Single(combined);
        Assert.Equal(bound.Id, combined[0].Id);
    }

    [Fact]
    public async Task ListActiveReservationsAsync_OrderingAndPagination_OrdersByCreatedAtDescThenIdAsc()
    {
        var planId = Guid.NewGuid();
        var planIngId = Guid.NewGuid();
        var t1 = new DateTimeOffset(2026, 10, 10, 10, 0, 0, TimeSpan.Zero);
        var t2 = new DateTimeOffset(2026, 10, 10, 12, 0, 0, TimeSpan.Zero);

        var idOlder = Guid.NewGuid();
        var idNewer1 = Guid.Parse("00000000-0000-0000-0000-000000000001");
        var idNewer2 = Guid.Parse("00000000-0000-0000-0000-000000000002");

        var older = CreateReservation(idOlder, this.ownerA, planId, planIngId, createdAt: t1);
        var newer1 = CreateReservation(idNewer1, this.ownerA, planId, planIngId, createdAt: t2);
        var newer2 = CreateReservation(idNewer2, this.ownerA, planId, planIngId, createdAt: t2);

        this.uow.RegisterTable(new[] { older, newer2, newer1 });

        var page1 = await this.repository.ListActiveReservationsAsync(
            this.ownerA,
            new InventoryReservationFilter(Offset: 0, Limit: 2)
        );
        Assert.Equal(2, page1.Count);
        Assert.Equal(idNewer1, page1[0].Id);
        Assert.Equal(idNewer2, page1[1].Id);

        var page2 = await this.repository.ListActiveReservationsAsync(
            this.ownerA,
            new InventoryReservationFilter(Offset: 2, Limit: 2)
        );
        Assert.Single(page2);
        Assert.Equal(idOlder, page2[0].Id);
    }

    [Fact]
    public async Task CountPackagesAsync_InvalidArguments_ThrowsExpectedExceptions()
    {
        await Assert.ThrowsAsync<ArgumentException>(() =>
            this.repository.CountPackagesAsync(Guid.Empty, new InventoryPackageFilter())
        );

        await Assert.ThrowsAsync<ArgumentNullException>(() =>
            this.repository.CountPackagesAsync(this.ownerA, null!)
        );
    }

    [Fact]
    public async Task CountPackagesAsync_CancelledToken_ThrowsOperationCanceledException()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        var ex = await Assert.ThrowsAsync<OperationCanceledException>(() =>
            this.repository.CountPackagesAsync(this.ownerA, new InventoryPackageFilter(), cts.Token)
        );

        Assert.Equal(cts.Token, ex.CancellationToken);
    }

    [Fact]
    public async Task CountPackagesAsync_OwnerIsolation_ReturnsOnlyCallerPackageCount()
    {
        var itemA1 = CreateItem(Guid.NewGuid(), this.ownerA, "Item A1");
        var itemA2 = CreateItem(Guid.NewGuid(), this.ownerA, "Item A2");
        var itemB = CreateItem(Guid.NewGuid(), this.ownerB, "Item B");
        this.uow.RegisterTable(new[] { itemA1, itemA2, itemB });

        var countA = await this.repository.CountPackagesAsync(
            this.ownerA,
            new InventoryPackageFilter()
        );
        var countB = await this.repository.CountPackagesAsync(
            this.ownerB,
            new InventoryPackageFilter()
        );

        Assert.Equal(2, countA);
        Assert.Equal(1, countB);
        Assert.Equal(0, this.uow.SaveChangesCallCount);
    }

    [Fact]
    public async Task CountPackagesAsync_ArchivedFiltering_HonorsIncludeArchivedFlag()
    {
        var active = CreateItem(Guid.NewGuid(), this.ownerA, "Active", archivedAt: null);
        var archived = CreateItem(
            Guid.NewGuid(),
            this.ownerA,
            "Archived",
            archivedAt: DateTimeOffset.UtcNow
        );
        this.uow.RegisterTable(new[] { active, archived });

        var defaultCount = await this.repository.CountPackagesAsync(
            this.ownerA,
            new InventoryPackageFilter(IncludeArchived: false)
        );
        var withArchivedCount = await this.repository.CountPackagesAsync(
            this.ownerA,
            new InventoryPackageFilter(IncludeArchived: true)
        );

        Assert.Equal(1, defaultCount);
        Assert.Equal(2, withArchivedCount);
    }

    [Fact]
    public async Task CountPackagesAsync_IncludesEmptyNonArchivedPackages()
    {
        var emptyPackage = CreateItem(
            Guid.NewGuid(),
            this.ownerA,
            "Empty Package",
            currentAmount: 0m,
            archivedAt: null
        );
        this.uow.RegisterTable(new[] { emptyPackage });

        var count = await this.repository.CountPackagesAsync(
            this.ownerA,
            new InventoryPackageFilter(IncludeArchived: false)
        );

        Assert.Equal(1, count);
    }

    [Fact]
    public async Task CountPackagesAsync_FilterCombination_FiltersByCanonicalAndKindWithAndLogic()
    {
        var can1 = Guid.NewGuid();
        var can2 = Guid.NewGuid();

        var item1 = CreateItem(
            Guid.NewGuid(),
            this.ownerA,
            "Pilsner",
            canonicalId: can1,
            kind: "Malt"
        );
        var item2 = CreateItem(
            Guid.NewGuid(),
            this.ownerA,
            "Munich",
            canonicalId: can2,
            kind: "Malt"
        );
        var item3 = CreateItem(Guid.NewGuid(), this.ownerA, "Saaz", canonicalId: can1, kind: "Hop");
        this.uow.RegisterTable(new[] { item1, item2, item3 });

        var byCanonical = await this.repository.CountPackagesAsync(
            this.ownerA,
            new InventoryPackageFilter(Ingredients: [new(null, can1)])
        );
        Assert.Equal(2, byCanonical);

        var byKind = await this.repository.CountPackagesAsync(
            this.ownerA,
            new InventoryPackageFilter(Ingredients: [new("Malt", null)])
        );
        Assert.Equal(2, byKind);

        var combined = await this.repository.CountPackagesAsync(
            this.ownerA,
            new InventoryPackageFilter(Ingredients: [new("Malt", can1)])
        );
        Assert.Equal(1, combined);
    }

    [Fact]
    public async Task CountPackagesAsync_IgnoresOffsetAndLimit_ReturnsTotalMatches()
    {
        var item1 = CreateItem(Guid.NewGuid(), this.ownerA, "Item 1");
        var item2 = CreateItem(Guid.NewGuid(), this.ownerA, "Item 2");
        var item3 = CreateItem(Guid.NewGuid(), this.ownerA, "Item 3");
        this.uow.RegisterTable(new[] { item1, item2, item3 });

        var countDefault = await this.repository.CountPackagesAsync(
            this.ownerA,
            new InventoryPackageFilter(Offset: 0, Limit: 1)
        );
        var countPage2 = await this.repository.CountPackagesAsync(
            this.ownerA,
            new InventoryPackageFilter(Offset: 2, Limit: 1)
        );
        var countBeyond = await this.repository.CountPackagesAsync(
            this.ownerA,
            new InventoryPackageFilter(Offset: int.MaxValue, Limit: 50)
        );

        Assert.Equal(3, countDefault);
        Assert.Equal(3, countPage2);
        Assert.Equal(3, countBeyond);
    }

    [Fact]
    public async Task CountPackagesAsync_EmptySet_ReturnsZero()
    {
        var count = await this.repository.CountPackagesAsync(
            this.ownerA,
            new InventoryPackageFilter()
        );

        Assert.Equal(0, count);
    }

    [Fact]
    public async Task CountActiveReservationsAsync_InvalidArguments_ThrowsExpectedExceptions()
    {
        await Assert.ThrowsAsync<ArgumentException>(() =>
            this.repository.CountActiveReservationsAsync(
                Guid.Empty,
                new InventoryReservationFilter()
            )
        );

        await Assert.ThrowsAsync<ArgumentNullException>(() =>
            this.repository.CountActiveReservationsAsync(this.ownerA, null!)
        );
    }

    [Fact]
    public async Task CountActiveReservationsAsync_CancelledToken_ThrowsOperationCanceledException()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        var ex = await Assert.ThrowsAsync<OperationCanceledException>(() =>
            this.repository.CountActiveReservationsAsync(
                this.ownerA,
                new InventoryReservationFilter(),
                cts.Token
            )
        );

        Assert.Equal(cts.Token, ex.CancellationToken);
    }

    [Fact]
    public async Task CountActiveReservationsAsync_OwnerIsolation_ReturnsOnlyCallerReservationCount()
    {
        var planId = Guid.NewGuid();
        var planIngId = Guid.NewGuid();
        var resA1 = CreateReservation(Guid.NewGuid(), this.ownerA, planId, planIngId);
        var resA2 = CreateReservation(Guid.NewGuid(), this.ownerA, planId, planIngId);
        var resB = CreateReservation(Guid.NewGuid(), this.ownerB, planId, planIngId);
        this.uow.RegisterTable(new[] { resA1, resA2, resB });

        var countA = await this.repository.CountActiveReservationsAsync(
            this.ownerA,
            new InventoryReservationFilter()
        );
        var countB = await this.repository.CountActiveReservationsAsync(
            this.ownerB,
            new InventoryReservationFilter()
        );

        Assert.Equal(2, countA);
        Assert.Equal(1, countB);
    }

    [Fact]
    public async Task CountActiveReservationsAsync_StatusFiltering_CountsOnlyActiveStatus()
    {
        var planId = Guid.NewGuid();
        var planIngId = Guid.NewGuid();

        var active = CreateReservation(
            Guid.NewGuid(),
            this.ownerA,
            planId,
            planIngId,
            status: "Active"
        );
        var fulfilled = CreateReservation(
            Guid.NewGuid(),
            this.ownerA,
            planId,
            planIngId,
            status: "Fulfilled"
        );
        var released = CreateReservation(
            Guid.NewGuid(),
            this.ownerA,
            planId,
            planIngId,
            status: "Released"
        );
        var cancelled = CreateReservation(
            Guid.NewGuid(),
            this.ownerA,
            planId,
            planIngId,
            status: "Cancelled"
        );

        this.uow.RegisterTable(new[] { active, fulfilled, released, cancelled });

        var count = await this.repository.CountActiveReservationsAsync(
            this.ownerA,
            new InventoryReservationFilter()
        );

        Assert.Equal(1, count);
    }

    [Fact]
    public async Task CountActiveReservationsAsync_BoundAndCanonicalOnlyReservations_FiltersCorrectly()
    {
        var planId = Guid.NewGuid();
        var planIngId = Guid.NewGuid();
        var itemId = Guid.NewGuid();
        var canonicalId = Guid.NewGuid();

        var bound = CreateReservation(
            Guid.NewGuid(),
            this.ownerA,
            planId,
            planIngId,
            itemId: itemId,
            canonicalId: canonicalId
        );
        var canonicalOnly = CreateReservation(
            Guid.NewGuid(),
            this.ownerA,
            planId,
            planIngId,
            itemId: null,
            canonicalId: canonicalId
        );
        var other = CreateReservation(
            Guid.NewGuid(),
            this.ownerA,
            planId,
            planIngId,
            itemId: null,
            canonicalId: Guid.NewGuid()
        );

        this.uow.RegisterTable(new[] { bound, canonicalOnly, other });

        var countCanonical = await this.repository.CountActiveReservationsAsync(
            this.ownerA,
            new InventoryReservationFilter(Ingredients: [new(null, canonicalId)])
        );
        Assert.Equal(2, countCanonical);

        var countItem = await this.repository.CountActiveReservationsAsync(
            this.ownerA,
            new InventoryReservationFilter(InventoryItemId: itemId)
        );
        Assert.Equal(1, countItem);

        var countCombined = await this.repository.CountActiveReservationsAsync(
            this.ownerA,
            new InventoryReservationFilter(
                InventoryItemId: itemId,
                Ingredients: [new(null, canonicalId)]
            )
        );
        Assert.Equal(1, countCombined);
    }

    [Fact]
    public async Task CountActiveReservationsAsync_IgnoresOffsetAndLimit_ReturnsTotalMatches()
    {
        var planId = Guid.NewGuid();
        var planIngId = Guid.NewGuid();
        var res1 = CreateReservation(Guid.NewGuid(), this.ownerA, planId, planIngId);
        var res2 = CreateReservation(Guid.NewGuid(), this.ownerA, planId, planIngId);
        var res3 = CreateReservation(Guid.NewGuid(), this.ownerA, planId, planIngId);
        this.uow.RegisterTable(new[] { res1, res2, res3 });

        var countDefault = await this.repository.CountActiveReservationsAsync(
            this.ownerA,
            new InventoryReservationFilter(Offset: 0, Limit: 1)
        );
        var countPage2 = await this.repository.CountActiveReservationsAsync(
            this.ownerA,
            new InventoryReservationFilter(Offset: 2, Limit: 1)
        );
        var countBeyond = await this.repository.CountActiveReservationsAsync(
            this.ownerA,
            new InventoryReservationFilter(Offset: int.MaxValue, Limit: 50)
        );

        Assert.Equal(3, countDefault);
        Assert.Equal(3, countPage2);
        Assert.Equal(3, countBeyond);
    }

    [Fact]
    public async Task CountActiveReservationsAsync_EmptySet_ReturnsZero()
    {
        var count = await this.repository.CountActiveReservationsAsync(
            this.ownerA,
            new InventoryReservationFilter()
        );

        Assert.Equal(0, count);
    }

    [Fact]
    public async Task InventoryRepository_SelectionFilters_DisjunctiveOr_PairConjunction_AndOverlapDeduplication()
    {
        var canHop = Guid.NewGuid();
        var canMalt = Guid.NewGuid();
        var itemHop = CreateItem(
            Guid.NewGuid(),
            this.ownerA,
            "Cascade",
            canonicalId: canHop,
            kind: "Hop"
        );
        var itemMalt = CreateItem(
            Guid.NewGuid(),
            this.ownerA,
            "Pilsner",
            canonicalId: canMalt,
            kind: "Malt"
        );
        var itemYeast = CreateItem(
            Guid.NewGuid(),
            this.ownerA,
            "US-05",
            canonicalId: null,
            kind: "Yeast"
        );
        this.uow.RegisterTable(new[] { itemHop, itemMalt, itemYeast });

        // Multi-element OR: Hop OR Malt
        var orResult = await this.repository.ListPackagesAsync(
            this.ownerA,
            new InventoryPackageFilter(Ingredients: [new("Hop", null), new("Malt", null)])
        );
        Assert.Equal(2, orResult.Count);
        Assert.Contains(orResult, x => x.Id == itemHop.Id);
        Assert.Contains(orResult, x => x.Id == itemMalt.Id);

        // Disjunctive evaluation with overlapping selections: Hop OR (canHop) -> itemHop included once, not duplicated
        var overlapResult = await this.repository.ListPackagesAsync(
            this.ownerA,
            new InventoryPackageFilter(Ingredients: [new("Hop", null), new(null, canHop)])
        );
        Assert.Single(overlapResult);
        Assert.Equal(itemHop.Id, overlapResult[0].Id);

        // Pair conjunction: kind=Hop AND canonical=canHop matches itemHop
        var matchPair = await this.repository.ListPackagesAsync(
            this.ownerA,
            new InventoryPackageFilter(Ingredients: [new("Hop", canHop)])
        );
        Assert.Single(matchPair);
        Assert.Equal(itemHop.Id, matchPair[0].Id);

        // Pair conjunction mismatch: kind=Malt AND canonical=canHop matches NOTHING
        var mismatchPair = await this.repository.ListPackagesAsync(
            this.ownerA,
            new InventoryPackageFilter(Ingredients: [new("Malt", canHop)])
        );
        Assert.Empty(mismatchPair);

        // Null and empty Ingredients list impose no subject restriction
        var nullFilter = await this.repository.ListPackagesAsync(
            this.ownerA,
            new InventoryPackageFilter(Ingredients: null)
        );
        Assert.Equal(3, nullFilter.Count);

        var emptyFilter = await this.repository.ListPackagesAsync(
            this.ownerA,
            new InventoryPackageFilter(Ingredients: [])
        );
        Assert.Equal(3, emptyFilter.Count);
    }

    [Fact]
    public async Task InventoryRepository_Packages_PredicateParity_BetweenCountAndList()
    {
        var canHop = Guid.NewGuid();
        var canMalt = Guid.NewGuid();
        var itemHop = CreateItem(
            Guid.NewGuid(),
            this.ownerA,
            "Cascade",
            canonicalId: canHop,
            kind: "Hop"
        );
        var itemMalt = CreateItem(
            Guid.NewGuid(),
            this.ownerA,
            "Pilsner",
            canonicalId: canMalt,
            kind: "Malt"
        );
        this.uow.RegisterTable(new[] { itemHop, itemMalt });

        var filter = new InventoryPackageFilter(Ingredients: [new("Hop", canHop)]);
        var count = await this.repository.CountPackagesAsync(this.ownerA, filter);
        var list = await this.repository.ListPackagesAsync(this.ownerA, filter);

        Assert.Equal(1, count);
        Assert.Single(list);
        Assert.Equal(itemHop.Id, list[0].Id);
    }

    [Fact]
    public async Task InventoryRepository_Reservations_PredicateParity_BetweenCountAndList()
    {
        var canHop = Guid.NewGuid();
        var planId = Guid.NewGuid();
        var planIngId = Guid.NewGuid();
        var res1 = CreateReservation(
            Guid.NewGuid(),
            this.ownerA,
            planId,
            planIngId,
            canonicalId: canHop
        );
        var res2 = CreateReservation(
            Guid.NewGuid(),
            this.ownerA,
            planId,
            planIngId,
            canonicalId: Guid.NewGuid()
        );
        this.uow.RegisterTable(new[] { res1, res2 });

        var filter = new InventoryReservationFilter(Ingredients: [new(null, canHop)]);
        var count = await this.repository.CountActiveReservationsAsync(this.ownerA, filter);
        var list = await this.repository.ListActiveReservationsAsync(this.ownerA, filter);

        Assert.Equal(1, count);
        Assert.Single(list);
        Assert.Equal(res1.Id, list[0].Id);
    }

    [Fact]
    public async Task InventoryRepository_InvalidSelectionLists_ThrowArgumentException()
    {
        var invalidFilter = new InventoryPackageFilter(Ingredients: [new("invalid_kind", null)]);

        await Assert.ThrowsAsync<ArgumentException>(() =>
            this.repository.ListPackagesAsync(this.ownerA, invalidFilter)
        );
        await Assert.ThrowsAsync<ArgumentException>(() =>
            this.repository.CountPackagesAsync(this.ownerA, invalidFilter)
        );

        var invalidBalanceFilter = new InventoryBalanceFilter(Ingredients: [new(null, Guid.Empty)]);
        await Assert.ThrowsAsync<ArgumentException>(() =>
            this.repository.ListIngredientBalancesAsync(this.ownerA, invalidBalanceFilter)
        );

        var invalidReservationFilter = new InventoryReservationFilter(
            Ingredients: [new(null, null)]
        );
        await Assert.ThrowsAsync<ArgumentException>(() =>
            this.repository.ListActiveReservationsAsync(this.ownerA, invalidReservationFilter)
        );
        await Assert.ThrowsAsync<ArgumentException>(() =>
            this.repository.CountActiveReservationsAsync(this.ownerA, invalidReservationFilter)
        );
    }
}

public sealed class InventoryBalanceRepositoryTests
{
    [Fact]
    public async Task ListIngredientBalancesAsync_groups_mapped_stock_and_keeps_unmapped_packages_separate()
    {
        var unitOfWork = new RepositoryTestUnitOfWork();
        var owner = Guid.NewGuid();
        var foreign = Guid.NewGuid();
        var canonicalId = Guid.NewGuid();
        var canonical = new CanonicalIngredientRow
        {
            Id = canonicalId,
            Kind = "Malt",
            Name = "Pilsner",
            CanonicalKey = "pilsner",
            Aliases = [],
            DefaultStockMode = "Tracked",
        };
        unitOfWork.RegisterTable(
            new[]
            {
                CreateBalanceItem(
                    Guid.NewGuid(),
                    owner,
                    "Local one",
                    100m,
                    canonicalId,
                    canonical,
                    "Adjunct"
                ),
                CreateBalanceItem(
                    Guid.NewGuid(),
                    owner,
                    "Local two",
                    200m,
                    canonicalId,
                    canonical,
                    "Adjunct"
                ),
                CreateBalanceItem(Guid.NewGuid(), owner, "Mystery", 25m, null, null, "Other"),
                CreateBalanceItem(Guid.NewGuid(), owner, "Mystery", 30m, null, null, "Other"),
                CreateBalanceItem(
                    Guid.NewGuid(),
                    foreign,
                    "Foreign",
                    900m,
                    canonicalId,
                    canonical,
                    "Malt"
                ),
            }
        );
        var repository = new InventoryRepository(unitOfWork);

        var results = await repository.ListIngredientBalancesAsync(
            owner,
            new InventoryBalanceFilter(Ingredients: [new("Malt", null)])
        );

        var mapped = Assert.Single(results);
        Assert.Equal(canonicalId, mapped.Ingredient.CanonicalIngredientId);
        Assert.Null(mapped.InventoryItemId);
        Assert.Equal("Pilsner", mapped.Name);
        Assert.Equal("Malt", mapped.Ingredient.IngredientKind);
        Assert.Equal(300m, mapped.Amount);
        Assert.Equal(2L, mapped.PackageCount);
        Assert.Equal(0, unitOfWork.SaveChangesCallCount);
    }

    [Fact]
    public async Task ListIngredientBalancesAsync_filters_archive_and_empty_and_preserves_units()
    {
        var unitOfWork = new RepositoryTestUnitOfWork();
        var owner = Guid.NewGuid();
        var active = CreateBalanceItem(Guid.NewGuid(), owner, "Yeast", 10m, null, null, "Yeast");
        var ml = CreateBalanceItem(Guid.NewGuid(), owner, "Yeast", 20m, null, null, "Yeast", "ml");
        var empty = CreateBalanceItem(
            Guid.NewGuid(),
            owner,
            "Yeast",
            0m,
            null,
            null,
            "Yeast",
            "each"
        );
        var archived = CreateBalanceItem(
            Guid.NewGuid(),
            owner,
            "Yeast",
            5m,
            null,
            null,
            "Yeast",
            archivedAt: DateTimeOffset.UtcNow
        );
        unitOfWork.RegisterTable([active, ml, empty, archived]);
        var repository = new InventoryRepository(unitOfWork);

        var current = await repository.ListIngredientBalancesAsync(
            owner,
            new InventoryBalanceFilter(Ingredients: [new("Yeast", null)])
        );
        var all = await repository.ListIngredientBalancesAsync(
            owner,
            new InventoryBalanceFilter(
                Ingredients: [new("Yeast", null)],
                IncludeArchived: true,
                IncludeEmpty: true
            )
        );

        Assert.Equal(2, current.Count);
        Assert.Contains(current, x => x.Unit == "g" && x.Amount == 10m);
        Assert.Contains(current, x => x.Unit == "ml" && x.Amount == 20m);
        Assert.Equal(4, all.Count);
        Assert.Contains(all, x => x.Unit == "each" && x.Amount == 0m);
        Assert.Equal(2, all.Count(x => x.Unit == "g"));
        Assert.Contains(all, x => x.Unit == "g" && x.Amount == 5m);
    }

    private static InventoryItemRow CreateBalanceItem(
        Guid id,
        Guid ownerId,
        string name,
        decimal amount,
        Guid? canonicalId,
        CanonicalIngredientRow? canonical,
        string? kind,
        string unit = "g",
        DateTimeOffset? archivedAt = null
    ) =>
        new()
        {
            Id = id,
            UserId = ownerId,
            CanonicalIngredientId = canonicalId,
            CanonicalIngredient = canonical,
            OriginalName = name,
            InitialAmount = amount,
            InitialUnit = unit,
            CurrentAmount = amount,
            IngredientKind = kind,
            PackageState = "Sealed",
            CreatedAt = DateTimeOffset.UtcNow,
            UpdatedAt = DateTimeOffset.UtcNow,
            ArchivedAt = archivedAt,
            ConcurrencyVersion = 1,
        };
}
