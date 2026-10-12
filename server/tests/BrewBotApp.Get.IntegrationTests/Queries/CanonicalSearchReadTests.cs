using BrewBotApp.Application.Canonical.Models.Queries;
using BrewBotApp.Application.Canonical.Models.Results;
using BrewBotApp.Application.Common.Models.Ingredients;
using BrewBotApp.Application.Inventory.Models.Filters;
using BrewBotApp.TestSupport.Fixtures.Reads;
using Xunit;

namespace BrewBotApp.Get.IntegrationTests.Queries;

public sealed class CanonicalSearchReadTests : IClassFixture<PersistentGetFixture>
{
    private readonly PersistentGetFixture fixture;
    private readonly Xunit.Abstractions.ITestOutputHelper output;

    public CanonicalSearchReadTests(
        PersistentGetFixture fixture,
        Xunit.Abstractions.ITestOutputHelper output
    )
    {
        this.fixture = fixture;
        this.output = output;
        this.output.WriteLine($"DOTNET_WORKER_PROCESSOR_COUNT={Environment.ProcessorCount}");
    }

    [Fact]
    [Trait("GetScenario", "canonical.search")]
    public async Task Search_by_exact_canonical_name_finds_unique_ingredient()
    {
        var queries = this.fixture.CanonicalQueriesFor(
            ReadFixtureIds.OwnerA,
            out var recorder,
            out var context
        );
        var result = await queries.SearchAsync(new CanonicalIngredientSearchQuery("Magnum"));

        Assert.True(result.IsSuccess);
        var page = result.Value!;
        Assert.Equal(CanonicalIngredientMatchStatus.Unique, page.MatchStatus);
        Assert.Equal(1, page.TotalRows);
        var match = Assert.Single(page.Items);
        Assert.Equal(ReadFixtureIds.MagnumHop, match.Ingredient.CanonicalIngredientId);
        Assert.Equal("Magnum", match.Name);

        Assert.Equal(2, recorder.Commands.Count);
        recorder.AssertZeroMutations();
        Assert.Empty(context.ChangeTracker.Entries());
    }

    [Fact]
    [Trait("GetScenario", "canonical.search")]
    public async Task Search_by_alias_finds_unique_ingredient()
    {
        var queries = this.fixture.CanonicalQueriesFor(
            ReadFixtureIds.OwnerA,
            out var recorder,
            out var context
        );
        var result = await queries.SearchAsync(new CanonicalIngredientSearchQuery("Пилснер"));

        Assert.True(result.IsSuccess);
        var page = result.Value!;
        Assert.Equal(CanonicalIngredientMatchStatus.Unique, page.MatchStatus);
        Assert.Equal(1, page.TotalRows);
        var match = Assert.Single(page.Items);
        Assert.Equal(ReadFixtureIds.PilsnerMalt, match.Ingredient.CanonicalIngredientId);
        Assert.Equal("Ячменный солод Pilsner (~3-4 EBC)", match.Name);

        Assert.Equal(2, recorder.Commands.Count);
        recorder.AssertZeroMutations();
        Assert.Empty(context.ChangeTracker.Entries());
    }

    [Fact]
    [Trait("GetScenario", "canonical.search")]
    [Trait("GetScenario", "inventory.packages")]
    public async Task Alias_resolution_flows_into_owner_scoped_inventory_selection()
    {
        var canonicalQueries = this.fixture.CanonicalQueriesFor(
            ReadFixtureIds.OwnerA,
            out var canonicalRecorder,
            out var canonicalContext
        );
        var search = await canonicalQueries.SearchAsync(
            new CanonicalIngredientSearchQuery("Пилснер")
        );

        Assert.True(search.IsSuccess);
        var match = Assert.Single(search.Value!.Items);
        Assert.Equal(CanonicalIngredientMatchStatus.Unique, search.Value.MatchStatus);
        Assert.Equal(ReadFixtureIds.PilsnerMalt, match.Ingredient.CanonicalIngredientId);
        Assert.Equal(2, canonicalRecorder.Commands.Count);
        canonicalRecorder.AssertZeroMutations();
        Assert.Empty(canonicalContext.ChangeTracker.Entries());

        var inventoryQueries = this.fixture.PackageQueriesFor(
            ReadFixtureIds.OwnerA,
            out var inventoryRecorder,
            out var inventoryContext
        );
        var packages = await inventoryQueries.ListPackagesAsync(
            new InventoryPackageFilter(
                Ingredients:
                [
                    new IngredientIdentity(
                        match.Ingredient.IngredientKind,
                        match.Ingredient.CanonicalIngredientId
                    ),
                ]
            )
        );

        Assert.True(packages.IsSuccess);
        Assert.Equal(3, packages.Value!.Items.Count);
        Assert.Contains(
            packages.Value.Items,
            item => item.Id == ReadFixtureIds.OwnerAPilsnerPackage1
        );
        Assert.Contains(
            packages.Value.Items,
            item => item.Id == ReadFixtureIds.OwnerAPilsnerPackage2
        );
        Assert.Contains(packages.Value.Items, item => item.Id == ReadFixtureIds.OwnerAEmptyPackage);
        Assert.Equal(2, inventoryRecorder.Commands.Count);
        inventoryRecorder.AssertZeroMutations();
        Assert.Empty(inventoryContext.ChangeTracker.Entries());
    }

    [Fact]
    [Trait("GetScenario", "canonical.search")]
    public async Task Search_with_shared_alias_detects_ambiguity()
    {
        var queries = this.fixture.CanonicalQueriesFor(
            ReadFixtureIds.OwnerA,
            out var recorder,
            out var context
        );
        var result = await queries.SearchAsync(
            new CanonicalIngredientSearchQuery("SharedCollisionAlias")
        );

        Assert.True(result.IsSuccess);
        var page = result.Value!;
        Assert.Equal(CanonicalIngredientMatchStatus.Ambiguous, page.MatchStatus);
        Assert.Equal(2, page.TotalRows);
        Assert.Equal(2, page.Items.Count);

        var ids = page.Items.Select(x => x.Ingredient.CanonicalIngredientId).ToHashSet();
        Assert.Contains(ReadFixtureIds.SaazHop, ids);
        Assert.Contains(ReadFixtureIds.SharedAliasRow, ids);

        Assert.Equal(2, recorder.Commands.Count);
        recorder.AssertZeroMutations();
        Assert.Empty(context.ChangeTracker.Entries());
    }

    [Fact]
    [Trait("GetScenario", "canonical.search")]
    public async Task Search_with_real_ambiguous_alias_detects_ambiguity()
    {
        var queries = this.fixture.CanonicalQueriesFor(
            ReadFixtureIds.OwnerA,
            out var recorder,
            out var context
        );

        // 1. EXP 06277 matches Lotus and Sultana
        var expResult = await queries.SearchAsync(new CanonicalIngredientSearchQuery("EXP 06277"));
        Assert.True(expResult.IsSuccess);
        var expPage = expResult.Value!;
        Assert.Equal(CanonicalIngredientMatchStatus.Ambiguous, expPage.MatchStatus);
        Assert.Equal(2, expPage.TotalRows);
        Assert.Equal(2, expPage.Items.Count);
        var expIds = expPage.Items.Select(x => x.Ingredient.CanonicalIngredientId).ToHashSet();
        Assert.Contains(ReadFixtureIds.LotusHop, expIds);
        Assert.Contains(ReadFixtureIds.SultanaHop, expIds);

        recorder.Reset();
        // Limit = 1 preserves TotalRows = 2
        var expLimited = await queries.SearchAsync(
            new CanonicalIngredientSearchQuery("EXP 06277", Limit: 1)
        );
        Assert.True(expLimited.IsSuccess);
        Assert.Equal(CanonicalIngredientMatchStatus.Ambiguous, expLimited.Value!.MatchStatus);
        Assert.Equal(2, expLimited.Value.TotalRows);
        Assert.Single(expLimited.Value.Items);

        recorder.Reset();
        // 2. LALLEMAND WIT matches two yeast rows
        var witResult = await queries.SearchAsync(
            new CanonicalIngredientSearchQuery("LALLEMAND WIT")
        );
        Assert.True(witResult.IsSuccess);
        var witPage = witResult.Value!;
        Assert.Equal(CanonicalIngredientMatchStatus.Ambiguous, witPage.MatchStatus);
        Assert.Equal(2, witPage.TotalRows);
        Assert.Equal(2, witPage.Items.Count);
        var witIds = witPage.Items.Select(x => x.Ingredient.CanonicalIngredientId).ToHashSet();
        Assert.Contains(ReadFixtureIds.LallemandWit1, witIds);
        Assert.Contains(ReadFixtureIds.LallemandWit2, witIds);

        Assert.Equal(2, recorder.Commands.Count);
        recorder.AssertZeroMutations();
        Assert.Empty(context.ChangeTracker.Entries());
    }

    [Fact]
    [Trait("GetScenario", "canonical.search")]
    public async Task Search_preserves_ambiguity_and_parent_context_with_limited_pages()
    {
        var queries = this.fixture.CanonicalQueriesFor(
            ReadFixtureIds.OwnerA,
            out var recorder,
            out var context
        );
        var firstAmbiguousPage = await queries.SearchAsync(
            new CanonicalIngredientSearchQuery("SharedCollisionAlias", Limit: 1)
        );

        Assert.True(firstAmbiguousPage.IsSuccess);
        Assert.Equal(
            CanonicalIngredientMatchStatus.Ambiguous,
            firstAmbiguousPage.Value!.MatchStatus
        );
        Assert.Equal(2, firstAmbiguousPage.Value.TotalRows);
        var firstAmbiguousMatch = Assert.Single(firstAmbiguousPage.Value.Items);
        Assert.Equal(
            ReadFixtureIds.SharedAliasRow,
            firstAmbiguousMatch.Ingredient.CanonicalIngredientId
        );
        Assert.Equal(2, recorder.Commands.Count);
        recorder.AssertZeroMutations();
        Assert.Empty(context.ChangeTracker.Entries());

        recorder.Reset();
        var beyondAmbiguousPage = await queries.SearchAsync(
            new CanonicalIngredientSearchQuery("SharedCollisionAlias", Limit: 1, Offset: 2)
        );

        Assert.True(beyondAmbiguousPage.IsSuccess);
        Assert.Equal(
            CanonicalIngredientMatchStatus.Ambiguous,
            beyondAmbiguousPage.Value!.MatchStatus
        );
        Assert.Equal(2, beyondAmbiguousPage.Value.TotalRows);
        Assert.Empty(beyondAmbiguousPage.Value.Items);
        Assert.Equal(2, recorder.Commands.Count);
        recorder.AssertZeroMutations();
        Assert.Empty(context.ChangeTracker.Entries());

        recorder.Reset();
        var child = await queries.SearchAsync(new CanonicalIngredientSearchQuery("Synthetic Saaz"));

        Assert.True(child.IsSuccess);
        var childMatch = Assert.Single(child.Value!.Items);
        Assert.Equal(ReadFixtureIds.SaazHop, childMatch.Ingredient.CanonicalIngredientId);
        Assert.Equal(
            ReadFixtureIds.InactiveNobleHops,
            childMatch.ParentIngredient!.CanonicalIngredientId
        );
        Assert.Equal("Synthetic Noble Hops", childMatch.ParentName);
        Assert.Equal(2, recorder.Commands.Count);
        recorder.AssertZeroMutations();
        Assert.Empty(context.ChangeTracker.Entries());
    }

    [Fact]
    [Trait("GetScenario", "canonical.search")]
    public async Task Search_filters_inactive_ingredients_unless_explicitly_included()
    {
        var queries = this.fixture.CanonicalQueriesFor(
            ReadFixtureIds.OwnerA,
            out var recorder,
            out var context
        );

        // Synthetic Noble Hops is inactive
        var activeOnly = await queries.SearchAsync(
            new CanonicalIngredientSearchQuery("Synthetic Noble Hops", IncludeInactive: false)
        );
        Assert.True(activeOnly.IsSuccess);
        Assert.Equal(CanonicalIngredientMatchStatus.NoMatch, activeOnly.Value!.MatchStatus);
        Assert.Equal(0, activeOnly.Value.TotalRows);

        recorder.Reset();
        var withInactive = await queries.SearchAsync(
            new CanonicalIngredientSearchQuery("Synthetic Noble Hops", IncludeInactive: true)
        );
        Assert.True(withInactive.IsSuccess);
        Assert.Equal(CanonicalIngredientMatchStatus.Unique, withInactive.Value!.MatchStatus);
        Assert.Equal(1, withInactive.Value.TotalRows);
        Assert.Equal(
            ReadFixtureIds.InactiveNobleHops,
            withInactive.Value.Items[0].Ingredient.CanonicalIngredientId
        );

        Assert.Equal(2, recorder.Commands.Count);
        recorder.AssertZeroMutations();
        Assert.Empty(context.ChangeTracker.Entries());
    }

    [Fact]
    [Trait("GetScenario", "canonical.search")]
    public async Task Search_handles_punctuation_and_sql_injection_literals()
    {
        var queries = this.fixture.CanonicalQueriesFor(
            ReadFixtureIds.OwnerA,
            out var recorder,
            out var context
        );

        var puncResult = await queries.SearchAsync(new CanonicalIngredientSearchQuery("%_!\\\"'"));
        Assert.True(puncResult.IsSuccess);
        Assert.Equal(CanonicalIngredientMatchStatus.Unique, puncResult.Value!.MatchStatus);
        Assert.Equal(
            ReadFixtureIds.PunctuationMalt,
            puncResult.Value.Items[0].Ingredient.CanonicalIngredientId
        );

        recorder.Reset();
        var sqlResult = await queries.SearchAsync(
            new CanonicalIngredientSearchQuery("'; DROP TABLE users; --")
        );
        Assert.True(sqlResult.IsSuccess);
        Assert.Equal(CanonicalIngredientMatchStatus.Unique, sqlResult.Value!.MatchStatus);
        Assert.Equal(
            ReadFixtureIds.SqlLiteralIngredient,
            sqlResult.Value.Items[0].Ingredient.CanonicalIngredientId
        );

        Assert.Equal(2, recorder.Commands.Count);
        recorder.AssertZeroMutations();
        Assert.Empty(context.ChangeTracker.Entries());
    }

    [Fact]
    [Trait("GetScenario", "canonical.search")]
    public async Task Search_supports_pagination()
    {
        var queries = this.fixture.CanonicalQueriesFor(
            ReadFixtureIds.OwnerA,
            out var recorder,
            out var context
        );
        var page1 = await queries.SearchAsync(
            new CanonicalIngredientSearchQuery("Sibling Malt", Limit: 1, Offset: 0)
        );
        Assert.True(page1.IsSuccess);
        Assert.Single(page1.Value!.Items);
        Assert.True(page1.Value.TotalRows > 1);

        recorder.Reset();
        var pageBeyond = await queries.SearchAsync(
            new CanonicalIngredientSearchQuery("Sibling Malt", Limit: 1, Offset: 1000)
        );
        Assert.True(pageBeyond.IsSuccess);
        Assert.Empty(pageBeyond.Value!.Items);

        Assert.Equal(2, recorder.Commands.Count);
        recorder.AssertZeroMutations();
        Assert.Empty(context.ChangeTracker.Entries());
    }
}
