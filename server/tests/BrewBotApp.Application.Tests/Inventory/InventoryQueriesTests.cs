using BrewBotApp.Application.Canonical;
using BrewBotApp.Application.Common.Identity;
using BrewBotApp.Application.Inventory;
using BrewBotApp.Application.Inventory.Queries;

namespace BrewBotApp.Application.Tests.Inventory;

public sealed class InventoryQueriesTests
{
    [Fact]
    public async Task Common_uses_top_root_and_aggregates_before_paging()
    {
        var owner = Guid.NewGuid();
        var root = Guid.NewGuid();
        var middle = Guid.NewGuid();
        var leaf = Guid.NewGuid();
        var pale = Guid.NewGuid();
        var stock = new InventoryRepositoryFake([
            new(leaf, null, "Pilsner variety", "Malt", "g", 1500m, 2),
            new(pale, null, "Pale Ale", "Malt", "g", 200m, 1),
        ]);
        var hierarchy = new CanonicalHierarchyRepositoryFake([
            new(root, null, "Malt", "Base Malt"),
            new(middle, root, "Malt", "Pilsner"),
            new(leaf, middle, "Malt", "Pilsner variety"),
            new(pale, root, "Malt", "Pale Ale"),
        ]);
        var sut = new InventoryQueries(stock, hierarchy, new ActorFake(owner, true));

        var result = await sut.GetCommonAsync(new(Limit: 1));

        Assert.True(result.IsSuccess);
        var balance = Assert.Single(result.Value!.Items);
        Assert.Equal(root, balance.RootIngredientId);
        Assert.Equal(1700m, balance.Amount);
        Assert.Equal(3L, balance.PackageCount);
        Assert.Equal(1, result.Value.TotalRows);
        Assert.False(result.Value.HasMore);
        Assert.Equal(owner, Assert.Single(stock.Calls).OwnerId);
    }

    [Fact]
    public async Task Detailed_forwards_trusted_owner_and_filters_and_keeps_units_and_unmapped_identity()
    {
        var owner = Guid.NewGuid();
        var canonical = Guid.NewGuid();
        var packageOne = Guid.NewGuid();
        var packageTwo = Guid.NewGuid();
        var stock = new InventoryRepositoryFake([
            new(canonical, null, "Pilsner", "Malt", "g", 1500m, 2),
            new(null, packageOne, "Mystery", "OddKind", "g", 100m, 1),
            new(null, packageTwo, "Mystery", "OddKind", "g", 200m, 1),
            new(null, Guid.NewGuid(), "Yeast", "Yeast", "ml", 5m, 1),
            new(null, Guid.NewGuid(), "Yeast", "Yeast", "each", 2m, 1),
        ]);
        var sut = new InventoryQueries(
            stock,
            new CanonicalHierarchyRepositoryFake([]),
            new ActorFake(owner, true)
        );

        var result = await sut.GetDetailedAsync(new(IncludeArchived: true, IncludeEmpty: true));

        Assert.True(result.IsSuccess);
        Assert.Equal(5, result.Value!.TotalRows);
        Assert.Equal(
            new[] { "each", "ml" },
            result
                .Value.Items.Where(x => x.IngredientKind == "Yeast")
                .Select(x => x.Unit)
                .Order(StringComparer.Ordinal)
                .ToArray()
        );
        Assert.Equal(2, result.Value.Items.Count(x => x.Name == "Mystery"));
        Assert.All(stock.Calls, call => Assert.Equal(owner, call.OwnerId));
        Assert.Equal(
            (true, true),
            (
                Assert.Single(stock.Calls).Filter.IncludeArchived,
                Assert.Single(stock.Calls).Filter.IncludeEmpty
            )
        );
    }

    [Fact]
    public async Task Common_rejects_subject_filters_before_repository_calls()
    {
        var stock = new InventoryRepositoryFake([]);
        var sut = new InventoryQueries(
            stock,
            new CanonicalHierarchyRepositoryFake([]),
            new ActorFake(Guid.NewGuid(), true)
        );

        var byKind = await sut.GetCommonAsync(new(IngredientKind: "Hop"));
        var byIngredient = await sut.GetCommonAsync(new(CanonicalIngredientId: Guid.NewGuid()));

        Assert.Equal("IngredientKind", byKind.Error!.Field);
        Assert.Equal("CanonicalIngredientId", byIngredient.Error!.Field);
        Assert.Empty(stock.Calls);
    }

    [Fact]
    public async Task Detailed_rejects_invalid_request_and_empty_actor_without_repository_calls()
    {
        var stock = new InventoryRepositoryFake([]);
        var sut = new InventoryQueries(
            stock,
            new CanonicalHierarchyRepositoryFake([]),
            new ActorFake(Guid.NewGuid(), true)
        );

        var invalid = await sut.GetDetailedAsync(new(IngredientKind: " malt ", Offset: -1));
        var noActor = await new InventoryQueries(
            stock,
            new CanonicalHierarchyRepositoryFake([]),
            new ActorFake(Guid.Empty, true)
        ).GetDetailedAsync(new());

        Assert.Equal("IngredientKind", invalid.Error!.Field);
        Assert.Equal(
            BrewBotApp.Application.Common.Queries.QueryFailureKind.AuthenticationRequired,
            noActor.Error!.Kind
        );
        Assert.Empty(stock.Calls);
    }

    [Fact]
    public async Task Detailed_reports_first_invalid_field_in_contract_order()
    {
        var stock = new InventoryRepositoryFake([]);
        var sut = new InventoryQueries(
            stock,
            new CanonicalHierarchyRepositoryFake([]),
            new ActorFake(Guid.NewGuid(), true)
        );

        var nullQuery = await sut.GetDetailedAsync(null!);
        var invalidLimit = await sut.GetDetailedAsync(new(Limit: 201));
        var invalidOffset = await sut.GetDetailedAsync(new(Offset: -1, Limit: 201));

        Assert.Equal("query", nullQuery.Error!.Field);
        Assert.Equal("Limit", invalidLimit.Error!.Field);
        Assert.Equal("Offset", invalidOffset.Error!.Field);
        Assert.Empty(stock.Calls);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("Unknown")]
    public async Task Detailed_rejects_empty_whitespace_and_unknown_kinds_as_invalid_requests(
        string kind
    )
    {
        var stock = new InventoryRepositoryFake([]);
        var sut = new InventoryQueries(
            stock,
            new CanonicalHierarchyRepositoryFake([]),
            new ActorFake(Guid.NewGuid(), true)
        );

        var result = await sut.GetDetailedAsync(new(IngredientKind: kind));

        Assert.Equal(
            BrewBotApp.Application.Common.Queries.QueryFailureKind.InvalidRequest,
            result.Error!.Kind
        );
        Assert.Equal("IngredientKind", result.Error.Field);
        Assert.Empty(stock.Calls);
    }

    [Fact]
    public async Task Detailed_rejects_zero_limit_as_invalid_request()
    {
        var stock = new InventoryRepositoryFake([]);
        var result = await new InventoryQueries(
            stock,
            new CanonicalHierarchyRepositoryFake([]),
            new ActorFake(Guid.NewGuid(), true)
        ).GetDetailedAsync(new(Limit: 0));

        Assert.Equal(
            BrewBotApp.Application.Common.Queries.QueryFailureKind.InvalidRequest,
            result.Error!.Kind
        );
        Assert.Equal("Limit", result.Error.Field);
        Assert.Empty(stock.Calls);
    }

    [Theory]
    [InlineData("Malt")]
    [InlineData("Hop")]
    [InlineData("Yeast")]
    [InlineData("WaterAddition")]
    [InlineData("Adjunct")]
    [InlineData("FiningOrProcessingAid")]
    [InlineData("Other")]
    public async Task Detailed_accepts_and_forwards_each_supported_kind(string kind)
    {
        var stock = new InventoryRepositoryFake([]);
        var result = await new InventoryQueries(
            stock,
            new CanonicalHierarchyRepositoryFake([]),
            new ActorFake(Guid.NewGuid(), true)
        ).GetDetailedAsync(new(IngredientKind: kind));

        Assert.True(result.IsSuccess);
        Assert.Equal(kind, Assert.Single(stock.Calls).Filter.IngredientKind);
    }

    [Fact]
    public async Task Successful_detailed_reads_actor_once_and_never_reads_hierarchy()
    {
        var actor = new ActorFake(Guid.NewGuid(), true);
        var hierarchy = new CanonicalHierarchyRepositoryFake([]);
        var result = await new InventoryQueries(
            new InventoryRepositoryFake([]),
            hierarchy,
            actor
        ).GetDetailedAsync(new());

        Assert.True(result.IsSuccess);
        Assert.Equal(1, actor.UserIdReadCount);
        Assert.Empty(hierarchy.Calls);
    }

    [Fact]
    public async Task Common_returns_no_partial_value_for_a_damaged_used_hierarchy()
    {
        var leaf = Guid.NewGuid();
        var missingParent = Guid.NewGuid();
        var stock = new InventoryRepositoryFake([new(leaf, null, "Leaf", "Malt", "g", 10m, 1)]);
        var hierarchy = new CanonicalHierarchyRepositoryFake([
            new(leaf, missingParent, "Malt", "Leaf"),
        ]);
        var sut = new InventoryQueries(stock, hierarchy, new ActorFake(Guid.NewGuid(), true));

        var result = await sut.GetCommonAsync(new());

        Assert.False(result.IsSuccess);
        Assert.Null(result.Value);
        Assert.Equal("CanonicalHierarchy", result.Error!.Field);
    }

    [Fact]
    public async Task Access_and_validation_failures_do_not_call_repositories()
    {
        var stock = new InventoryRepositoryFake([]);
        var deniedActor = new ActorFake(Guid.NewGuid(), false);
        var denied = await new InventoryQueries(
            stock,
            new CanonicalHierarchyRepositoryFake([]),
            deniedActor
        ).GetDetailedAsync(new());

        using var source = new CancellationTokenSource();
        source.Cancel();
        var canceledActor = new ActorFake(Guid.NewGuid(), true);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            new InventoryQueries(
                stock,
                new CanonicalHierarchyRepositoryFake([]),
                canceledActor
            ).GetDetailedAsync(new(), source.Token)
        );
        var invalidId = await new InventoryQueries(
            stock,
            new CanonicalHierarchyRepositoryFake([]),
            new ActorFake(Guid.NewGuid(), true)
        ).GetDetailedAsync(new(CanonicalIngredientId: Guid.Empty));

        Assert.Equal(
            BrewBotApp.Application.Common.Queries.QueryFailureKind.PermissionDenied,
            denied.Error!.Kind
        );
        Assert.Equal(1, deniedActor.UserIdReadCount);
        Assert.Equal(0, canceledActor.UserIdReadCount);
        Assert.Equal("CanonicalIngredientId", invalidId.Error!.Field);
        Assert.Empty(stock.Calls);
    }

    [Fact]
    public async Task Repository_failures_propagate_and_cancellation_token_is_forwarded()
    {
        using var source = new CancellationTokenSource();
        var stock = new InventoryRepositoryFake([]);
        var sut = new InventoryQueries(
            stock,
            new CanonicalHierarchyRepositoryFake([]),
            new ActorFake(Guid.NewGuid(), true)
        );
        var result = await sut.GetDetailedAsync(new(), source.Token);
        Assert.Equal(source.Token, Assert.Single(stock.Calls).Token);

        var failure = new InvalidOperationException("repository failure");
        stock.Failure = failure;
        var actual = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            sut.GetDetailedAsync(new())
        );
        Assert.Same(failure, actual);
    }

    [Fact]
    public async Task Common_groups_unmapped_unknown_kinds_and_skips_unused_hierarchy()
    {
        var stock = new InventoryRepositoryFake([
            new(null, Guid.NewGuid(), "A", "UnknownKind", "g", 4m, 1),
            new(null, Guid.NewGuid(), "B", "UnknownKind", "g", 7m, 2),
            new(null, Guid.NewGuid(), "C", null, "ml", 3m, 1),
        ]);
        var hierarchy = new CanonicalHierarchyRepositoryFake([
            new(Guid.NewGuid(), Guid.NewGuid(), "Malt", "unused broken link"),
        ]);
        var sut = new InventoryQueries(stock, hierarchy, new ActorFake(Guid.NewGuid(), true));

        var result = await sut.GetCommonAsync(new());

        Assert.True(result.IsSuccess);
        Assert.Equal(2, result.Value!.TotalRows);
        var unknown = Assert.Single(result.Value.Items, x => x.IngredientKind == "UnknownKind");
        Assert.True(unknown.IsUnmapped);
        Assert.Null(unknown.RootIngredientId);
        Assert.Null(unknown.RootName);
        Assert.Equal(11m, unknown.Amount);
        Assert.Equal(3L, unknown.PackageCount);
        var nullKind = Assert.Single(result.Value.Items, x => x.IngredientKind is null);
        Assert.Null(nullKind.RootIngredientId);
        Assert.Null(nullKind.RootName);
        Assert.Empty(hierarchy.Calls);
    }

    [Fact]
    public async Task Common_forwards_hierarchy_token_and_propagates_hierarchy_failures_unchanged()
    {
        var leaf = Guid.NewGuid();
        var stock = new InventoryRepositoryFake([new(leaf, null, "Leaf", "Malt", "g", 1m, 1)]);
        using var source = new CancellationTokenSource();
        var failure = new InvalidOperationException("hierarchy failure");
        var hierarchy = new CanonicalHierarchyRepositoryFake([new(leaf, null, "Malt", "Leaf")])
        {
            Failure = failure,
        };
        var sut = new InventoryQueries(stock, hierarchy, new ActorFake(Guid.NewGuid(), true));

        var actual = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            sut.GetCommonAsync(new(), source.Token)
        );
        Assert.Same(failure, actual);
        Assert.Equal(source.Token, Assert.Single(hierarchy.Calls).Token);

        var canceled = new OperationCanceledException(source.Token);
        hierarchy.Failure = canceled;
        var actualCanceled = await Assert.ThrowsAsync<OperationCanceledException>(() =>
            sut.GetCommonAsync(new(), source.Token)
        );
        Assert.Same(canceled, actualCanceled);
    }

    [Fact]
    public async Task Common_aggregates_complete_roots_before_paging_and_handles_maximum_offset()
    {
        var firstRoot = Guid.NewGuid();
        var secondRoot = Guid.NewGuid();
        var stock = new InventoryRepositoryFake([
            new(firstRoot, null, "First leaf", "Malt", "g", 10m, 1),
            new(firstRoot, null, "First leaf", "Malt", "g", 20m, 2),
            new(secondRoot, null, "Second leaf", "Malt", "g", 99m, 1),
        ]);
        var hierarchy = new CanonicalHierarchyRepositoryFake([
            new(firstRoot, null, "Malt", "A group"),
            new(secondRoot, null, "Malt", "B group"),
        ]);
        var sut = new InventoryQueries(stock, hierarchy, new ActorFake(Guid.NewGuid(), true));

        var first = await sut.GetCommonAsync(new(Limit: 1));
        var beyondEnd = await sut.GetCommonAsync(new(Offset: int.MaxValue));

        Assert.Equal(2, first.Value!.TotalRows);
        Assert.Equal(30m, Assert.Single(first.Value.Items).Amount);
        Assert.True(first.Value.HasMore);
        Assert.Equal(2, beyondEnd.Value!.TotalRows);
        Assert.Empty(beyondEnd.Value.Items);
        Assert.False(beyondEnd.Value.HasMore);
        Assert.All(stock.Calls, call => Assert.Equal(stock.Calls[0].OwnerId, call.OwnerId));
    }

    [Fact]
    public async Task Common_fails_used_cycles_but_ignores_unrelated_cycles()
    {
        var leaf = Guid.NewGuid();
        var otherA = Guid.NewGuid();
        var otherB = Guid.NewGuid();
        var stock = new InventoryRepositoryFake([new(leaf, null, "Leaf", "Malt", "g", 10m, 1)]);
        var hierarchy = new CanonicalHierarchyRepositoryFake([
            new(leaf, null, "Malt", "Leaf"),
            new(otherA, otherB, "Malt", "Unused A"),
            new(otherB, otherA, "Malt", "Unused B"),
        ]);
        var sut = new InventoryQueries(stock, hierarchy, new ActorFake(Guid.NewGuid(), true));

        var result = await sut.GetCommonAsync(new());

        Assert.True(result.IsSuccess);
        Assert.Equal(leaf, Assert.Single(result.Value!.Items).RootIngredientId);
    }

    [Theory]
    [InlineData("cycle")]
    [InlineData("missing-parent")]
    [InlineData("missing-leaf")]
    [InlineData("kind-mismatch")]
    public async Task Common_rejects_corrupt_used_chains_without_partial_success(string corruption)
    {
        var valid = Guid.NewGuid();
        var leaf = Guid.NewGuid();
        var parent = Guid.NewGuid();
        var stock = new InventoryRepositoryFake([
            new(valid, null, "Valid", "Malt", "g", 5m, 1),
            new(leaf, null, "Broken", "Malt", "g", 10m, 1),
        ]);
        var nodes = new List<CanonicalHierarchyNode> { new(valid, null, "Malt", "Valid") };
        if (corruption == "cycle")
        {
            nodes.Add(new(leaf, parent, "Malt", "Broken"));
            nodes.Add(new(parent, leaf, "Malt", "Cycle"));
        }
        else if (corruption == "missing-parent")
        {
            nodes.Add(new(leaf, parent, "Malt", "Broken"));
        }
        else if (corruption == "kind-mismatch")
        {
            nodes.Add(new(leaf, parent, "Malt", "Broken"));
            nodes.Add(new(parent, null, "Hop", "Wrong kind"));
        }
        var sut = new InventoryQueries(
            stock,
            new CanonicalHierarchyRepositoryFake(nodes),
            new ActorFake(Guid.NewGuid(), true)
        );

        var result = await sut.GetCommonAsync(new());

        Assert.False(result.IsSuccess);
        Assert.Null(result.Value);
        Assert.Equal("CanonicalHierarchy", result.Error!.Field);
    }

    [Fact]
    public async Task Detailed_combines_kind_and_canonical_filters_and_returns_empty_pages()
    {
        var canonical = Guid.NewGuid();
        var stock = new InventoryRepositoryFake([]);
        var sut = new InventoryQueries(
            stock,
            new CanonicalHierarchyRepositoryFake([]),
            new ActorFake(Guid.NewGuid(), true)
        );

        var result = await sut.GetDetailedAsync(new("Hop", canonical));

        var call = Assert.Single(stock.Calls);
        Assert.Equal("Hop", call.Filter.IngredientKind);
        Assert.Equal(canonical, call.Filter.CanonicalIngredientId);
        Assert.Empty(result.Value!.Items);
        Assert.Equal(0, result.Value.TotalRows);
    }

    [Fact]
    public async Task Common_keeps_units_separate_and_skips_hierarchy_for_empty_stock()
    {
        var emptyStock = new InventoryRepositoryFake([]);
        var emptyHierarchy = new CanonicalHierarchyRepositoryFake([]);
        var emptyResult = await new InventoryQueries(
            emptyStock,
            emptyHierarchy,
            new ActorFake(Guid.NewGuid(), true)
        ).GetCommonAsync(new());
        Assert.Empty(emptyResult.Value!.Items);
        Assert.Empty(emptyHierarchy.Calls);

        var canonical = Guid.NewGuid();
        var unitStock = new InventoryRepositoryFake([
            new(canonical, null, "Yeast", "Yeast", "g", 4m, 1),
            new(canonical, null, "Yeast", "Yeast", "ml", 6m, 1),
        ]);
        var hierarchy = new CanonicalHierarchyRepositoryFake([
            new(canonical, null, "Yeast", "Yeast"),
        ]);
        var result = await new InventoryQueries(
            unitStock,
            hierarchy,
            new ActorFake(Guid.NewGuid(), true)
        ).GetCommonAsync(new());

        Assert.Equal(new[] { "g", "ml" }, result.Value!.Items.Select(x => x.Unit).ToArray());
        Assert.Equal(new[] { 4m, 6m }, result.Value.Items.Select(x => x.Amount).ToArray());
    }

    [Fact]
    public async Task Detailed_pages_have_stable_order_and_do_not_change_actor_owner()
    {
        var firstId = Guid.Parse("00000000-0000-0000-0000-000000000001");
        var secondId = Guid.Parse("00000000-0000-0000-0000-000000000002");
        var owner = Guid.NewGuid();
        var stock = new InventoryRepositoryFake([
            new(null, secondId, "Same", "Other", "g", 2m, 1),
            new(null, firstId, "Same", "Other", "g", 1m, 1),
        ]);
        var sut = new InventoryQueries(
            stock,
            new CanonicalHierarchyRepositoryFake([]),
            new ActorFake(owner, true)
        );

        var pageOne = await sut.GetDetailedAsync(new(Limit: 1));
        var pageTwo = await sut.GetDetailedAsync(new(Offset: 1, Limit: 1));

        Assert.Equal(firstId, Assert.Single(pageOne.Value!.Items).InventoryItemId);
        Assert.Equal(secondId, Assert.Single(pageTwo.Value!.Items).InventoryItemId);
        Assert.True(pageOne.Value.HasMore);
        Assert.False(pageTwo.Value.HasMore);
        Assert.All(stock.Calls, call => Assert.Equal(owner, call.OwnerId));
    }
}
