using BrewBotApp.Application.Common.Models.Ingredients;
using BrewBotApp.Application.Inventory.Models.Filters;
using BrewBotApp.Infrastructure.Persistence.Models.Dictionary;
using BrewBotApp.Infrastructure.Persistence.Models.Identity;
using BrewBotApp.Infrastructure.Persistence.Models.Inventory;
using BrewBotApp.Infrastructure.Repositories;

namespace BrewBotApp.Infrastructure.Tests.Repositories;

public sealed class InventoryFreshnessRepositoryTests
{
    private readonly RepositoryTestUnitOfWork uow = new();
    private readonly InventoryFreshnessRepository repository;
    private readonly Guid ownerA = Guid.NewGuid();
    private readonly Guid ownerB = Guid.NewGuid();

    public InventoryFreshnessRepositoryTests()
    {
        this.repository = new InventoryFreshnessRepository(this.uow);
    }

    [Fact]
    public async Task Boundary_guards_reject_cancelled_or_invalid_inputs()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        var filter = new InventoryFreshnessFilter(
            null,
            new DateOnly(2026, 12, 6),
            new DateOnly(2027, 1, 5),
            true,
            true,
            true,
            true,
            false,
            false,
            0,
            50
        );

        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            this.repository.GetOwnerTimeZoneAsync(this.ownerA, cts.Token)
        );
        await Assert.ThrowsAsync<ArgumentException>(() =>
            this.repository.GetOwnerTimeZoneAsync(Guid.Empty)
        );
        await Assert.ThrowsAsync<ArgumentException>(() =>
            this.repository.CountFreshnessAlertsAsync(Guid.Empty, filter)
        );
        await Assert.ThrowsAsync<ArgumentNullException>(() =>
            this.repository.CountFreshnessAlertsAsync(this.ownerA, null!)
        );
        await Assert.ThrowsAsync<ArgumentException>(() =>
            this.repository.ListFreshnessAlertsAsync(Guid.Empty, filter)
        );
        await Assert.ThrowsAsync<ArgumentNullException>(() =>
            this.repository.ListFreshnessAlertsAsync(this.ownerA, null!)
        );
    }

    [Fact]
    public async Task Get_owner_timezone_returns_owner_setting_only()
    {
        this.uow.RegisterTable([
            new UserSettingsRow
            {
                Id = Guid.NewGuid(),
                UserId = this.ownerA,
                TimeZone = "Europe/Moscow",
                Language = "ru",
                UnitSystem = "Metric",
                DensityUnit = "SG",
                RepeatSeconds = 300,
                CreatedAt = DateTimeOffset.UtcNow,
                UpdatedAt = DateTimeOffset.UtcNow,
                ConcurrencyVersion = 1,
            },
            new UserSettingsRow
            {
                Id = Guid.NewGuid(),
                UserId = this.ownerB,
                TimeZone = "America/Chicago",
                Language = "en",
                UnitSystem = "Metric",
                DensityUnit = "SG",
                RepeatSeconds = 300,
                CreatedAt = DateTimeOffset.UtcNow,
                UpdatedAt = DateTimeOffset.UtcNow,
                ConcurrencyVersion = 1,
            },
        ]);

        Assert.Equal("Europe/Moscow", await this.repository.GetOwnerTimeZoneAsync(this.ownerA));
        Assert.Null(await this.repository.GetOwnerTimeZoneAsync(Guid.NewGuid()));
    }

    [Fact]
    public async Task Count_and_list_order_by_urgency_compute_day_deltas_and_isolate_owner_empty_archived()
    {
        var asOf = new DateOnly(2026, 12, 6);
        var cutoff = asOf.AddDays(30);
        var created = new DateTimeOffset(2026, 10, 1, 0, 0, 0, TimeSpan.Zero);

        var expiredId = Guid.NewGuid();
        var expiringId = Guid.NewGuid();
        var openId = Guid.NewGuid();
        var milledId = Guid.NewGuid();
        var healthySealedId = Guid.NewGuid();
        var emptyOpenId = Guid.NewGuid();
        var archivedOpenId = Guid.NewGuid();
        var foreignExpiredId = Guid.NewGuid();

        var canonical = new CanonicalIngredientRow
        {
            Id = Guid.NewGuid(),
            CanonicalKey = "malt.pilsner",
            Kind = "Malt",
            Name = "Pilsner",
            Aliases = [],
            IsActive = true,
            DefaultStockMode = "Tracked",
            CreatedAt = created,
            UpdatedAt = created,
            ConcurrencyVersion = 1,
        };

        this.uow.RegisterTable([
            CreateItem(
                healthySealedId,
                this.ownerA,
                canonical,
                1000m,
                "Sealed",
                bestBefore: asOf.AddDays(90),
                createdAt: created
            ),
            CreateItem(
                milledId,
                this.ownerA,
                canonical,
                500m,
                "Sealed",
                grainState: "Milled",
                milledOn: asOf.AddDays(-3),
                storageLocation: "Bin 2",
                createdAt: created.AddMinutes(1)
            ),
            CreateItem(
                openId,
                this.ownerA,
                canonical,
                500m,
                "Open",
                openedOn: asOf.AddDays(-12),
                createdAt: created.AddMinutes(2)
            ),
            CreateItem(
                expiringId,
                this.ownerA,
                canonical,
                500m,
                "Sealed",
                bestBefore: asOf.AddDays(5),
                createdAt: created.AddMinutes(3)
            ),
            CreateItem(
                expiredId,
                this.ownerA,
                canonical,
                500m,
                "Open",
                bestBefore: asOf.AddDays(-2),
                openedOn: asOf.AddDays(-20),
                createdAt: created.AddMinutes(4)
            ),
            CreateItem(emptyOpenId, this.ownerA, canonical, 0m, "Open", createdAt: created),
            CreateItem(
                archivedOpenId,
                this.ownerA,
                canonical,
                100m,
                "Open",
                archivedAt: created,
                createdAt: created
            ),
            CreateItem(
                foreignExpiredId,
                this.ownerB,
                canonical,
                500m,
                "Open",
                bestBefore: asOf.AddDays(-5),
                createdAt: created
            ),
        ]);

        var filter = new InventoryFreshnessFilter(
            Ingredients: [new IngredientIdentity("Malt", canonical.Id)],
            AsOfDate: asOf,
            ExpiringCutoffDate: cutoff,
            IncludeExpired: true,
            IncludeExpiringSoon: true,
            IncludeOpen: true,
            IncludeMilled: true,
            IncludeEmpty: false,
            IncludeArchived: false,
            Offset: 0,
            Limit: 10
        );

        var count = await this.repository.CountFreshnessAlertsAsync(this.ownerA, filter);
        var list = await this.repository.ListFreshnessAlertsAsync(this.ownerA, filter);

        Assert.Equal(4, count);
        Assert.Equal([expiredId, expiringId, openId, milledId], list.Select(x => x.Package.Id));

        Assert.True(list[0].IsExpired);
        Assert.True(list[0].IsOpen);
        Assert.False(list[0].IsExpiringSoon);
        Assert.Equal(-2, list[0].DaysUntilBestBefore);
        Assert.Equal(20, list[0].DaysSinceOpened);

        Assert.True(list[1].IsExpiringSoon);
        Assert.Equal(5, list[1].DaysUntilBestBefore);

        Assert.True(list[2].IsOpen);
        Assert.Equal(12, list[2].DaysSinceOpened);

        Assert.True(list[3].IsMilled);
        Assert.Equal(3, list[3].DaysSinceMilled);
        Assert.Equal("Bin 2", list[3].StorageLocation);
    }

    private static InventoryItemRow CreateItem(
        Guid id,
        Guid ownerId,
        CanonicalIngredientRow canonical,
        decimal amount,
        string packageState,
        DateOnly? bestBefore = null,
        DateOnly? openedOn = null,
        string? grainState = null,
        DateOnly? milledOn = null,
        string? storageLocation = null,
        DateTimeOffset? archivedAt = null,
        DateTimeOffset? createdAt = null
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
            InitialUnit = "g",
            CurrentAmount = amount,
            PackageState = packageState,
            BestBefore = bestBefore,
            OpenedOn = openedOn,
            GrainState = grainState,
            MilledOn = milledOn,
            StorageLocation = storageLocation,
            ArchivedAt = archivedAt,
            CreatedAt = createdAt ?? DateTimeOffset.UtcNow,
            UpdatedAt = createdAt ?? DateTimeOffset.UtcNow,
            ConcurrencyVersion = 1,
        };
}
