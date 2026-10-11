using BrewBotApp.Application.Common.Identity;
using BrewBotApp.Application.Common.Queries;
using BrewBotApp.Application.Inventory;
using BrewBotApp.Application.Inventory.Models.Filters;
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

    [Theory]
    [InlineData(null, null, null, "query")]
    [InlineData("00000000-0000-0000-0000-000000000000", null, null, "InventoryItemId")]
    [InlineData(null, "00000000-0000-0000-0000-000000000000", null, "CanonicalIngredientId")]
    [InlineData(null, null, -1, "Offset")]
    public async Task ListActiveReservationsAsync_InvalidArguments_ReturnsInvalidRequestWithField(
        string? itemIdStr,
        string? canonicalIdStr,
        int? offset,
        string expectedField
    )
    {
        var actor = new ActorFake(Guid.NewGuid(), inventoryRead: true);
        var repo = new InventoryReadRepositoryFake();
        var queries = new InventoryReservationQueries(repo, actor);

        InventoryReservationFilter? query = (itemIdStr, canonicalIdStr, offset) switch
        {
            (null, null, null) => null,
            _ => new InventoryReservationFilter(
                InventoryItemId: itemIdStr is not null ? Guid.Parse(itemIdStr) : null,
                CanonicalIngredientId: canonicalIdStr is not null
                    ? Guid.Parse(canonicalIdStr)
                    : null,
                Offset: offset ?? 0
            ),
        };

        var result = await queries.ListActiveReservationsAsync(query!);

        Assert.False(result.IsSuccess);
        Assert.Equal(QueryFailureKind.InvalidRequest, result.Error!.Kind);
        Assert.Equal(expectedField, result.Error.Field);
        Assert.Empty(repo.CallOrder);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    [InlineData(201)]
    public async Task ListActiveReservationsAsync_InvalidLimit_ReturnsInvalidRequest(
        int invalidLimit
    )
    {
        var actor = new ActorFake(Guid.NewGuid(), inventoryRead: true);
        var repo = new InventoryReadRepositoryFake();
        var queries = new InventoryReservationQueries(repo, actor);

        var result = await queries.ListActiveReservationsAsync(
            new InventoryReservationFilter(Limit: invalidLimit)
        );

        Assert.False(result.IsSuccess);
        Assert.Equal(QueryFailureKind.InvalidRequest, result.Error!.Kind);
        Assert.Equal("Limit", result.Error.Field);
        Assert.Empty(repo.CallOrder);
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
        var filter = new InventoryReservationFilter(Offset: 0, Limit: 2);

        using var cts = new CancellationTokenSource();
        var result = await queries.ListActiveReservationsAsync(filter, cts.Token);

        Assert.True(result.IsSuccess);
        Assert.Equal(1, actor.UserIdReadCount);
        Assert.Equal(2, repo.CallOrder.Count);
        Assert.Equal(nameof(repo.CountActiveReservationsAsync), repo.CallOrder[0]);
        Assert.Equal(nameof(repo.ListActiveReservationsAsync), repo.CallOrder[1]);

        Assert.Single(repo.ReservationCountCalls);
        Assert.Equal(userId, repo.ReservationCountCalls[0].OwnerId);
        Assert.Equal(filter, repo.ReservationCountCalls[0].Filter);
        Assert.Equal(cts.Token, repo.ReservationCountCalls[0].Token);

        Assert.Single(repo.ReservationListCalls);
        Assert.Equal(userId, repo.ReservationListCalls[0].OwnerId);
        Assert.Equal(filter, repo.ReservationListCalls[0].Filter);
        Assert.Equal(cts.Token, repo.ReservationListCalls[0].Token);

        var page = result.Value!;
        Assert.Equal(2, page.Items.Count);
        Assert.Equal(4, page.TotalRows);
        Assert.True(page.HasMore); // 0 + 2 < 4
        Assert.Equal(filter, page.Query);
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
        Assert.Equal(query, result.Value.Query);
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

    [Theory]
    [InlineData(
        "00000000-0000-0000-0000-000000000000",
        "00000000-0000-0000-0000-000000000000",
        -1,
        0,
        "InventoryItemId"
    )]
    [InlineData(
        "00000000-0000-0000-0000-000000000000",
        "00000000-0000-0000-0000-000000000000",
        0,
        50,
        "InventoryItemId"
    )]
    [InlineData("00000000-0000-0000-0000-000000000000", null, -1, 50, "InventoryItemId")]
    [InlineData("00000000-0000-0000-0000-000000000000", null, 0, 0, "InventoryItemId")]
    [InlineData("00000000-0000-0000-0000-000000000000", null, 0, 201, "InventoryItemId")]
    [InlineData(null, "00000000-0000-0000-0000-000000000000", -1, 0, "CanonicalIngredientId")]
    [InlineData(null, "00000000-0000-0000-0000-000000000000", -1, 50, "CanonicalIngredientId")]
    [InlineData(null, "00000000-0000-0000-0000-000000000000", 0, 0, "CanonicalIngredientId")]
    [InlineData(null, "00000000-0000-0000-0000-000000000000", 0, 201, "CanonicalIngredientId")]
    [InlineData(null, null, -1, 0, "Offset")]
    [InlineData(null, null, -1, 201, "Offset")]
    public async Task ListActiveReservationsAsync_SimultaneousInvalidFields_FollowsPrecedenceWithZeroRepoCalls(
        string? itemIdStr,
        string? canonicalIdStr,
        int offset,
        int limit,
        string expectedField
    )
    {
        var actor = new ActorFake(Guid.NewGuid(), inventoryRead: true);
        var repo = new InventoryReadRepositoryFake();
        var queries = new InventoryReservationQueries(repo, actor);
        var itemId = itemIdStr is not null ? Guid.Parse(itemIdStr) : (Guid?)null;
        var canonicalId = canonicalIdStr is not null ? Guid.Parse(canonicalIdStr) : (Guid?)null;
        var query = new InventoryReservationFilter(
            InventoryItemId: itemId,
            CanonicalIngredientId: canonicalId,
            Offset: offset,
            Limit: limit
        );

        var result = await queries.ListActiveReservationsAsync(query);

        Assert.False(result.IsSuccess);
        Assert.Equal(QueryFailureKind.InvalidRequest, result.Error!.Kind);
        Assert.Equal(expectedField, result.Error.Field);
        Assert.Equal(1, actor.UserIdReadCount);
        Assert.Equal(1, actor.PermissionCheckCount);
        Assert.Empty(repo.CallOrder);
        Assert.Empty(repo.ReservationCountCalls);
        Assert.Empty(repo.ReservationListCalls);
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
            canonicalId,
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
            canonicalId,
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
            null,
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
        Assert.Equal(canonicalId, items[0].CanonicalIngredientId);
        Assert.Equal(packageId, items[0].InventoryItemId);
        Assert.Equal(1000m, items[0].RequiredAmount);
        Assert.Equal("g", items[0].RequiredUnit);
        Assert.Equal(200m, items[0].FulfilledAmount);
        Assert.Equal(800m, items[0].ReservedAmount);
        Assert.Equal(pastExpires, items[0].ExpiresAt);

        Assert.Equal(res2.Id, items[1].Id);
        Assert.Equal(canonicalId, items[1].CanonicalIngredientId);
        Assert.Null(items[1].InventoryItemId);
        Assert.Equal("ml", items[1].RequiredUnit);
        Assert.Equal(500m, items[1].ReservedAmount);
        Assert.Equal(0m, items[1].FulfilledAmount);
        Assert.Equal(futureExpires, items[1].ExpiresAt);

        Assert.Equal(res3.Id, items[2].Id);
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
            canonicalId,
            itemId,
            500m,
            "g",
            0m,
            500m,
            null,
            DateTimeOffset.UtcNow,
            1
        );
}
