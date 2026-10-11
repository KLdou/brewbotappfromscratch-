using BrewBotApp.Application.Common.Identity;
using BrewBotApp.Application.Common.Queries;
using BrewBotApp.Application.Inventory;
using BrewBotApp.Application.Inventory.Models.Filters;
using BrewBotApp.Application.Inventory.Models.Ingredients;
using BrewBotApp.Application.Inventory.Models.Results;
using BrewBotApp.Application.Inventory.Reservations;
using Xunit;

namespace BrewBotApp.Application.Tests.Inventory.Reservations;

public sealed class InventoryReservationQueriesTests
{
    [Fact]
    public void Constructor_NullDependencies_ThrowsArgumentNullException()
    {
        var repo = new InventoryReadRepositoryFake();
        var actor = new ActorFake(Guid.NewGuid(), inventoryRead: true);

        Assert.Throws<ArgumentNullException>(
            "inventoryRepository",
            () => new InventoryReservationQueries(null!, actor)
        );
        Assert.Throws<ArgumentNullException>(
            "actorContext",
            () => new InventoryReservationQueries(repo, null!)
        );
    }

    [Fact]
    public async Task ListActiveReservationsAsync_PreCancelledToken_ThrowsBeforeActorReadOrRepoCalls()
    {
        var actor = new ActorFake(Guid.NewGuid(), inventoryRead: true);
        var repo = new InventoryReadRepositoryFake();
        var queries = new InventoryReservationQueries(repo, actor);
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            queries.ListActiveReservationsAsync(new InventoryReservationFilter(), cts.Token)
        );

        Assert.Equal(0, actor.UserIdReadCount);
        Assert.Equal(0, actor.PermissionCheckCount);
        Assert.Empty(repo.CallOrder);
    }

    [Fact]
    public async Task ListActiveReservationsAsync_UnauthenticatedActor_ReturnsAuthenticationRequiredWithoutRepoCalls()
    {
        var actor = new ActorFake(Guid.Empty, inventoryRead: true);
        var repo = new InventoryReadRepositoryFake();
        var queries = new InventoryReservationQueries(repo, actor);

        var result = await queries.ListActiveReservationsAsync(new InventoryReservationFilter());

        Assert.False(result.IsSuccess);
        Assert.Equal(QueryFailureKind.AuthenticationRequired, result.Error!.Kind);
        Assert.Null(result.Error.Field);
        Assert.Equal(1, actor.UserIdReadCount);
        Assert.Equal(0, actor.PermissionCheckCount);
        Assert.Empty(repo.CallOrder);
    }

    [Fact]
    public async Task ListActiveReservationsAsync_PermissionDenied_ReturnsPermissionDeniedWithoutRepoCalls()
    {
        var actor = new ActorFake(Guid.NewGuid(), inventoryRead: false);
        var repo = new InventoryReadRepositoryFake();
        var queries = new InventoryReservationQueries(repo, actor);

        var result = await queries.ListActiveReservationsAsync(new InventoryReservationFilter());

        Assert.False(result.IsSuccess);
        Assert.Equal(QueryFailureKind.PermissionDenied, result.Error!.Kind);
        Assert.Null(result.Error.Field);
        Assert.Equal(1, actor.UserIdReadCount);
        Assert.Equal(1, actor.PermissionCheckCount);
        Assert.Empty(repo.CallOrder);
    }

    [Fact]
    public async Task ListActiveReservationsAsync_PermissionDenied_OccursBeforeInputValidation()
    {
        var actor = new ActorFake(Guid.NewGuid(), inventoryRead: false);
        var repo = new InventoryReadRepositoryFake();
        var queries = new InventoryReservationQueries(repo, actor);

        var result = await queries.ListActiveReservationsAsync(null!);

        Assert.False(result.IsSuccess);
        Assert.Equal(QueryFailureKind.PermissionDenied, result.Error!.Kind);
        Assert.Empty(repo.CallOrder);
    }

    [Fact]
    public async Task ListActiveReservationsAsync_NullQuery_ReturnsInvalidRequest()
    {
        var actor = new ActorFake(Guid.NewGuid(), inventoryRead: true);
        var repo = new InventoryReadRepositoryFake();
        var queries = new InventoryReservationQueries(repo, actor);

        var result = await queries.ListActiveReservationsAsync(null!);

        Assert.False(result.IsSuccess);
        Assert.Equal(QueryFailureKind.InvalidRequest, result.Error!.Kind);
        Assert.Equal("query", result.Error.Field);
        Assert.Empty(repo.CallOrder);
    }

    [Fact]
    public async Task ListActiveReservationsAsync_EmptyInventoryItemId_ReturnsInvalidRequest()
    {
        var actor = new ActorFake(Guid.NewGuid(), inventoryRead: true);
        var repo = new InventoryReadRepositoryFake();
        var queries = new InventoryReservationQueries(repo, actor);

        var result = await queries.ListActiveReservationsAsync(
            new InventoryReservationFilter(InventoryItemId: Guid.Empty)
        );

        Assert.False(result.IsSuccess);
        Assert.Equal(QueryFailureKind.InvalidRequest, result.Error!.Kind);
        Assert.Equal("InventoryItemId", result.Error.Field);
        Assert.Empty(repo.CallOrder);
    }

    [Theory]
    [InlineData("malt")]
    [InlineData("HOP")]
    [InlineData("unknown")]
    [InlineData("")]
    [InlineData("   ")]
    public async Task ListActiveReservationsAsync_InvalidKindOrCase_ReturnsInvalidRequest(
        string invalidKind
    )
    {
        var actor = new ActorFake(Guid.NewGuid(), inventoryRead: true);
        var repo = new InventoryReadRepositoryFake();
        var queries = new InventoryReservationQueries(repo, actor);

        var result = await queries.ListActiveReservationsAsync(
            new InventoryReservationFilter(Ingredients: [new(invalidKind, null)])
        );

        Assert.False(result.IsSuccess);
        Assert.Equal(QueryFailureKind.InvalidRequest, result.Error!.Kind);
        Assert.Equal("Ingredients[0].IngredientKind", result.Error.Field);
        Assert.Empty(repo.CallOrder);
    }

    [Theory]
    [InlineData(-1, 50, "Offset")]
    [InlineData(0, 0, "Limit")]
    [InlineData(0, -5, "Limit")]
    [InlineData(0, 201, "Limit")]
    public async Task ListActiveReservationsAsync_InvalidPagination_ReturnsInvalidRequest(
        int offset,
        int limit,
        string expectedField
    )
    {
        var actor = new ActorFake(Guid.NewGuid(), inventoryRead: true);
        var repo = new InventoryReadRepositoryFake();
        var queries = new InventoryReservationQueries(repo, actor);

        var result = await queries.ListActiveReservationsAsync(
            new InventoryReservationFilter(Offset: offset, Limit: limit)
        );

        Assert.False(result.IsSuccess);
        Assert.Equal(QueryFailureKind.InvalidRequest, result.Error!.Kind);
        Assert.Equal(expectedField, result.Error.Field);
        Assert.Empty(repo.CallOrder);
    }

    [Fact]
    public async Task ListActiveReservationsAsync_ValidKinds_AcceptedByValidation()
    {
        string[] validKinds =
        [
            "Malt",
            "Hop",
            "Yeast",
            "WaterAddition",
            "Adjunct",
            "FiningOrProcessingAid",
            "Other",
        ];
        foreach (var kind in validKinds)
        {
            var actor = new ActorFake(Guid.NewGuid(), inventoryRead: true);
            var repo = new InventoryReadRepositoryFake { ReservationCount = 0, Reservations = [] };
            var queries = new InventoryReservationQueries(repo, actor);

            var result = await queries.ListActiveReservationsAsync(
                new InventoryReservationFilter(Ingredients: [new(kind, null)])
            );

            Assert.True(result.IsSuccess);
        }
    }

    [Fact]
    public async Task ListActiveReservationsAsync_SuccessfulQuery_SequentiallyCountsThenListsOnSameOwnerWithQueryEcho()
    {
        var userId = Guid.NewGuid();
        var actor = new ActorFake(userId, inventoryRead: true);
        var res1 = CreateSnapshot(Guid.NewGuid());
        var res2 = CreateSnapshot(Guid.NewGuid());
        var repo = new InventoryReadRepositoryFake
        {
            ReservationCount = 4,
            Reservations = [res1, res2],
        };
        var queries = new InventoryReservationQueries(repo, actor);
        var filter = new InventoryReservationFilter(
            Ingredients: [new("Hop", null)],
            Offset: 0,
            Limit: 2
        );

        using var cts = new CancellationTokenSource();
        var result = await queries.ListActiveReservationsAsync(filter, cts.Token);

        Assert.True(result.IsSuccess);
        Assert.Equal(1, actor.UserIdReadCount);
        Assert.Equal(2, repo.CallOrder.Count);
        Assert.Equal(nameof(repo.CountActiveReservationsAsync), repo.CallOrder[0]);
        Assert.Equal(nameof(repo.ListActiveReservationsAsync), repo.CallOrder[1]);

        Assert.Single(repo.ReservationCountCalls);
        Assert.Equal(userId, repo.ReservationCountCalls[0].OwnerId);
        Assert.Equal(filter.Offset, repo.ReservationCountCalls[0].Filter.Offset);
        Assert.Equal(filter.Limit, repo.ReservationCountCalls[0].Filter.Limit);
        Assert.Equal(cts.Token, repo.ReservationCountCalls[0].Token);

        Assert.Single(repo.ReservationListCalls);
        Assert.Equal(userId, repo.ReservationListCalls[0].OwnerId);
        Assert.Equal(filter.Offset, repo.ReservationListCalls[0].Filter.Offset);
        Assert.Equal(filter.Limit, repo.ReservationListCalls[0].Filter.Limit);
        Assert.Equal(cts.Token, repo.ReservationListCalls[0].Token);

        var page = result.Value!;
        Assert.Equal(2, page.Items.Count);
        Assert.Equal(4, page.TotalRows);
        Assert.True(page.HasMore); // 0 + 2 < 4
        Assert.Equal(filter.Offset, page.Query.Offset);
        Assert.Equal(filter.Limit, page.Query.Limit);
        Assert.Single(page.Query.Ingredients!);
    }

    [Theory]
    [InlineData(10, 0, 3, 3, true)] // First page
    [InlineData(10, 3, 3, 3, true)] // Middle page
    [InlineData(10, 9, 3, 1, false)] // Last page
    [InlineData(0, 0, 50, 0, false)] // Empty results
    [InlineData(3, int.MaxValue, 200, 0, false)] // Beyond end of rows
    public async Task ListActiveReservationsAsync_PaginationBoundaries_ComputesTotalRowsAndHasMoreCorrectly(
        int totalRows,
        int offset,
        int limit,
        int returnedCount,
        bool expectedHasMore
    )
    {
        var actor = new ActorFake(Guid.NewGuid(), inventoryRead: true);
        var items = Enumerable
            .Range(0, returnedCount)
            .Select(_ => CreateSnapshot(Guid.NewGuid()))
            .ToArray();
        var repo = new InventoryReadRepositoryFake
        {
            ReservationCount = totalRows,
            Reservations = items,
        };
        var queries = new InventoryReservationQueries(repo, actor);
        var query = new InventoryReservationFilter(Offset: offset, Limit: limit);

        var result = await queries.ListActiveReservationsAsync(query);

        Assert.True(result.IsSuccess);
        Assert.Equal(returnedCount, result.Value!.Items.Count);
        Assert.Equal(totalRows, result.Value.TotalRows);
        Assert.Equal(expectedHasMore, result.Value.HasMore);
        Assert.Equal(query.Offset, result.Value.Query.Offset);
    }

    [Fact]
    public async Task ListActiveReservationsAsync_CountFailure_PropagatesExceptionAndPreventsList()
    {
        var actor = new ActorFake(Guid.NewGuid(), inventoryRead: true);
        var expectedEx = new InvalidOperationException("Count failed");
        var repo = new InventoryReadRepositoryFake { ReservationCountFailure = expectedEx };
        var queries = new InventoryReservationQueries(repo, actor);

        var actualEx = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            queries.ListActiveReservationsAsync(new InventoryReservationFilter())
        );

        Assert.Same(expectedEx, actualEx);
        Assert.Single(repo.CallOrder);
        Assert.Equal(nameof(repo.CountActiveReservationsAsync), repo.CallOrder[0]);
        Assert.Empty(repo.ReservationListCalls);
    }

    [Fact]
    public async Task ListActiveReservationsAsync_ListFailure_PropagatesException()
    {
        var actor = new ActorFake(Guid.NewGuid(), inventoryRead: true);
        var expectedEx = new InvalidOperationException("List failed");
        var repo = new InventoryReadRepositoryFake
        {
            ReservationCount = 1,
            ReservationListFailure = expectedEx,
        };
        var queries = new InventoryReservationQueries(repo, actor);

        var actualEx = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            queries.ListActiveReservationsAsync(new InventoryReservationFilter())
        );

        Assert.Same(expectedEx, actualEx);
        Assert.Equal(2, repo.CallOrder.Count);
    }

    [Fact]
    public async Task ListActiveReservationsAsync_SimultaneousInvalidFields_FollowsPrecedenceWithZeroRepoCalls()
    {
        var actor = new ActorFake(Guid.NewGuid(), inventoryRead: true);
        var repo = new InventoryReadRepositoryFake();
        var queries = new InventoryReservationQueries(repo, actor);

        // 1. InventoryItemId empty precedes Ingredients
        var r1 = await queries.ListActiveReservationsAsync(
            new InventoryReservationFilter(
                InventoryItemId: Guid.Empty,
                Ingredients: [new("InvalidKind", null)],
                Offset: -1,
                Limit: 0
            )
        );
        Assert.Equal("InventoryItemId", r1.Error!.Field);

        // 2. Ingredients size precedes Ingredients entries
        var list101WithBadEntry = Enumerable
            .Range(0, 101)
            .Select(_ => new InventoryIngredientReference("InvalidKind", null))
            .ToList();
        var r2 = await queries.ListActiveReservationsAsync(
            new InventoryReservationFilter(Ingredients: list101WithBadEntry, Offset: -1)
        );
        Assert.Equal("Ingredients", r2.Error!.Field);

        // 3. Ingredients entries precede Offset
        var r3 = await queries.ListActiveReservationsAsync(
            new InventoryReservationFilter(
                Ingredients: [new("InvalidKind", null)],
                Offset: -1,
                Limit: 0
            )
        );
        Assert.Equal("Ingredients[0].IngredientKind", r3.Error!.Field);

        // 4. Offset precedes Limit
        var r4 = await queries.ListActiveReservationsAsync(
            new InventoryReservationFilter(Offset: -1, Limit: 0)
        );
        Assert.Equal("Offset", r4.Error!.Field);

        Assert.Empty(repo.CallOrder);
    }

    [Fact]
    public async Task ListActiveReservationsAsync_NullAndEmptyIngredients_BothImposeNoSubjectRestrictionAndEcho()
    {
        var actor = new ActorFake(Guid.NewGuid(), inventoryRead: true);
        var repo = new InventoryReadRepositoryFake { ReservationCount = 0, Reservations = [] };
        var queries = new InventoryReservationQueries(repo, actor);

        var nullRes = await queries.ListActiveReservationsAsync(
            new InventoryReservationFilter(Ingredients: null)
        );
        var emptyRes = await queries.ListActiveReservationsAsync(
            new InventoryReservationFilter(Ingredients: [])
        );

        Assert.True(nullRes.IsSuccess);
        Assert.Null(nullRes.Value!.Query.Ingredients);
        Assert.Null(repo.ReservationCountCalls[0].Filter.Ingredients);

        Assert.True(emptyRes.IsSuccess);
        Assert.NotNull(emptyRes.Value!.Query.Ingredients);
        Assert.Empty(emptyRes.Value.Query.Ingredients!);
        Assert.NotNull(repo.ReservationCountCalls[1].Filter.Ingredients);
        Assert.Empty(repo.ReservationCountCalls[1].Filter.Ingredients!);
    }

    [Fact]
    public async Task ListActiveReservationsAsync_Boundary100Passes_101RejectsWithIngredients()
    {
        var actor = new ActorFake(Guid.NewGuid(), inventoryRead: true);
        var repo = new InventoryReadRepositoryFake { ReservationCount = 0, Reservations = [] };
        var queries = new InventoryReservationQueries(repo, actor);

        var list100 = Enumerable
            .Range(0, 100)
            .Select(_ => new InventoryIngredientReference("Hop", null))
            .ToList();
        var passRes = await queries.ListActiveReservationsAsync(
            new InventoryReservationFilter(Ingredients: list100)
        );
        Assert.True(passRes.IsSuccess);

        var list101 = Enumerable
            .Range(0, 101)
            .Select(_ => new InventoryIngredientReference("Hop", null))
            .ToList();
        var failRes = await queries.ListActiveReservationsAsync(
            new InventoryReservationFilter(Ingredients: list101)
        );
        Assert.False(failRes.IsSuccess);
        Assert.Equal("Ingredients", failRes.Error!.Field);
        Assert.Single(repo.ReservationCountCalls);
    }

    [Fact]
    public async Task ListActiveReservationsAsync_RejectsInvalidElementsAtNonzeroIndices()
    {
        var actor = new ActorFake(Guid.NewGuid(), inventoryRead: true);
        var repo = new InventoryReadRepositoryFake();
        var queries = new InventoryReservationQueries(repo, actor);

        var nullElem = await queries.ListActiveReservationsAsync(
            new(Ingredients: [new("Hop", null), null!])
        );
        Assert.Equal("Ingredients[1]", nullElem.Error!.Field);

        var bothNull = await queries.ListActiveReservationsAsync(
            new(Ingredients: [new("Hop", null), new(null, null)])
        );
        Assert.Equal("Ingredients[1]", bothNull.Error!.Field);

        var badKind = await queries.ListActiveReservationsAsync(
            new(Ingredients: [new("Hop", null), new("WrongKind", null)])
        );
        Assert.Equal("Ingredients[1].IngredientKind", badKind.Error!.Field);

        var emptyId = await queries.ListActiveReservationsAsync(
            new(Ingredients: [new("Hop", null), new(null, Guid.Empty)])
        );
        Assert.Equal("Ingredients[1].CanonicalIngredientId", emptyId.Error!.Field);

        Assert.Empty(repo.CallOrder);
    }

    [Fact]
    public async Task ListActiveReservationsAsync_PreservesMutableListSnapshot()
    {
        var actor = new ActorFake(Guid.NewGuid(), inventoryRead: true);
        var repo = new InventoryReadRepositoryFake { ReservationCount = 1, Reservations = [] };
        var countEntered = new TaskCompletionSource<bool>(
            TaskCreationOptions.RunContinuationsAsynchronously
        );
        var proceedCount = new TaskCompletionSource<bool>(
            TaskCreationOptions.RunContinuationsAsynchronously
        );

        repo.OnCountReservations = async filter =>
        {
            countEntered.SetResult(true);
            await proceedCount.Task;
            return 1;
        };

        var queries = new InventoryReservationQueries(repo, actor);
        var mutable = new List<InventoryIngredientReference> { new("Hop", null) };
        var filter = new InventoryReservationFilter(Ingredients: mutable);

        var queryTask = queries.ListActiveReservationsAsync(filter);
        await countEntered.Task;

        // Mutate caller's list while CountActiveReservationsAsync is suspended
        mutable.Add(new("Malt", null));
        mutable.Clear();

        proceedCount.SetResult(true);
        var res = await queryTask;

        Assert.True(res.IsSuccess);
        Assert.Single(res.Value!.Query.Ingredients!);
        Assert.Equal("Hop", res.Value.Query.Ingredients![0].IngredientKind);

        Assert.Equal(2, repo.CallOrder.Count);
        Assert.Single(repo.ReservationCountCalls[0].Filter.Ingredients!);
        Assert.Equal("Hop", repo.ReservationCountCalls[0].Filter.Ingredients![0].IngredientKind);
        Assert.Single(repo.ReservationListCalls[0].Filter.Ingredients!);
        Assert.Equal("Hop", repo.ReservationListCalls[0].Filter.Ingredients![0].IngredientKind);
    }

    [Fact]
    public async Task ListActiveReservationsAsync_AccessFailurePrecedesCollectionEnumeration()
    {
        var actor = new ActorFake(Guid.NewGuid(), inventoryRead: false);
        var repo = new InventoryReadRepositoryFake();
        var queries = new InventoryReservationQueries(repo, actor);

        var exploding = new ExplodingList();
        var res = await queries.ListActiveReservationsAsync(new(Ingredients: exploding));

        Assert.False(res.IsSuccess);
        Assert.Equal(QueryFailureKind.PermissionDenied, res.Error!.Kind);
        Assert.Empty(repo.CallOrder);
    }

    [Fact]
    public async Task ListActiveReservationsAsync_CountRepositoryCancellation_PropagatesTokenAndPreventsList()
    {
        var actor = new ActorFake(Guid.NewGuid(), inventoryRead: true);
        using var cts = new CancellationTokenSource();
        var repo = new InventoryReadRepositoryFake
        {
            ReservationCountFailure = new OperationCanceledException(cts.Token),
        };
        var queries = new InventoryReservationQueries(repo, actor);

        var ex = await Assert.ThrowsAsync<OperationCanceledException>(() =>
            queries.ListActiveReservationsAsync(new InventoryReservationFilter(), cts.Token)
        );

        Assert.Equal(cts.Token, ex.CancellationToken);
        Assert.Single(repo.CallOrder);
        Assert.Equal(nameof(repo.CountActiveReservationsAsync), repo.CallOrder[0]);
        Assert.Empty(repo.ReservationListCalls);
    }

    [Fact]
    public async Task ListActiveReservationsAsync_ListRepositoryCancellation_PropagatesToken()
    {
        var actor = new ActorFake(Guid.NewGuid(), inventoryRead: true);
        using var cts = new CancellationTokenSource();
        var repo = new InventoryReadRepositoryFake
        {
            ReservationCount = 1,
            ReservationListFailure = new OperationCanceledException(cts.Token),
        };
        var queries = new InventoryReservationQueries(repo, actor);

        var ex = await Assert.ThrowsAsync<OperationCanceledException>(() =>
            queries.ListActiveReservationsAsync(new InventoryReservationFilter(), cts.Token)
        );

        Assert.Equal(cts.Token, ex.CancellationToken);
        Assert.Equal(2, repo.CallOrder.Count);
        Assert.Equal(nameof(repo.CountActiveReservationsAsync), repo.CallOrder[0]);
        Assert.Equal(nameof(repo.ListActiveReservationsAsync), repo.CallOrder[1]);
    }

    [Fact]
    public async Task ListActiveReservationsAsync_PreservesCanonicalOnlyIdentityFulfilledReservedAndSeparateUnits()
    {
        var actor = new ActorFake(Guid.NewGuid(), inventoryRead: true);
        var canonicalId = Guid.NewGuid();
        var packageId = Guid.NewGuid();
        var brewPlanId = Guid.NewGuid();
        var planIngredientId = Guid.NewGuid();
        var pastExpires = DateTimeOffset.UtcNow.AddDays(-2);
        var futureExpires = DateTimeOffset.UtcNow.AddDays(5);

        var res1 = new InventoryReservationSnapshot(
            Guid.NewGuid(),
            brewPlanId,
            planIngredientId,
            new InventoryIngredientReference("Hop", canonicalId),
            packageId,
            1000m,
            "g",
            200m,
            800m,
            pastExpires,
            DateTimeOffset.UtcNow,
            1
        );

        var res2 = new InventoryReservationSnapshot(
            Guid.NewGuid(),
            brewPlanId,
            Guid.NewGuid(),
            new InventoryIngredientReference("Malt", canonicalId),
            null,
            500m,
            "ml",
            0m,
            500m,
            futureExpires,
            DateTimeOffset.UtcNow,
            1
        );

        var res3 = new InventoryReservationSnapshot(
            Guid.NewGuid(),
            brewPlanId,
            Guid.NewGuid(),
            new InventoryIngredientReference("Other", null),
            packageId,
            5m,
            "each",
            0m,
            5m,
            null,
            DateTimeOffset.UtcNow,
            1
        );

        var repo = new InventoryReadRepositoryFake
        {
            ReservationCount = 3,
            Reservations = [res1, res2, res3],
        };
        var queries = new InventoryReservationQueries(repo, actor);

        var result = await queries.ListActiveReservationsAsync(new InventoryReservationFilter());

        Assert.True(result.IsSuccess);
        var items = result.Value!.Items;
        Assert.Equal(3, items.Count);

        Assert.Equal(res1.Id, items[0].Id);
        Assert.Equal(brewPlanId, items[0].BrewPlanId);
        Assert.Equal(planIngredientId, items[0].PlanIngredientId);
        Assert.Equal("Hop", items[0].Ingredient.IngredientKind);
        Assert.Equal(canonicalId, items[0].Ingredient.CanonicalIngredientId);
        Assert.Equal(packageId, items[0].InventoryItemId);
        Assert.Equal(1000m, items[0].RequiredAmount);
        Assert.Equal("g", items[0].RequiredUnit);
        Assert.Equal(200m, items[0].FulfilledAmount);
        Assert.Equal(800m, items[0].ReservedAmount);
        Assert.Equal(pastExpires, items[0].ExpiresAt);

        Assert.Equal(res2.Id, items[1].Id);
        Assert.Equal("Malt", items[1].Ingredient.IngredientKind);
        Assert.Equal(canonicalId, items[1].Ingredient.CanonicalIngredientId);
        Assert.Null(items[1].InventoryItemId);
        Assert.Equal("ml", items[1].RequiredUnit);
        Assert.Equal(500m, items[1].ReservedAmount);
        Assert.Equal(0m, items[1].FulfilledAmount);
        Assert.Equal(futureExpires, items[1].ExpiresAt);

        Assert.Equal(res3.Id, items[2].Id);
        Assert.Equal("Other", items[2].Ingredient.IngredientKind);
        Assert.Null(items[2].Ingredient.CanonicalIngredientId);
        Assert.Equal("each", items[2].RequiredUnit);
        Assert.Equal(5m, items[2].ReservedAmount);
    }

    private static InventoryReservationSnapshot CreateSnapshot(
        Guid id,
        Guid? itemId = null,
        Guid? canonicalId = null
    ) =>
        new(
            id,
            Guid.NewGuid(),
            Guid.NewGuid(),
            new InventoryIngredientReference("Hop", canonicalId),
            itemId,
            500m,
            "g",
            0m,
            500m,
            null,
            DateTimeOffset.UtcNow,
            1
        );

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
