using BrewBotApp.Application.Common.Models.Ingredients;
using BrewBotApp.Application.Common.Queries;
using BrewBotApp.Application.Inventory.Models.Filters;
using BrewBotApp.Application.Inventory.Models.Queries;
using BrewBotApp.TestSupport.Fixtures.Reads;
using Xunit;

namespace BrewBotApp.Get.IntegrationTests.Queries;

public sealed class InventoryPackageReadTests : IClassFixture<PersistentGetFixture>
{
    private readonly PersistentGetFixture fixture;
    private readonly Xunit.Abstractions.ITestOutputHelper output;

    public InventoryPackageReadTests(
        PersistentGetFixture fixture,
        Xunit.Abstractions.ITestOutputHelper output
    )
    {
        this.fixture = fixture;
        this.output = output;
        this.output.WriteLine($"DOTNET_WORKER_PROCESSOR_COUNT={Environment.ProcessorCount}");
    }

    [Fact]
    [Trait("GetScenario", "inventory.packages")]
    public async Task Package_card_is_scoped_to_the_trusted_owner()
    {
        var queries = this.fixture.PackageQueriesFor(
            ReadFixtureIds.OwnerA,
            out var recorder,
            out var context
        );
        var foreign = await queries.GetPackageAsync(
            new InventoryPackageQuery(ReadFixtureIds.OwnerBPackage)
        );

        Assert.False(foreign.IsSuccess);
        Assert.Equal(QueryFailureKind.NotFound, foreign.Error!.Kind);
        Assert.Single(recorder.Commands);
        recorder.AssertZeroMutations();
        Assert.Empty(context.ChangeTracker.Entries());
    }

    [Fact]
    [Trait("GetScenario", "inventory.packages")]
    public async Task Package_card_returns_correct_details_for_owned_package()
    {
        var queries = this.fixture.PackageQueriesFor(
            ReadFixtureIds.OwnerA,
            out var recorder,
            out var context
        );
        var result = await queries.GetPackageAsync(
            new InventoryPackageQuery(ReadFixtureIds.OwnerAPilsnerPackage1)
        );

        Assert.True(result.IsSuccess);
        var details = result.Value!;
        Assert.Equal(ReadFixtureIds.OwnerAPilsnerPackage1, details.Package.Id);
        Assert.Equal("Pilsner Malt Package 1", details.Package.OriginalName);
        Assert.Equal("Sealed", details.Package.PackageState);
        Assert.Equal(1000m, details.Package.CurrentAmount);
        Assert.Equal(ReadFixtureIds.PilsnerMalt, details.Package.Ingredient.CanonicalIngredientId);

        Assert.Single(recorder.Commands);
        recorder.AssertZeroMutations();
        Assert.Empty(context.ChangeTracker.Entries());
    }

    [Fact]
    [Trait("GetScenario", "inventory.packages")]
    public async Task Package_list_filters_by_canonical_ingredient()
    {
        var queries = this.fixture.PackageQueriesFor(
            ReadFixtureIds.OwnerA,
            out var recorder,
            out var context
        );
        var result = await queries.ListPackagesAsync(
            new InventoryPackageFilter(
                Ingredients: [new IngredientIdentity("Malt", ReadFixtureIds.PilsnerMalt)]
            )
        );

        Assert.True(result.IsSuccess);
        var page = result.Value!;
        // Exactly 3 packages for Owner A under (Malt, PilsnerMalt): Sealed 1000g, Open 500g, Open 0g (empty)
        Assert.Equal(3, page.Items.Count);
        Assert.Contains(
            page.Items,
            p =>
                p.Id == ReadFixtureIds.OwnerAPilsnerPackage1
                && p.CurrentAmount == 1000m
                && p.PackageState == "Sealed"
        );
        Assert.Contains(
            page.Items,
            p =>
                p.Id == ReadFixtureIds.OwnerAPilsnerPackage2
                && p.CurrentAmount == 500m
                && p.PackageState == "Open"
        );
        Assert.Contains(
            page.Items,
            p =>
                p.Id == ReadFixtureIds.OwnerAEmptyPackage
                && p.CurrentAmount == 0m
                && p.PackageState == "Open"
        );

        Assert.Equal(2, recorder.Commands.Count);
        recorder.AssertZeroMutations();
        Assert.Empty(context.ChangeTracker.Entries());
    }

    [Fact]
    [Trait("GetScenario", "inventory.packages")]
    public async Task Package_list_separates_stored_kind_mismatch()
    {
        var queries = this.fixture.PackageQueriesFor(
            ReadFixtureIds.OwnerA,
            out var recorder,
            out var context
        );
        var result = await queries.ListPackagesAsync(
            new InventoryPackageFilter(
                Ingredients: [new IngredientIdentity("Hop", ReadFixtureIds.PilsnerMalt)]
            )
        );

        Assert.True(result.IsSuccess);
        var page = result.Value!;
        var singleMismatch = Assert.Single(page.Items);
        Assert.Equal(ReadFixtureIds.OwnerAKindMismatchPackage, singleMismatch.Id);
        Assert.Equal(50m, singleMismatch.CurrentAmount);
        Assert.Equal("Hop", singleMismatch.Ingredient.IngredientKind);
        Assert.Equal(ReadFixtureIds.PilsnerMalt, singleMismatch.Ingredient.CanonicalIngredientId);

        Assert.Equal(2, recorder.Commands.Count);
        recorder.AssertZeroMutations();
        Assert.Empty(context.ChangeTracker.Entries());
    }

    [Fact]
    [Trait("GetScenario", "inventory.packages")]
    public async Task Package_list_supports_paging()
    {
        var queries = this.fixture.PackageQueriesFor(
            ReadFixtureIds.OwnerA,
            out var recorder,
            out var context
        );

        var page1 = await queries.ListPackagesAsync(
            new InventoryPackageFilter(Limit: 2, Offset: 0)
        );
        Assert.True(page1.IsSuccess);
        Assert.Equal(2, page1.Value!.Items.Count);
        Assert.True(page1.Value.HasMore);

        recorder.Reset();
        var pageBeyond = await queries.ListPackagesAsync(
            new InventoryPackageFilter(Limit: 2, Offset: 1000)
        );
        Assert.True(pageBeyond.IsSuccess);
        Assert.Empty(pageBeyond.Value!.Items);
        Assert.False(pageBeyond.Value.HasMore);

        Assert.Equal(2, recorder.Commands.Count);
        recorder.AssertZeroMutations();
        Assert.Empty(context.ChangeTracker.Entries());
    }

    [Fact]
    [Trait("GetScenario", "inventory.packages")]
    public async Task Package_list_filters_archived_and_overlapping_selections()
    {
        var queries = this.fixture.PackageQueriesFor(
            ReadFixtureIds.OwnerA,
            out var recorder,
            out var context
        );
        var activeOnly = await queries.ListPackagesAsync(
            new InventoryPackageFilter(
                Ingredients: [new IngredientIdentity("Malt", ReadFixtureIds.ViennaMalt)]
            )
        );

        Assert.True(activeOnly.IsSuccess);
        Assert.Equal(2, recorder.Commands.Count);
        Assert.Equal(ReadFixtureIds.OwnerAViennaPackage, Assert.Single(activeOnly.Value!.Items).Id);
        Assert.DoesNotContain(activeOnly.Value.Items, item => item.ArchivedAt is not null);
        recorder.AssertZeroMutations();
        Assert.Empty(context.ChangeTracker.Entries());

        recorder.Reset();
        var withArchived = await queries.ListPackagesAsync(
            new InventoryPackageFilter(
                Ingredients: [new IngredientIdentity("Malt", ReadFixtureIds.ViennaMalt)],
                IncludeArchived: true
            )
        );
        Assert.True(withArchived.IsSuccess);
        Assert.Equal(2, recorder.Commands.Count);
        Assert.Equal(2, withArchived.Value!.Items.Count);
        Assert.Contains(
            withArchived.Value.Items,
            item => item.Id == ReadFixtureIds.OwnerAArchivedPackage
        );
        Assert.Contains(
            withArchived.Value.Items,
            item => item.Id == ReadFixtureIds.OwnerAViennaPackage
        );
        recorder.AssertZeroMutations();
        Assert.Empty(context.ChangeTracker.Entries());

        recorder.Reset();
        var overlapping = await queries.ListPackagesAsync(
            new InventoryPackageFilter(
                Ingredients:
                [
                    new IngredientIdentity(null, ReadFixtureIds.PilsnerMalt),
                    new IngredientIdentity("Hop", ReadFixtureIds.PilsnerMalt),
                ]
            )
        );
        Assert.True(overlapping.IsSuccess);
        Assert.Equal(2, recorder.Commands.Count);
        Assert.Equal(4, overlapping.Value!.Items.Count);
        Assert.Equal(
            1,
            overlapping.Value.Items.Count(item =>
                item.Id == ReadFixtureIds.OwnerAKindMismatchPackage
            )
        );
        recorder.AssertZeroMutations();
        Assert.Empty(context.ChangeTracker.Entries());
    }
}
