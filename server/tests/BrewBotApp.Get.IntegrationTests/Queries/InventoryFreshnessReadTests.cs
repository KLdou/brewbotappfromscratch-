using BrewBotApp.Application.Common.Models.Ingredients;
using BrewBotApp.Application.Common.Queries;
using BrewBotApp.Application.Inventory.Models.Queries;
using BrewBotApp.TestSupport.Fixtures.Reads;
using BrewBotApp.TestSupport.Postgres.Reads;
using Xunit;

namespace BrewBotApp.Get.IntegrationTests.Queries;

public sealed class InventoryFreshnessReadTests : IClassFixture<PersistentGetFixture>
{
    private const string expectedInventoryHistoryFixtureSha256 =
        "164d7721ea8c6dd623640c89492f5d7eac2ede49a95a8b9121c967f52a7d63df";

    private readonly PersistentGetFixture fixture;
    private readonly Xunit.Abstractions.ITestOutputHelper output;

    public InventoryFreshnessReadTests(
        PersistentGetFixture fixture,
        Xunit.Abstractions.ITestOutputHelper output
    )
    {
        this.fixture = fixture;
        this.output = output;
        this.output.WriteLine($"DOTNET_WORKER_PROCESSOR_COUNT={Environment.ProcessorCount}");
    }

    [Fact]
    [Trait("GetScenario", "inventory.freshness")]
    public async Task OwnerA_on_dec_1_returns_expired_open_and_expiring_soon_in_urgency_order_without_empty_archived_or_foreign()
    {
        this.AssertInventoryHistoryProfileActive();

        var queries = this.fixture.FreshnessQueriesFor(
            ReadFixtureIds.OwnerA,
            out var recorder,
            out var context
        );
        var query = new InventoryFreshnessQuery(
            AsOfDate: new DateOnly(2026, 12, 1),
            ExpiringWithinDays: 30
        );

        var result = await queries.ListFreshnessAlertsAsync(query);

        Assert.True(result.IsSuccess);
        var page = result.Value!;
        Assert.Equal(new DateOnly(2026, 12, 1), page.AsOfDate);
        Assert.Equal(30, page.ExpiringWithinDays);
        Assert.Equal(3, page.TotalRows);
        Assert.False(page.HasMore);
        Assert.Equal(
            [
                ReadFixtureIds.OwnerAPilsnerPackage2,
                ReadFixtureIds.OwnerAPilsnerPackage1,
                ReadFixtureIds.OwnerAViennaPackage,
            ],
            page.Items.Select(x => x.Package.Id)
        );

        var expiredOpen = page.Items[0];
        Assert.True(expiredOpen.IsExpired);
        Assert.False(expiredOpen.IsExpiringSoon);
        Assert.True(expiredOpen.IsOpen);
        Assert.False(expiredOpen.IsMilled);
        Assert.Equal(-1, expiredOpen.DaysUntilBestBefore);
        Assert.Equal(61, expiredOpen.DaysSinceOpened);
        Assert.Null(expiredOpen.DaysSinceMilled);

        var expiringPilsner = page.Items[1];
        Assert.False(expiringPilsner.IsExpired);
        Assert.True(expiringPilsner.IsExpiringSoon);
        Assert.False(expiringPilsner.IsOpen);
        Assert.Equal(30, expiringPilsner.DaysUntilBestBefore);

        Assert.Equal(2, recorder.SelectCount);
        VerifyReadBoundaries(recorder, context);
    }

    [Fact]
    [Trait("GetScenario", "inventory.freshness")]
    public async Task OwnerA_on_nov_15_excludes_packages_beyond_30_day_window_and_marks_nov_30_as_expiring_soon()
    {
        this.AssertInventoryHistoryProfileActive();

        var queries = this.fixture.FreshnessQueriesFor(
            ReadFixtureIds.OwnerA,
            out var recorder,
            out var context
        );
        var result = await queries.ListFreshnessAlertsAsync(
            new InventoryFreshnessQuery(
                AsOfDate: new DateOnly(2026, 11, 15),
                ExpiringWithinDays: 30
            )
        );

        Assert.True(result.IsSuccess);
        var item = Assert.Single(result.Value!.Items);
        Assert.Equal(ReadFixtureIds.OwnerAPilsnerPackage2, item.Package.Id);
        Assert.False(item.IsExpired);
        Assert.True(item.IsExpiringSoon);
        Assert.True(item.IsOpen);
        Assert.Equal(15, item.DaysUntilBestBefore);
        Assert.Equal(45, item.DaysSinceOpened);
        Assert.Equal(2, recorder.SelectCount);
        VerifyReadBoundaries(recorder, context);
    }

    [Fact]
    [Trait("GetScenario", "inventory.freshness")]
    public async Task Include_empty_include_archived_and_beyond_end_paging_enforce_scope_and_select_budget()
    {
        this.AssertInventoryHistoryProfileActive();

        var queries = this.fixture.FreshnessQueriesFor(
            ReadFixtureIds.OwnerA,
            out var recorder,
            out var context
        );
        var withEmptyAndArchived = await queries.ListFreshnessAlertsAsync(
            new InventoryFreshnessQuery(
                AsOfDate: new DateOnly(2026, 12, 1),
                ExpiringWithinDays: 30,
                IncludeEmpty: true,
                IncludeArchived: true
            )
        );

        Assert.True(withEmptyAndArchived.IsSuccess);
        Assert.Equal(5, withEmptyAndArchived.Value!.TotalRows);
        Assert.Contains(
            withEmptyAndArchived.Value.Items,
            x => x.Package.Id == ReadFixtureIds.OwnerAEmptyPackage && x.IsOpen
        );
        Assert.Contains(
            withEmptyAndArchived.Value.Items,
            x => x.Package.Id == ReadFixtureIds.OwnerAArchivedPackage && x.IsOpen
        );
        Assert.Equal(2, recorder.SelectCount);

        recorder.Reset();
        var beyondEnd = await queries.ListFreshnessAlertsAsync(
            new InventoryFreshnessQuery(
                AsOfDate: new DateOnly(2026, 12, 1),
                ExpiringWithinDays: 30,
                Offset: 10,
                Limit: 2
            )
        );
        Assert.True(beyondEnd.IsSuccess);
        Assert.Equal(3, beyondEnd.Value!.TotalRows);
        Assert.Empty(beyondEnd.Value.Items);
        Assert.False(beyondEnd.Value.HasMore);
        Assert.Equal(1, recorder.SelectCount);

        var ownerBQueries = this.fixture.FreshnessQueriesFor(
            ReadFixtureIds.OwnerB,
            out var recorderB,
            out var contextB
        );
        var ownerBResult = await ownerBQueries.ListFreshnessAlertsAsync(
            new InventoryFreshnessQuery(
                AsOfDate: new DateOnly(2026, 12, 1),
                ExpiringWithinDays: 30,
                IncludeEmpty: true,
                IncludeArchived: true
            )
        );
        Assert.True(ownerBResult.IsSuccess);
        Assert.Equal(0, ownerBResult.Value!.TotalRows);
        Assert.Empty(ownerBResult.Value.Items);
        Assert.Equal(1, recorderB.SelectCount);
        VerifyReadBoundaries(recorderB, contextB);
    }

    [Fact]
    [Trait("GetScenario", "inventory.freshness")]
    public async Task Pre_cancelled_invalid_and_unauthenticated_requests_execute_no_sql()
    {
        this.AssertInventoryHistoryProfileActive();

        var queries = this.fixture.FreshnessQueriesFor(
            ReadFixtureIds.OwnerA,
            out var recorder,
            out var context
        );
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            queries.ListFreshnessAlertsAsync(new InventoryFreshnessQuery(), cts.Token)
        );

        var nullQuery = await queries.ListFreshnessAlertsAsync(null!);
        var badWindow = await queries.ListFreshnessAlertsAsync(
            new InventoryFreshnessQuery(ExpiringWithinDays: -1)
        );
        var noCategories = await queries.ListFreshnessAlertsAsync(
            new InventoryFreshnessQuery(
                IncludeExpired: false,
                IncludeExpiringSoon: false,
                IncludeOpen: false,
                IncludeMilled: false
            )
        );
        var badIngredients = await queries.ListFreshnessAlertsAsync(
            new InventoryFreshnessQuery(Ingredients: [new IngredientIdentity(null, null)])
        );

        Assert.Equal("query", nullQuery.Error!.Field);
        Assert.Equal("ExpiringWithinDays", badWindow.Error!.Field);
        Assert.Equal("query", noCategories.Error!.Field);
        Assert.Equal("Ingredients[0]", badIngredients.Error!.Field);
        Assert.Empty(recorder.Commands);
        VerifyReadBoundaries(recorder, context);

        var anonQueries = this.fixture.FreshnessQueriesFor(
            Guid.Empty,
            out var anonRecorder,
            out var anonContext
        );
        var anonResult = await anonQueries.ListFreshnessAlertsAsync(new InventoryFreshnessQuery());
        Assert.False(anonResult.IsSuccess);
        Assert.Equal(QueryFailureKind.AuthenticationRequired, anonResult.Error!.Kind);
        Assert.Empty(anonRecorder.Commands);
        VerifyReadBoundaries(anonRecorder, anonContext);
    }

    private void AssertInventoryHistoryProfileActive()
    {
        Assert.NotNull(this.fixture.Identity);
        Assert.Equal(
            ReadFixtureProfiles
                .Resolve(ReadFixtureProfiles.InventoryHistoryId)
                .LoadExpectedManifest()
                .FixtureSha256,
            this.fixture.Identity!.FixtureSha256
        );
        Assert.Equal(expectedInventoryHistoryFixtureSha256, this.fixture.Identity.FixtureSha256);
    }

    private static void VerifyReadBoundaries(
        ReadCommandRecorder recorder,
        BrewBotApp.Infrastructure.Persistence.BrewBotDbContext context
    )
    {
        recorder.AssertZeroMutations();
        Assert.Empty(context.ChangeTracker.Entries());
        Assert.All(
            recorder.Commands,
            sql =>
            {
                Assert.DoesNotContain("domain_operation", sql, StringComparison.OrdinalIgnoreCase);
                Assert.DoesNotContain("app_user", sql, StringComparison.OrdinalIgnoreCase);
            }
        );
    }
}
