using BrewBotApp.Application.Canonical;
using BrewBotApp.Application.Common.Identity;
using BrewBotApp.Application.Common.Queries;
using BrewBotApp.Application.Inventory;
using BrewBotApp.Application.Inventory.Models.Ingredients;
using BrewBotApp.Application.Inventory.Models.Queries;
using BrewBotApp.Application.Inventory.Models.Results;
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
            new(
                new InventoryIngredientReference("Malt", leaf),
                null,
                "Pilsner variety",
                "g",
                1500m,
                2
            ),
            new(new InventoryIngredientReference("Malt", pale), null, "Pale Ale", "g", 200m, 1),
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
        Assert.Equal(root, balance.RootIngredient.CanonicalIngredientId);
        Assert.Equal("Malt", balance.RootIngredient.IngredientKind);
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
            new(
                new InventoryIngredientReference("Malt", canonical),
                null,
                "Pilsner",
                "g",
                1500m,
                2
            ),
            new(
                new InventoryIngredientReference("OddKind", null),
                packageOne,
                "Mystery",
                "g",
                100m,
                1
            ),
            new(
                new InventoryIngredientReference("OddKind", null),
                packageTwo,
                "Mystery",
                "g",
                200m,
                1
            ),
            new(
                new InventoryIngredientReference("Yeast", null),
                Guid.NewGuid(),
                "Yeast",
                "ml",
                5m,
                1
            ),
            new(
                new InventoryIngredientReference("Yeast", null),
                Guid.NewGuid(),
                "Yeast",
                "each",
                2m,
                1
            ),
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
                .Value.Items.Where(x => x.Ingredient.IngredientKind == "Yeast")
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
    public async Task Common_validates_offset_and_limit_before_repository_calls()
    {
        var stock = new InventoryRepositoryFake([]);
        var sut = new InventoryQueries(
            stock,
            new CanonicalHierarchyRepositoryFake([]),
            new ActorFake(Guid.NewGuid(), true)
        );

        var nullQuery = await sut.GetCommonAsync(null!);
        var invalidOffset = await sut.GetCommonAsync(new(Offset: -1));
        var invalidLimit = await sut.GetCommonAsync(new(Limit: 0));
        var overLimit = await sut.GetCommonAsync(new(Limit: 201));

        Assert.Equal("query", nullQuery.Error!.Field);
        Assert.Equal("Offset", invalidOffset.Error!.Field);
        Assert.Equal("Limit", invalidLimit.Error!.Field);
        Assert.Equal("Limit", overLimit.Error!.Field);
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

        var invalid = await sut.GetDetailedAsync(
            new(Ingredients: [new InventoryIngredientReference(" malt ", null)], Offset: -1)
        );
        var noActor = await new InventoryQueries(
            stock,
            new CanonicalHierarchyRepositoryFake([]),
            new ActorFake(Guid.Empty, true)
        ).GetDetailedAsync(new());

        Assert.Equal("Ingredients[0].IngredientKind", invalid.Error!.Field);
        Assert.Equal(QueryFailureKind.AuthenticationRequired, noActor.Error!.Kind);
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
        var invalidIngredientAndOffset = await sut.GetDetailedAsync(
            new(Ingredients: [new(null, Guid.Empty)], Offset: -1)
        );

        Assert.Equal("query", nullQuery.Error!.Field);
        Assert.Equal("Limit", invalidLimit.Error!.Field);
        Assert.Equal("Offset", invalidOffset.Error!.Field);
        Assert.Equal(
            "Ingredients[0].CanonicalIngredientId",
            invalidIngredientAndOffset.Error!.Field
        );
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

        var result = await sut.GetDetailedAsync(new(Ingredients: [new(kind, null)]));

        Assert.Equal(QueryFailureKind.InvalidRequest, result.Error!.Kind);
        Assert.Equal("Ingredients[0].IngredientKind", result.Error.Field);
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

        Assert.Equal(QueryFailureKind.InvalidRequest, result.Error!.Kind);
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
        ).GetDetailedAsync(new(Ingredients: [new(kind, null)]));

        Assert.True(result.IsSuccess);
        var forwarded = Assert.Single(stock.Calls).Filter.Ingredients;
        Assert.NotNull(forwarded);
        Assert.Equal(kind, Assert.Single(forwarded!).IngredientKind);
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
        var stock = new InventoryRepositoryFake([
            new(new InventoryIngredientReference("Malt", leaf), null, "Leaf", "g", 10m, 1),
        ]);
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
        ).GetDetailedAsync(new(Ingredients: [new(null, Guid.Empty)]));

        Assert.Equal(QueryFailureKind.PermissionDenied, denied.Error!.Kind);
        Assert.Equal(1, deniedActor.UserIdReadCount);
        Assert.Equal(0, canceledActor.UserIdReadCount);
        Assert.Equal("Ingredients[0].CanonicalIngredientId", invalidId.Error!.Field);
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
            new(
                new InventoryIngredientReference("UnknownKind", null),
                Guid.NewGuid(),
                "A",
                "g",
                4m,
                1
            ),
            new(
                new InventoryIngredientReference("UnknownKind", null),
                Guid.NewGuid(),
                "B",
                "g",
                7m,
                2
            ),
            new(new InventoryIngredientReference(null, null), Guid.NewGuid(), "C", "ml", 3m, 1),
        ]);
        var hierarchy = new CanonicalHierarchyRepositoryFake([
            new(Guid.NewGuid(), Guid.NewGuid(), "Malt", "unused broken link"),
        ]);
        var sut = new InventoryQueries(stock, hierarchy, new ActorFake(Guid.NewGuid(), true));

        var result = await sut.GetCommonAsync(new());

        Assert.True(result.IsSuccess);
        Assert.Equal(2, result.Value!.TotalRows);
        var unknown = Assert.Single(
            result.Value.Items,
            x => x.RootIngredient.IngredientKind == "UnknownKind"
        );
        Assert.True(unknown.IsUnmapped);
        Assert.Null(unknown.RootIngredient.CanonicalIngredientId);
        Assert.Null(unknown.RootName);
        Assert.Equal(11m, unknown.Amount);
        Assert.Equal(3L, unknown.PackageCount);
        var nullKind = Assert.Single(
            result.Value.Items,
            x => x.RootIngredient.IngredientKind is null
        );
        Assert.Null(nullKind.RootIngredient.CanonicalIngredientId);
        Assert.Null(nullKind.RootName);
        Assert.Empty(hierarchy.Calls);
    }

    [Fact]
    public async Task Common_forwards_hierarchy_token_and_propagates_hierarchy_failures_unchanged()
    {
        var leaf = Guid.NewGuid();
        var stock = new InventoryRepositoryFake([
            new(new InventoryIngredientReference("Malt", leaf), null, "Leaf", "g", 1m, 1),
        ]);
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
            new(
                new InventoryIngredientReference("Malt", firstRoot),
                null,
                "First leaf",
                "g",
                10m,
                1
            ),
            new(
                new InventoryIngredientReference("Malt", firstRoot),
                null,
                "First leaf",
                "g",
                20m,
                2
            ),
            new(
                new InventoryIngredientReference("Malt", secondRoot),
                null,
                "Second leaf",
                "g",
                99m,
                1
            ),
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
        var stock = new InventoryRepositoryFake([
            new(new InventoryIngredientReference("Malt", leaf), null, "Leaf", "g", 10m, 1),
        ]);
        var hierarchy = new CanonicalHierarchyRepositoryFake([
            new(leaf, null, "Malt", "Leaf"),
            new(otherA, otherB, "Malt", "Unused A"),
            new(otherB, otherA, "Malt", "Unused B"),
        ]);
        var sut = new InventoryQueries(stock, hierarchy, new ActorFake(Guid.NewGuid(), true));

        var result = await sut.GetCommonAsync(new());

        Assert.True(result.IsSuccess);
        Assert.Equal(leaf, Assert.Single(result.Value!.Items).RootIngredient.CanonicalIngredientId);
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
            new(new InventoryIngredientReference("Malt", valid), null, "Valid", "g", 5m, 1),
            new(new InventoryIngredientReference("Malt", leaf), null, "Broken", "g", 10m, 1),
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

        var result = await sut.GetDetailedAsync(new(Ingredients: [new("Hop", canonical)]));

        var call = Assert.Single(stock.Calls);
        var selection = Assert.Single(call.Filter.Ingredients!);
        Assert.Equal("Hop", selection.IngredientKind);
        Assert.Equal(canonical, selection.CanonicalIngredientId);
        Assert.Empty(result.Value!.Items);
        Assert.Equal(0, result.Value.TotalRows);
    }

    [Fact]
    public async Task Detailed_null_and_empty_list_both_impose_no_subject_restriction_and_echo_as_supplied()
    {
        var stock = new InventoryRepositoryFake([]);
        var sut = new InventoryQueries(
            stock,
            new CanonicalHierarchyRepositoryFake([]),
            new ActorFake(Guid.NewGuid(), true)
        );

        var nullResult = await sut.GetDetailedAsync(new(Ingredients: null));
        var emptyResult = await sut.GetDetailedAsync(new(Ingredients: []));

        Assert.True(nullResult.IsSuccess);
        Assert.Null(nullResult.Value!.Query.Ingredients);
        Assert.Null(stock.Calls[0].Filter.Ingredients);

        Assert.True(emptyResult.IsSuccess);
        Assert.NotNull(emptyResult.Value!.Query.Ingredients);
        Assert.Empty(emptyResult.Value.Query.Ingredients!);
        Assert.NotNull(stock.Calls[1].Filter.Ingredients);
        Assert.Empty(stock.Calls[1].Filter.Ingredients!);
    }

    [Fact]
    public async Task Detailed_accepts_mixed_kind_and_exact_id_selections_and_duplicates()
    {
        var stock = new InventoryRepositoryFake([]);
        var pilsnerId = Guid.NewGuid();
        var selections = new List<InventoryIngredientReference>
        {
            new("Hop", null),
            new("Malt", pilsnerId),
            new("Hop", null),
        };
        var sut = new InventoryQueries(
            stock,
            new CanonicalHierarchyRepositoryFake([]),
            new ActorFake(Guid.NewGuid(), true)
        );

        var result = await sut.GetDetailedAsync(new(Ingredients: selections));

        Assert.True(result.IsSuccess);
        Assert.Equal(3, result.Value!.Query.Ingredients!.Count);
        var call = Assert.Single(stock.Calls);
        Assert.Equal(3, call.Filter.Ingredients!.Count);
        Assert.Equal("Hop", call.Filter.Ingredients[0].IngredientKind);
        Assert.Null(call.Filter.Ingredients[0].CanonicalIngredientId);
        Assert.Equal("Malt", call.Filter.Ingredients[1].IngredientKind);
        Assert.Equal(pilsnerId, call.Filter.Ingredients[1].CanonicalIngredientId);
        Assert.Equal("Hop", call.Filter.Ingredients[2].IngredientKind);
    }

    [Fact]
    public async Task Detailed_boundary_100_passes_and_101_rejects_with_ingredients_field()
    {
        var stock = new InventoryRepositoryFake([]);
        var sut = new InventoryQueries(
            stock,
            new CanonicalHierarchyRepositoryFake([]),
            new ActorFake(Guid.NewGuid(), true)
        );

        var list100 = Enumerable
            .Range(0, 100)
            .Select(_ => new InventoryIngredientReference("Hop", null))
            .ToList();
        var passResult = await sut.GetDetailedAsync(new(Ingredients: list100));
        Assert.True(passResult.IsSuccess);

        var list101 = Enumerable
            .Range(0, 101)
            .Select(_ => new InventoryIngredientReference("Hop", null))
            .ToList();
        var failResult = await sut.GetDetailedAsync(new(Ingredients: list101));
        Assert.False(failResult.IsSuccess);
        Assert.Equal(QueryFailureKind.InvalidRequest, failResult.Error!.Kind);
        Assert.Equal("Ingredients", failResult.Error.Field);
        Assert.Single(stock.Calls); // only the 100 call reached repo
    }

    [Fact]
    public async Task Detailed_rejects_null_empty_and_invalid_elements_at_nonzero_indices()
    {
        var stock = new InventoryRepositoryFake([]);
        var sut = new InventoryQueries(
            stock,
            new CanonicalHierarchyRepositoryFake([]),
            new ActorFake(Guid.NewGuid(), true)
        );

        var nullElem = await sut.GetDetailedAsync(new(Ingredients: [new("Hop", null), null!]));
        Assert.Equal("Ingredients[1]", nullElem.Error!.Field);

        var bothNull = await sut.GetDetailedAsync(
            new(Ingredients: [new("Hop", null), new(null, null)])
        );
        Assert.Equal("Ingredients[1]", bothNull.Error!.Field);

        var badKind = await sut.GetDetailedAsync(
            new(Ingredients: [new("Hop", null), new("InvalidKind", null)])
        );
        Assert.Equal("Ingredients[1].IngredientKind", badKind.Error!.Field);

        var emptyId = await sut.GetDetailedAsync(
            new(Ingredients: [new("Hop", null), new(null, Guid.Empty)])
        );
        Assert.Equal("Ingredients[1].CanonicalIngredientId", emptyId.Error!.Field);
        Assert.Empty(stock.Calls);
    }

    [Fact]
    public async Task Detailed_preserves_immutable_snapshot_when_caller_list_is_mutated()
    {
        var stock = new InventoryRepositoryFake([]);
        var sut = new InventoryQueries(
            stock,
            new CanonicalHierarchyRepositoryFake([]),
            new ActorFake(Guid.NewGuid(), true)
        );

        var callerList = new List<InventoryIngredientReference> { new("Hop", null) };
        var query = new InventoryDetailedQuery(Ingredients: callerList);

        var task = sut.GetDetailedAsync(query);
        // Mutate caller's list immediately
        callerList.Add(new("Malt", null));
        callerList.Clear();

        var result = await task;
        Assert.True(result.IsSuccess);
        Assert.Single(result.Value!.Query.Ingredients!);
        Assert.Equal("Hop", result.Value.Query.Ingredients![0].IngredientKind);
        Assert.Single(Assert.Single(stock.Calls).Filter.Ingredients!);
    }

    [Fact]
    public async Task Detailed_access_failure_precedes_collection_enumeration()
    {
        var stock = new InventoryRepositoryFake([]);
        var deniedActor = new ActorFake(Guid.NewGuid(), false);
        var sut = new InventoryQueries(
            stock,
            new CanonicalHierarchyRepositoryFake([]),
            deniedActor
        );

        // A list that throws on enumeration
        var throwingList = new ExplodingList();
        var result = await sut.GetDetailedAsync(new(Ingredients: throwingList));

        Assert.False(result.IsSuccess);
        Assert.Equal(QueryFailureKind.PermissionDenied, result.Error!.Kind);
        Assert.Empty(stock.Calls);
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
            new(new InventoryIngredientReference("Yeast", canonical), null, "Yeast", "g", 4m, 1),
            new(new InventoryIngredientReference("Yeast", canonical), null, "Yeast", "ml", 6m, 1),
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
            new(new InventoryIngredientReference("Other", null), secondId, "Same", "g", 2m, 1),
            new(new InventoryIngredientReference("Other", null), firstId, "Same", "g", 1m, 1),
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

    private sealed class ExplodingList : IReadOnlyList<InventoryIngredientReference>
    {
        public int Count => throw new InvalidOperationException("Enumeration attempted");
        public InventoryIngredientReference this[int index] =>
            throw new InvalidOperationException("Indexer attempted");

        public IEnumerator<InventoryIngredientReference> GetEnumerator() =>
            throw new InvalidOperationException("GetEnumerator attempted");

        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() =>
            GetEnumerator();
    }
}
