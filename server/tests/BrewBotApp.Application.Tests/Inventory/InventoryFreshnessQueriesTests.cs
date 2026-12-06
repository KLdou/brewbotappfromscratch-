using BrewBotApp.Application.Common.Identity;
using BrewBotApp.Application.Common.Models.Ingredients;
using BrewBotApp.Application.Common.Queries;
using BrewBotApp.Application.Common.Validation;
using BrewBotApp.Application.Inventory;
using BrewBotApp.Application.Inventory.Freshness;
using BrewBotApp.Application.Inventory.Models.Filters;
using BrewBotApp.Application.Inventory.Models.Queries;
using BrewBotApp.Application.Inventory.Models.Results;

namespace BrewBotApp.Application.Tests.Inventory;

public sealed class InventoryFreshnessQueriesTests
{
    private static readonly Guid ownerA = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaa1");

    [Fact]
    public void Constructor_null_arguments_throw()
    {
        var repo = new FreshnessRepositoryFake();
        var access = new QueryAccessService(new ActorFake(ownerA));
        var validator = new QueryRequestValidator();
        var clock = new FixedTimeProvider(new DateTimeOffset(2026, 12, 6, 12, 0, 0, TimeSpan.Zero));

        Assert.Throws<ArgumentNullException>(() =>
            new InventoryFreshnessQueries(null!, access, validator, clock)
        );
        Assert.Throws<ArgumentNullException>(() =>
            new InventoryFreshnessQueries(repo, null!, validator, clock)
        );
        Assert.Throws<ArgumentNullException>(() =>
            new InventoryFreshnessQueries(repo, access, null!, clock)
        );
        Assert.Throws<ArgumentNullException>(() =>
            new InventoryFreshnessQueries(repo, access, validator, null!)
        );
    }

    [Fact]
    public async Task Cancellation_precedes_authentication_and_validation()
    {
        var repo = new FreshnessRepositoryFake();
        var sut = CreateSut(repo, Guid.Empty);
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            sut.ListFreshnessAlertsAsync(null!, cts.Token)
        );

        Assert.Empty(repo.TimeZoneCalls);
        Assert.Empty(repo.CountCalls);
        Assert.Empty(repo.ListCalls);
    }

    [Fact]
    public async Task Unauthenticated_actor_precedes_validation_and_repository()
    {
        var repo = new FreshnessRepositoryFake();
        var sut = CreateSut(repo, Guid.Empty);

        var result = await sut.ListFreshnessAlertsAsync(null!);

        Assert.False(result.IsSuccess);
        Assert.Equal(QueryFailureKind.AuthenticationRequired, result.Error!.Kind);
        Assert.Empty(repo.TimeZoneCalls);
        Assert.Empty(repo.CountCalls);
        Assert.Empty(repo.ListCalls);
    }

    [Theory]
    [InlineData("null-query")]
    [InlineData("invalid-ingredients")]
    [InlineData("negative-window")]
    [InlineData("too-large-window")]
    [InlineData("no-categories-enabled")]
    [InlineData("negative-offset")]
    [InlineData("limit-zero")]
    [InlineData("limit-too-high")]
    public async Task Validation_rejects_invalid_queries_with_expected_field_and_zero_repo_calls(
        string scenario
    )
    {
        var repo = new FreshnessRepositoryFake();
        var sut = CreateSut(repo, ownerA);

        var (query, expectedField) = scenario switch
        {
            "null-query" => ((InventoryFreshnessQuery?)null, "query"),
            "invalid-ingredients" => (
                new InventoryFreshnessQuery(Ingredients: [new IngredientIdentity(null, null)]),
                "Ingredients[0]"
            ),
            "negative-window" => (
                new InventoryFreshnessQuery(ExpiringWithinDays: -1),
                "ExpiringWithinDays"
            ),
            "too-large-window" => (
                new InventoryFreshnessQuery(ExpiringWithinDays: 3651),
                "ExpiringWithinDays"
            ),
            "no-categories-enabled" => (
                new InventoryFreshnessQuery(
                    IncludeExpired: false,
                    IncludeExpiringSoon: false,
                    IncludeOpen: false,
                    IncludeMilled: false
                ),
                "query"
            ),
            "negative-offset" => (new InventoryFreshnessQuery(Offset: -1), "Offset"),
            "limit-zero" => (new InventoryFreshnessQuery(Limit: 0), "Limit"),
            "limit-too-high" => (new InventoryFreshnessQuery(Limit: 201), "Limit"),
            _ => throw new ArgumentOutOfRangeException(nameof(scenario)),
        };

        var result = await sut.ListFreshnessAlertsAsync(query!);

        Assert.False(result.IsSuccess);
        Assert.Equal(QueryFailureKind.InvalidRequest, result.Error!.Kind);
        Assert.Equal(expectedField, result.Error.Field);
        Assert.Empty(repo.TimeZoneCalls);
        Assert.Empty(repo.CountCalls);
        Assert.Empty(repo.ListCalls);
    }

    [Fact]
    public async Task Explicit_as_of_date_skips_timezone_lookup_and_clamps_max_date_cutoff()
    {
        var repo = new FreshnessRepositoryFake { TotalRows = 1, Items = [CreateAlertItem()] };
        var sut = CreateSut(repo, ownerA);
        var nearMax = DateOnly.MaxValue.AddDays(-5);

        var result = await sut.ListFreshnessAlertsAsync(
            new InventoryFreshnessQuery(AsOfDate: nearMax, ExpiringWithinDays: 30)
        );

        Assert.True(result.IsSuccess);
        Assert.Empty(repo.TimeZoneCalls);
        var countFilter = Assert.Single(repo.CountCalls).Filter;
        Assert.Equal(nearMax, countFilter.AsOfDate);
        Assert.Equal(DateOnly.MaxValue, countFilter.ExpiringCutoffDate);
        Assert.Equal(nearMax, result.Value!.AsOfDate);
        Assert.Equal(30, result.Value.ExpiringWithinDays);
        Assert.Single(result.Value.Items);
        Assert.False(result.Value.HasMore);
    }

    [Theory]
    [InlineData("Europe/Moscow", 2026, 12, 7)]
    [InlineData("America/New_York", 2026, 12, 6)]
    [InlineData("Invalid/Unknown_Zone", 2026, 12, 6)]
    [InlineData(null, 2026, 12, 6)]
    public async Task Omitted_as_of_date_resolves_local_date_from_owner_timezone_with_utc_fallback(
        string? timeZone,
        int expectedYear,
        int expectedMonth,
        int expectedDay
    )
    {
        // 2026-12-06 22:30 UTC -> 2026-12-07 01:30 in Europe/Moscow (+03:00), 2026-12-06 17:30 in America/New_York (-05:00)
        var utcNow = new DateTimeOffset(2026, 12, 6, 22, 30, 0, TimeSpan.Zero);
        var repo = new FreshnessRepositoryFake { TimeZone = timeZone, TotalRows = 0 };
        var sut = CreateSut(repo, ownerA, utcNow);

        var result = await sut.ListFreshnessAlertsAsync(new InventoryFreshnessQuery());

        Assert.True(result.IsSuccess);
        Assert.Single(repo.TimeZoneCalls);
        var expectedDate = new DateOnly(expectedYear, expectedMonth, expectedDay);
        Assert.Equal(expectedDate, result.Value!.AsOfDate);
        Assert.Equal(expectedDate, Assert.Single(repo.CountCalls).Filter.AsOfDate);
        Assert.Equal(
            expectedDate.AddDays(30),
            Assert.Single(repo.CountCalls).Filter.ExpiringCutoffDate
        );
    }

    [Fact]
    public async Task Beyond_end_paging_skips_list_query_and_preserves_total_and_has_more()
    {
        var repo = new FreshnessRepositoryFake { TotalRows = 5 };
        var sut = CreateSut(repo, ownerA);

        var result = await sut.ListFreshnessAlertsAsync(
            new InventoryFreshnessQuery(AsOfDate: new DateOnly(2026, 12, 6), Offset: 5, Limit: 2)
        );

        Assert.True(result.IsSuccess);
        Assert.Equal(5, result.Value!.TotalRows);
        Assert.Empty(result.Value.Items);
        Assert.False(result.Value.HasMore);
        Assert.Single(repo.CountCalls);
        Assert.Empty(repo.ListCalls);
    }

    [Fact]
    public async Task Has_more_and_flags_forward_accurately_to_repository()
    {
        var item1 = CreateAlertItem();
        var item2 = CreateAlertItem();
        var repo = new FreshnessRepositoryFake { TotalRows = 5, Items = [item1, item2] };
        var sut = CreateSut(repo, ownerA);

        var input = new InventoryFreshnessQuery(
            Ingredients: [new IngredientIdentity("Malt", null)],
            AsOfDate: new DateOnly(2026, 12, 6),
            ExpiringWithinDays: 14,
            IncludeExpired: true,
            IncludeExpiringSoon: false,
            IncludeOpen: true,
            IncludeMilled: false,
            IncludeEmpty: true,
            IncludeArchived: true,
            Offset: 1,
            Limit: 2
        );

        var result = await sut.ListFreshnessAlertsAsync(input);

        Assert.True(result.IsSuccess);
        var page = result.Value!;
        Assert.True(page.HasMore);
        Assert.Equal(5, page.TotalRows);
        Assert.Equal(2, page.Items.Count);
        var listCall = Assert.Single(repo.ListCalls);
        Assert.Equal(ownerA, listCall.OwnerId);
        Assert.Equal(new DateOnly(2026, 12, 20), listCall.Filter.ExpiringCutoffDate);
        Assert.True(listCall.Filter.IncludeExpired);
        Assert.False(listCall.Filter.IncludeExpiringSoon);
        Assert.True(listCall.Filter.IncludeOpen);
        Assert.False(listCall.Filter.IncludeMilled);
        Assert.True(listCall.Filter.IncludeEmpty);
        Assert.True(listCall.Filter.IncludeArchived);
        Assert.Equal(1, listCall.Filter.Offset);
        Assert.Equal(2, listCall.Filter.Limit);
        Assert.Single(listCall.Filter.Ingredients!);
    }

    private static InventoryFreshnessQueries CreateSut(
        FreshnessRepositoryFake repo,
        Guid userId,
        DateTimeOffset? utcNow = null
    ) =>
        new(
            repo,
            new QueryAccessService(new ActorFake(userId)),
            new QueryRequestValidator(),
            new FixedTimeProvider(
                utcNow ?? new DateTimeOffset(2026, 12, 6, 12, 0, 0, TimeSpan.Zero)
            )
        );

    private static InventoryFreshnessAlertItem CreateAlertItem() =>
        new(
            new InventoryPackageSummary(
                Guid.NewGuid(),
                new IngredientIdentity("Malt", Guid.NewGuid()),
                "Pilsner",
                "Weyermann Pilsner",
                100m,
                "g",
                "Open",
                null,
                new DateOnly(2026, 11, 1),
                new DateOnly(2026, 12, 20),
                new DateTimeOffset(2026, 10, 1, 0, 0, 0, TimeSpan.Zero),
                null,
                1L
            ),
            null,
            null,
            null,
            false,
            true,
            true,
            false,
            14,
            35,
            null
        );

    private sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private sealed class FreshnessRepositoryFake : IInventoryFreshnessRepository
    {
        public string? TimeZone { get; set; }
        public int TotalRows { get; set; }
        public IReadOnlyList<InventoryFreshnessAlertItem> Items { get; set; } = [];
        public List<Guid> TimeZoneCalls { get; } = [];
        public List<(Guid OwnerId, InventoryFreshnessFilter Filter)> CountCalls { get; } = [];
        public List<(Guid OwnerId, InventoryFreshnessFilter Filter)> ListCalls { get; } = [];

        public Task<string?> GetOwnerTimeZoneAsync(
            Guid ownerId,
            CancellationToken cancellationToken = default
        )
        {
            this.TimeZoneCalls.Add(ownerId);
            return Task.FromResult(this.TimeZone);
        }

        public Task<int> CountFreshnessAlertsAsync(
            Guid ownerId,
            InventoryFreshnessFilter filter,
            CancellationToken cancellationToken = default
        )
        {
            this.CountCalls.Add((ownerId, filter));
            return Task.FromResult(this.TotalRows);
        }

        public Task<IReadOnlyList<InventoryFreshnessAlertItem>> ListFreshnessAlertsAsync(
            Guid ownerId,
            InventoryFreshnessFilter filter,
            CancellationToken cancellationToken = default
        )
        {
            this.ListCalls.Add((ownerId, filter));
            return Task.FromResult(this.Items);
        }
    }
}
