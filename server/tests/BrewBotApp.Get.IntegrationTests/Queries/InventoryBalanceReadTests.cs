using BrewBotApp.Application.Common.Models.Ingredients;
using BrewBotApp.Application.Inventory.Models.Queries;
using BrewBotApp.TestSupport.Fixtures.Reads;
using Xunit;

namespace BrewBotApp.Get.IntegrationTests.Queries;

public sealed class InventoryBalanceReadTests : IClassFixture<PersistentGetFixture>
{
    private readonly PersistentGetFixture fixture;
    private readonly Xunit.Abstractions.ITestOutputHelper output;

    public InventoryBalanceReadTests(
        PersistentGetFixture fixture,
        Xunit.Abstractions.ITestOutputHelper output
    )
    {
        this.fixture = fixture;
        this.output = output;
        this.output.WriteLine($"DOTNET_WORKER_PROCESSOR_COUNT={Environment.ProcessorCount}");
    }

    [Fact]
    [Trait("GetScenario", "inventory.summary")]
    public async Task Summary_balances_are_isolated_to_trusted_owner()
    {
        var queriesA = this.fixture.InventoryQueriesFor(
            ReadFixtureIds.OwnerA,
            out var recorderA,
            out var contextA
        );
        var resultA = await queriesA.GetCommonAsync(new InventoryCommonQuery());

        Assert.True(resultA.IsSuccess);
        Assert.Equal(2, recorderA.Commands.Count);
        recorderA.AssertZeroMutations();
        Assert.Empty(contextA.ChangeTracker.Entries());

        var itemsA = resultA.Value!.Items;
        Assert.NotEmpty(itemsA);

        // Owner A's Vienna Malt (200g) rolls up under RootMalt
        var baseMaltBalance = itemsA.FirstOrDefault(x =>
            x.RootIngredient.CanonicalIngredientId == ReadFixtureIds.RootMalt
            && x.RootIngredient.IngredientKind == "Malt"
        );
        Assert.NotNull(baseMaltBalance);
        Assert.Equal(200m, baseMaltBalance.Amount);
        Assert.Equal(1, baseMaltBalance.PackageCount);
        Assert.Equal("g", baseMaltBalance.Unit);

        // Pilsner Malt from Unified dictionary has ParentId null and rolls up as its own root: 1550g across 3 packages (1000g, 500g, 50g kind-mismatch)
        var pilsnerBalance = itemsA.FirstOrDefault(x =>
            x.RootIngredient.CanonicalIngredientId == ReadFixtureIds.PilsnerMalt
            && x.RootIngredient.IngredientKind == "Malt"
        );
        Assert.NotNull(pilsnerBalance);
        Assert.Equal(1550m, pilsnerBalance.Amount);
        Assert.Equal(3, pilsnerBalance.PackageCount);
        Assert.Equal("g", pilsnerBalance.Unit);

        var nestedHopRoot = Assert.Single(
            itemsA,
            x => x.RootIngredient.CanonicalIngredientId == ReadFixtureIds.InactiveNobleHops
        );
        Assert.Equal(75m, nestedHopRoot.Amount);
        Assert.Equal(1, nestedHopRoot.PackageCount);

        // Query for Owner B directly: exactly 3000g across 1 package under PilsnerMalt root
        var queriesB = this.fixture.InventoryQueriesFor(
            ReadFixtureIds.OwnerB,
            out var recorderB,
            out var contextB
        );
        var resultB = await queriesB.GetCommonAsync(new InventoryCommonQuery());

        Assert.True(resultB.IsSuccess);
        Assert.Equal(2, recorderB.Commands.Count);
        recorderB.AssertZeroMutations();
        Assert.Empty(contextB.ChangeTracker.Entries());

        var pilsnerB = Assert.Single(resultB.Value!.Items);
        Assert.Equal(ReadFixtureIds.PilsnerMalt, pilsnerB.RootIngredient.CanonicalIngredientId);
        Assert.Equal(3000m, pilsnerB.Amount);
        Assert.Equal(1, pilsnerB.PackageCount);
    }

    [Fact]
    [Trait("GetScenario", "inventory.summary")]
    public async Task Summary_balances_include_empty_packages_when_requested()
    {
        var queries = this.fixture.InventoryQueriesFor(
            ReadFixtureIds.OwnerA,
            out var recorder,
            out var context
        );
        var withoutEmpty = await queries.GetCommonAsync(
            new InventoryCommonQuery(IncludeEmpty: false)
        );
        Assert.True(withoutEmpty.IsSuccess);
        Assert.Equal(2, recorder.Commands.Count);
        recorder.AssertZeroMutations();
        Assert.Empty(context.ChangeTracker.Entries());

        var maltWithoutEmpty = withoutEmpty.Value!.Items.First(x =>
            x.RootIngredient.CanonicalIngredientId == ReadFixtureIds.PilsnerMalt
        );
        Assert.Equal(3, maltWithoutEmpty.PackageCount);
        Assert.Equal(1550m, maltWithoutEmpty.Amount);

        recorder.Reset();
        var withEmpty = await queries.GetCommonAsync(new InventoryCommonQuery(IncludeEmpty: true));
        Assert.True(withEmpty.IsSuccess);
        Assert.Equal(2, recorder.Commands.Count);
        recorder.AssertZeroMutations();
        Assert.Empty(context.ChangeTracker.Entries());

        var maltWithEmpty = withEmpty.Value!.Items.First(x =>
            x.RootIngredient.CanonicalIngredientId == ReadFixtureIds.PilsnerMalt
        );
        // Empty package increases package count by exactly 1 without changing total amount
        Assert.Equal(4, maltWithEmpty.PackageCount);
        Assert.Equal(1550m, maltWithEmpty.Amount);
    }

    [Fact]
    [Trait("GetScenario", "inventory.detailed")]
    public async Task Detailed_balances_are_isolated_to_trusted_owner()
    {
        var queriesA = this.fixture.InventoryQueriesFor(
            ReadFixtureIds.OwnerA,
            out var recorderA,
            out var contextA
        );
        var resultA = await queriesA.GetDetailedAsync(
            new InventoryDetailedQuery(
                Ingredients: [new IngredientIdentity("Malt", ReadFixtureIds.PilsnerMalt)]
            )
        );

        Assert.True(resultA.IsSuccess);
        Assert.Single(recorderA.Commands);
        recorderA.AssertZeroMutations();
        Assert.Empty(contextA.ChangeTracker.Entries());

        var pageA = resultA.Value!;
        // Exactly 1 aggregated balance for Malt Pilsner across 3 packages (1000g, 500g, 50g) = 1550g
        var pilsnerA = Assert.Single(pageA.Items);
        Assert.Null(pilsnerA.InventoryItemId); // Mapped balance has null package ID
        Assert.Equal("Ячменный солод Pilsner (~3-4 EBC)", pilsnerA.Name);
        Assert.Equal("Malt", pilsnerA.Ingredient.IngredientKind);
        Assert.Equal(ReadFixtureIds.PilsnerMalt, pilsnerA.Ingredient.CanonicalIngredientId);
        Assert.Equal(1550m, pilsnerA.Amount);
        Assert.Equal(3, pilsnerA.PackageCount);
        Assert.Equal("g", pilsnerA.Unit);

        // Owner B's 3000g package is strictly isolated to Owner B
        var queriesB = this.fixture.InventoryQueriesFor(
            ReadFixtureIds.OwnerB,
            out var recorderB,
            out var contextB
        );
        var resultB = await queriesB.GetDetailedAsync(
            new InventoryDetailedQuery(
                Ingredients: [new IngredientIdentity("Malt", ReadFixtureIds.PilsnerMalt)]
            )
        );

        Assert.True(resultB.IsSuccess);
        Assert.Single(recorderB.Commands);
        recorderB.AssertZeroMutations();
        Assert.Empty(contextB.ChangeTracker.Entries());

        var pageB = resultB.Value!;
        var pilsnerB = Assert.Single(pageB.Items);
        Assert.Null(pilsnerB.InventoryItemId);
        Assert.Equal(3000m, pilsnerB.Amount);
        Assert.Equal(1, pilsnerB.PackageCount);
    }

    [Fact]
    [Trait("GetScenario", "inventory.detailed")]
    public async Task Detailed_balances_separate_stored_kind_mismatch()
    {
        var queries = this.fixture.InventoryQueriesFor(
            ReadFixtureIds.OwnerA,
            out var recorder,
            out var context
        );

        // 1. Querying balances for Hop with Pilsner Malt canonical ID yields 0 balances
        // because balances roll up under canonical kind (Malt), not stored kind (Hop).
        var resultHop = await queries.GetDetailedAsync(
            new InventoryDetailedQuery(
                Ingredients: [new IngredientIdentity("Hop", ReadFixtureIds.PilsnerMalt)]
            )
        );

        Assert.True(resultHop.IsSuccess);
        Assert.Single(recorder.Commands);
        recorder.AssertZeroMutations();
        Assert.Empty(context.ChangeTracker.Entries());
        Assert.Empty(resultHop.Value!.Items);
        Assert.Equal(0, resultHop.Value.TotalRows);

        // 2. Querying with both mismatched pair and canonical pair resolves exactly the canonical balance without duplication
        recorder.Reset();
        var resultMixed = await queries.GetDetailedAsync(
            new InventoryDetailedQuery(
                Ingredients:
                [
                    new IngredientIdentity("Hop", ReadFixtureIds.PilsnerMalt),
                    new IngredientIdentity("Malt", ReadFixtureIds.PilsnerMalt),
                ]
            )
        );

        Assert.True(resultMixed.IsSuccess);
        Assert.Single(recorder.Commands);
        recorder.AssertZeroMutations();
        Assert.Empty(context.ChangeTracker.Entries());

        var item = Assert.Single(resultMixed.Value!.Items);
        Assert.Equal(ReadFixtureIds.PilsnerMalt, item.Ingredient.CanonicalIngredientId);
        Assert.Equal("Malt", item.Ingredient.IngredientKind);
        Assert.Equal(1550m, item.Amount);
        Assert.Equal(3, item.PackageCount);
    }

    [Fact]
    [Trait("GetScenario", "inventory.detailed")]
    public async Task Detailed_balances_return_package_id_for_unmapped_stock()
    {
        var queries = this.fixture.InventoryQueriesFor(
            ReadFixtureIds.OwnerA,
            out var recorder,
            out var context
        );

        var result = await queries.GetDetailedAsync(
            new InventoryDetailedQuery(Ingredients: [new IngredientIdentity("Malt", null)])
        );

        Assert.True(result.IsSuccess);
        Assert.Single(recorder.Commands);
        recorder.AssertZeroMutations();
        Assert.Empty(context.ChangeTracker.Entries());

        var unmapped = Assert.Single(
            result.Value!.Items,
            x => x.Ingredient.CanonicalIngredientId == null
        );
        Assert.Equal(ReadFixtureIds.OwnerAUnmappedPackage, unmapped.InventoryItemId);
        Assert.Equal("Unmapped Farm Malt", unmapped.Name);
        Assert.Equal("Malt", unmapped.Ingredient.IngredientKind);
        Assert.Equal(500m, unmapped.Amount);
        Assert.Equal(1, unmapped.PackageCount);
    }

    [Fact]
    [Trait("GetScenario", "inventory.detailed")]
    public async Task Detailed_balances_support_pagination_and_beyond_end()
    {
        var queries = this.fixture.InventoryQueriesFor(
            ReadFixtureIds.OwnerA,
            out var recorder,
            out var context
        );

        var page1 = await queries.GetDetailedAsync(new InventoryDetailedQuery(Limit: 1, Offset: 0));
        Assert.True(page1.IsSuccess);
        Assert.Single(page1.Value!.Items);
        Assert.True(page1.Value.HasMore);
        Assert.Single(recorder.Commands);
        recorder.AssertZeroMutations();
        Assert.Empty(context.ChangeTracker.Entries());

        recorder.Reset();
        var pageBeyond = await queries.GetDetailedAsync(
            new InventoryDetailedQuery(Limit: 1, Offset: 1000)
        );
        Assert.True(pageBeyond.IsSuccess);
        Assert.Empty(pageBeyond.Value!.Items);
        Assert.False(pageBeyond.Value.HasMore);
        Assert.Single(recorder.Commands);
        recorder.AssertZeroMutations();
        Assert.Empty(context.ChangeTracker.Entries());
    }
}
