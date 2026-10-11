using BrewBotApp.Application.Common.Identity;
using BrewBotApp.Application.Common.Queries;
using BrewBotApp.Application.Inventory;
using BrewBotApp.Application.Inventory.Models.Filters;
using BrewBotApp.Application.Inventory.Models.Queries;
using BrewBotApp.Application.Inventory.Models.Results;
using BrewBotApp.Application.Inventory.Packages;
using Xunit;

namespace BrewBotApp.Application.Tests.Inventory.Packages;

public sealed class InventoryPackageQueriesTests
{
    [Fact]
    public void Constructor_NullDependencies_ThrowsArgumentNullException()
    {
        var repo = new InventoryReadRepositoryFake();
        var actor = new ActorFake(Guid.NewGuid(), inventoryRead: true);

        Assert.Throws<ArgumentNullException>(
            "inventoryRepository",
            () => new InventoryPackageQueries(null!, actor)
        );
        Assert.Throws<ArgumentNullException>(
            "actorContext",
            () => new InventoryPackageQueries(repo, null!)
        );
    }

    [Fact]
    public async Task ListPackagesAsync_PreCancelledToken_ThrowsBeforeActorReadOrRepoCalls()
    {
        var actor = new ActorFake(Guid.NewGuid(), inventoryRead: true);
        var repo = new InventoryReadRepositoryFake();
        var queries = new InventoryPackageQueries(repo, actor);
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            queries.ListPackagesAsync(new InventoryPackageFilter(), cts.Token)
        );

        Assert.Equal(0, actor.UserIdReadCount);
        Assert.Equal(0, actor.PermissionCheckCount);
        Assert.Empty(repo.CallOrder);
    }

    [Fact]
    public async Task ListPackagesAsync_UnauthenticatedActor_ReturnsAuthenticationRequiredWithoutRepoCalls()
    {
        var actor = new ActorFake(Guid.Empty, inventoryRead: true);
        var repo = new InventoryReadRepositoryFake();
        var queries = new InventoryPackageQueries(repo, actor);

        var result = await queries.ListPackagesAsync(new InventoryPackageFilter());

        Assert.False(result.IsSuccess);
        Assert.Equal(QueryFailureKind.AuthenticationRequired, result.Error!.Kind);
        Assert.Null(result.Error.Field);
        Assert.Equal(1, actor.UserIdReadCount);
        Assert.Equal(0, actor.PermissionCheckCount);
        Assert.Empty(repo.CallOrder);
    }

    [Fact]
    public async Task ListPackagesAsync_PermissionDenied_ReturnsPermissionDeniedWithoutRepoCalls()
    {
        var actor = new ActorFake(Guid.NewGuid(), inventoryRead: false);
        var repo = new InventoryReadRepositoryFake();
        var queries = new InventoryPackageQueries(repo, actor);

        var result = await queries.ListPackagesAsync(new InventoryPackageFilter());

        Assert.False(result.IsSuccess);
        Assert.Equal(QueryFailureKind.PermissionDenied, result.Error!.Kind);
        Assert.Null(result.Error.Field);
        Assert.Equal(1, actor.UserIdReadCount);
        Assert.Equal(1, actor.PermissionCheckCount);
        Assert.Empty(repo.CallOrder);
    }

    [Fact]
    public async Task ListPackagesAsync_PermissionDenied_OccursBeforeInputValidation()
    {
        var actor = new ActorFake(Guid.NewGuid(), inventoryRead: false);
        var repo = new InventoryReadRepositoryFake();
        var queries = new InventoryPackageQueries(repo, actor);

        // query is null, but permission denied should be reported first
        var result = await queries.ListPackagesAsync(null!);

        Assert.False(result.IsSuccess);
        Assert.Equal(QueryFailureKind.PermissionDenied, result.Error!.Kind);
        Assert.Empty(repo.CallOrder);
    }

    [Theory]
    [InlineData(null, "query")]
    [InlineData("00000000-0000-0000-0000-000000000000", "CanonicalIngredientId")]
    public async Task ListPackagesAsync_InvalidIdsAndNull_ReturnsInvalidRequestWithField(
        string? canonicalIdStr,
        string expectedField
    )
    {
        var actor = new ActorFake(Guid.NewGuid(), inventoryRead: true);
        var repo = new InventoryReadRepositoryFake();
        var queries = new InventoryPackageQueries(repo, actor);

        InventoryPackageFilter? query = canonicalIdStr switch
        {
            null => null,
            _ => new InventoryPackageFilter(CanonicalIngredientId: Guid.Parse(canonicalIdStr)),
        };

        var result = await queries.ListPackagesAsync(query!);

        Assert.False(result.IsSuccess);
        Assert.Equal(QueryFailureKind.InvalidRequest, result.Error!.Kind);
        Assert.Equal(expectedField, result.Error.Field);
        Assert.Empty(repo.CallOrder);
    }

    [Theory]
    [InlineData("malt")]
    [InlineData("HOP")]
    [InlineData("unknown")]
    [InlineData("")]
    [InlineData("   ")]
    public async Task ListPackagesAsync_InvalidKindOrCase_ReturnsInvalidRequest(string invalidKind)
    {
        var actor = new ActorFake(Guid.NewGuid(), inventoryRead: true);
        var repo = new InventoryReadRepositoryFake();
        var queries = new InventoryPackageQueries(repo, actor);

        var result = await queries.ListPackagesAsync(
            new InventoryPackageFilter(IngredientKind: invalidKind)
        );

        Assert.False(result.IsSuccess);
        Assert.Equal(QueryFailureKind.InvalidRequest, result.Error!.Kind);
        Assert.Equal("IngredientKind", result.Error.Field);
        Assert.Empty(repo.CallOrder);
    }

    [Theory]
    [InlineData(-1, 50, "Offset")]
    [InlineData(0, 0, "Limit")]
    [InlineData(0, -5, "Limit")]
    [InlineData(0, 201, "Limit")]
    public async Task ListPackagesAsync_InvalidPagination_ReturnsInvalidRequest(
        int offset,
        int limit,
        string expectedField
    )
    {
        var actor = new ActorFake(Guid.NewGuid(), inventoryRead: true);
        var repo = new InventoryReadRepositoryFake();
        var queries = new InventoryPackageQueries(repo, actor);

        var result = await queries.ListPackagesAsync(
            new InventoryPackageFilter(Offset: offset, Limit: limit)
        );

        Assert.False(result.IsSuccess);
        Assert.Equal(QueryFailureKind.InvalidRequest, result.Error!.Kind);
        Assert.Equal(expectedField, result.Error.Field);
        Assert.Empty(repo.CallOrder);
    }

    [Fact]
    public async Task ListPackagesAsync_ValidKinds_AcceptedByValidation()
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
            var repo = new InventoryReadRepositoryFake { PackageCount = 0, Packages = [] };
            var queries = new InventoryPackageQueries(repo, actor);

            var result = await queries.ListPackagesAsync(
                new InventoryPackageFilter(IngredientKind: kind)
            );

            Assert.True(result.IsSuccess);
        }
    }

    [Fact]
    public async Task ListPackagesAsync_SuccessfulQuery_SequentiallyCountsThenListsOnSameOwnerWithQueryEcho()
    {
        var userId = Guid.NewGuid();
        var actor = new ActorFake(userId, inventoryRead: true);
        var item1 = CreateSummary(Guid.NewGuid(), "Saaz");
        var item2 = CreateSummary(Guid.NewGuid(), "Cascade");
        var repo = new InventoryReadRepositoryFake { PackageCount = 5, Packages = [item1, item2] };
        var queries = new InventoryPackageQueries(repo, actor);
        var filter = new InventoryPackageFilter(IngredientKind: "Hop", Offset: 0, Limit: 2);

        using var cts = new CancellationTokenSource();
        var result = await queries.ListPackagesAsync(filter, cts.Token);

        Assert.True(result.IsSuccess);
        Assert.Equal(1, actor.UserIdReadCount);
        Assert.Equal(2, repo.CallOrder.Count);
        Assert.Equal(nameof(repo.CountPackagesAsync), repo.CallOrder[0]);
        Assert.Equal(nameof(repo.ListPackagesAsync), repo.CallOrder[1]);

        Assert.Single(repo.PackageCountCalls);
        Assert.Equal(userId, repo.PackageCountCalls[0].OwnerId);
        Assert.Equal(filter, repo.PackageCountCalls[0].Filter);
        Assert.Equal(cts.Token, repo.PackageCountCalls[0].Token);

        Assert.Single(repo.PackageListCalls);
        Assert.Equal(userId, repo.PackageListCalls[0].OwnerId);
        Assert.Equal(filter, repo.PackageListCalls[0].Filter);
        Assert.Equal(cts.Token, repo.PackageListCalls[0].Token);

        var page = result.Value!;
        Assert.Equal(2, page.Items.Count);
        Assert.Equal(5, page.TotalRows);
        Assert.True(page.HasMore); // 0 + 2 < 5
        Assert.Equal(filter, page.Query);
    }

    [Theory]
    [InlineData(10, 0, 3, 3, true)] // First page
    [InlineData(10, 3, 3, 3, true)] // Middle page
    [InlineData(10, 9, 3, 1, false)] // Last page
    [InlineData(0, 0, 50, 0, false)] // Empty results
    [InlineData(3, int.MaxValue, 200, 0, false)] // Beyond end of rows
    public async Task ListPackagesAsync_PaginationBoundaries_ComputesTotalRowsAndHasMoreCorrectly(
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
            .Select(_ => CreateSummary(Guid.NewGuid()))
            .ToArray();
        var repo = new InventoryReadRepositoryFake { PackageCount = totalRows, Packages = items };
        var queries = new InventoryPackageQueries(repo, actor);
        var query = new InventoryPackageFilter(Offset: offset, Limit: limit);

        var result = await queries.ListPackagesAsync(query);

        Assert.True(result.IsSuccess);
        Assert.Equal(returnedCount, result.Value!.Items.Count);
        Assert.Equal(totalRows, result.Value.TotalRows);
        Assert.Equal(expectedHasMore, result.Value.HasMore);
        Assert.Equal(query, result.Value.Query);
    }

    [Fact]
    public async Task ListPackagesAsync_CountFailure_PropagatesExceptionAndPreventsList()
    {
        var actor = new ActorFake(Guid.NewGuid(), inventoryRead: true);
        var expectedEx = new InvalidOperationException("Count failed");
        var repo = new InventoryReadRepositoryFake { PackageCountFailure = expectedEx };
        var queries = new InventoryPackageQueries(repo, actor);

        var actualEx = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            queries.ListPackagesAsync(new InventoryPackageFilter())
        );

        Assert.Same(expectedEx, actualEx);
        Assert.Single(repo.CallOrder);
        Assert.Equal(nameof(repo.CountPackagesAsync), repo.CallOrder[0]);
        Assert.Empty(repo.PackageListCalls);
    }

    [Fact]
    public async Task ListPackagesAsync_ListFailure_PropagatesException()
    {
        var actor = new ActorFake(Guid.NewGuid(), inventoryRead: true);
        var expectedEx = new InvalidOperationException("List failed");
        var repo = new InventoryReadRepositoryFake
        {
            PackageCount = 1,
            PackageListFailure = expectedEx,
        };
        var queries = new InventoryPackageQueries(repo, actor);

        var actualEx = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            queries.ListPackagesAsync(new InventoryPackageFilter())
        );

        Assert.Same(expectedEx, actualEx);
        Assert.Equal(2, repo.CallOrder.Count);
    }

    [Fact]
    public async Task GetPackageAsync_PreCancelledToken_ThrowsBeforeActorReadOrRepoCalls()
    {
        var actor = new ActorFake(Guid.NewGuid(), inventoryRead: true);
        var repo = new InventoryReadRepositoryFake();
        var queries = new InventoryPackageQueries(repo, actor);
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            queries.GetPackageAsync(new InventoryPackageQuery(Guid.NewGuid()), cts.Token)
        );

        Assert.Equal(0, actor.UserIdReadCount);
        Assert.Empty(repo.CallOrder);
    }

    [Fact]
    public async Task GetPackageAsync_UnauthenticatedActor_ReturnsAuthenticationRequired()
    {
        var actor = new ActorFake(Guid.Empty, inventoryRead: true);
        var repo = new InventoryReadRepositoryFake();
        var queries = new InventoryPackageQueries(repo, actor);

        var result = await queries.GetPackageAsync(new InventoryPackageQuery(Guid.NewGuid()));

        Assert.False(result.IsSuccess);
        Assert.Equal(QueryFailureKind.AuthenticationRequired, result.Error!.Kind);
        Assert.Null(result.Error.Field);
        Assert.Equal(1, actor.UserIdReadCount);
        Assert.Empty(repo.CallOrder);
    }

    [Fact]
    public async Task GetPackageAsync_PermissionDenied_ReturnsPermissionDeniedBeforeInputValidation()
    {
        var actor = new ActorFake(Guid.NewGuid(), inventoryRead: false);
        var repo = new InventoryReadRepositoryFake();
        var queries = new InventoryPackageQueries(repo, actor);

        var result = await queries.GetPackageAsync(new InventoryPackageQuery(Guid.Empty));

        Assert.False(result.IsSuccess);
        Assert.Equal(QueryFailureKind.PermissionDenied, result.Error!.Kind);
        Assert.Empty(repo.CallOrder);
    }

    [Fact]
    public async Task GetPackageAsync_NullQuery_ReturnsInvalidRequest()
    {
        var actor = new ActorFake(Guid.NewGuid(), inventoryRead: true);
        var repo = new InventoryReadRepositoryFake();
        var queries = new InventoryPackageQueries(repo, actor);

        var result = await queries.GetPackageAsync(null!);

        Assert.False(result.IsSuccess);
        Assert.Equal(QueryFailureKind.InvalidRequest, result.Error!.Kind);
        Assert.Equal("query", result.Error.Field);
        Assert.Empty(repo.CallOrder);
    }

    [Fact]
    public async Task GetPackageAsync_EmptyPackageId_ReturnsInvalidRequest()
    {
        var actor = new ActorFake(Guid.NewGuid(), inventoryRead: true);
        var repo = new InventoryReadRepositoryFake();
        var queries = new InventoryPackageQueries(repo, actor);

        var result = await queries.GetPackageAsync(new InventoryPackageQuery(Guid.Empty));

        Assert.False(result.IsSuccess);
        Assert.Equal(QueryFailureKind.InvalidRequest, result.Error!.Kind);
        Assert.Equal("PackageId", result.Error.Field);
        Assert.Empty(repo.CallOrder);
    }

    [Fact]
    public async Task GetPackageAsync_NotFoundOrForeign_ReturnsNotFoundWithNullField()
    {
        var actor = new ActorFake(Guid.NewGuid(), inventoryRead: true);
        var repo = new InventoryReadRepositoryFake { PackageDetails = null };
        var queries = new InventoryPackageQueries(repo, actor);

        var missing = await queries.GetPackageAsync(new InventoryPackageQuery(Guid.NewGuid()));

        Assert.False(missing.IsSuccess);
        Assert.Equal(QueryFailureKind.NotFound, missing.Error!.Kind);
        Assert.Null(missing.Error.Field);
        Assert.Null(missing.Value);
        Assert.Single(repo.PackageGetCalls);
    }

    [Fact]
    public async Task GetPackageAsync_Found_ReturnsPackageDetailsAndPassesIncludeArchived()
    {
        var userId = Guid.NewGuid();
        var packageId = Guid.NewGuid();
        var actor = new ActorFake(userId, inventoryRead: true);
        var details = CreateDetails(packageId);
        var repo = new InventoryReadRepositoryFake { PackageDetails = details };
        var queries = new InventoryPackageQueries(repo, actor);
        using var cts = new CancellationTokenSource();

        var result = await queries.GetPackageAsync(
            new InventoryPackageQuery(packageId, IncludeArchived: true),
            cts.Token
        );

        Assert.True(result.IsSuccess);
        Assert.Same(details, result.Value);
        Assert.Equal(1, actor.UserIdReadCount);
        Assert.Equal(1, actor.PermissionCheckCount);
        Assert.Single(repo.PackageGetCalls);
        Assert.Equal(userId, repo.PackageGetCalls[0].OwnerId);
        Assert.Equal(packageId, repo.PackageGetCalls[0].PackageId);
        Assert.True(repo.PackageGetCalls[0].IncludeArchived);
        Assert.Equal(cts.Token, repo.PackageGetCalls[0].Token);
    }

    [Theory]
    [InlineData(
        "00000000-0000-0000-0000-000000000000",
        "InvalidKind",
        -1,
        0,
        "CanonicalIngredientId"
    )]
    [InlineData(
        "00000000-0000-0000-0000-000000000000",
        "InvalidKind",
        0,
        50,
        "CanonicalIngredientId"
    )]
    [InlineData("00000000-0000-0000-0000-000000000000", "Malt", -1, 50, "CanonicalIngredientId")]
    [InlineData("00000000-0000-0000-0000-000000000000", "Malt", 0, 0, "CanonicalIngredientId")]
    [InlineData("00000000-0000-0000-0000-000000000000", "Malt", 0, 201, "CanonicalIngredientId")]
    [InlineData(null, "InvalidKind", -1, 0, "IngredientKind")]
    [InlineData(null, "InvalidKind", -1, 50, "IngredientKind")]
    [InlineData(null, "InvalidKind", 0, 0, "IngredientKind")]
    [InlineData(null, "InvalidKind", 0, 201, "IngredientKind")]
    [InlineData(null, "Malt", -1, 0, "Offset")]
    [InlineData(null, "Malt", -1, 201, "Offset")]
    public async Task ListPackagesAsync_SimultaneousInvalidFields_FollowsPrecedenceWithZeroRepoCalls(
        string? canonicalIdStr,
        string? ingredientKind,
        int offset,
        int limit,
        string expectedField
    )
    {
        var actor = new ActorFake(Guid.NewGuid(), inventoryRead: true);
        var repo = new InventoryReadRepositoryFake();
        var queries = new InventoryPackageQueries(repo, actor);
        var canonicalId = canonicalIdStr is not null ? Guid.Parse(canonicalIdStr) : (Guid?)null;
        var query = new InventoryPackageFilter(
            CanonicalIngredientId: canonicalId,
            IngredientKind: ingredientKind,
            Offset: offset,
            Limit: limit
        );

        var result = await queries.ListPackagesAsync(query);

        Assert.False(result.IsSuccess);
        Assert.Equal(QueryFailureKind.InvalidRequest, result.Error!.Kind);
        Assert.Equal(expectedField, result.Error.Field);
        Assert.Equal(1, actor.UserIdReadCount);
        Assert.Equal(1, actor.PermissionCheckCount);
        Assert.Empty(repo.CallOrder);
        Assert.Empty(repo.PackageCountCalls);
        Assert.Empty(repo.PackageListCalls);
    }

    [Fact]
    public async Task ListPackagesAsync_CountRepositoryCancellation_PropagatesTokenAndPreventsList()
    {
        var actor = new ActorFake(Guid.NewGuid(), inventoryRead: true);
        using var cts = new CancellationTokenSource();
        var repo = new InventoryReadRepositoryFake
        {
            PackageCountFailure = new OperationCanceledException(cts.Token),
        };
        var queries = new InventoryPackageQueries(repo, actor);

        var ex = await Assert.ThrowsAsync<OperationCanceledException>(() =>
            queries.ListPackagesAsync(new InventoryPackageFilter(), cts.Token)
        );

        Assert.Equal(cts.Token, ex.CancellationToken);
        Assert.Single(repo.CallOrder);
        Assert.Equal(nameof(repo.CountPackagesAsync), repo.CallOrder[0]);
        Assert.Empty(repo.PackageListCalls);
    }

    [Fact]
    public async Task ListPackagesAsync_ListRepositoryCancellation_PropagatesToken()
    {
        var actor = new ActorFake(Guid.NewGuid(), inventoryRead: true);
        using var cts = new CancellationTokenSource();
        var repo = new InventoryReadRepositoryFake
        {
            PackageCount = 1,
            PackageListFailure = new OperationCanceledException(cts.Token),
        };
        var queries = new InventoryPackageQueries(repo, actor);

        var ex = await Assert.ThrowsAsync<OperationCanceledException>(() =>
            queries.ListPackagesAsync(new InventoryPackageFilter(), cts.Token)
        );

        Assert.Equal(cts.Token, ex.CancellationToken);
        Assert.Equal(2, repo.CallOrder.Count);
        Assert.Equal(nameof(repo.CountPackagesAsync), repo.CallOrder[0]);
        Assert.Equal(nameof(repo.ListPackagesAsync), repo.CallOrder[1]);
    }

    [Fact]
    public async Task GetPackageAsync_RepositoryCancellation_PropagatesToken()
    {
        var actor = new ActorFake(Guid.NewGuid(), inventoryRead: true);
        using var cts = new CancellationTokenSource();
        var repo = new InventoryReadRepositoryFake
        {
            PackageGetFailure = new OperationCanceledException(cts.Token),
        };
        var queries = new InventoryPackageQueries(repo, actor);

        var ex = await Assert.ThrowsAsync<OperationCanceledException>(() =>
            queries.GetPackageAsync(new InventoryPackageQuery(Guid.NewGuid()), cts.Token)
        );

        Assert.Equal(cts.Token, ex.CancellationToken);
        Assert.Single(repo.CallOrder);
        Assert.Equal(nameof(repo.GetPackageAsync), repo.CallOrder[0]);
    }

    [Fact]
    public async Task ListPackagesAsync_PreservesNullablePropertiesAndSeparateUnitsWithoutTransformation()
    {
        var actor = new ActorFake(Guid.NewGuid(), inventoryRead: true);
        var canonicalId = Guid.NewGuid();
        var openedOn = new DateOnly(2026, 1, 15);
        var bestBefore = new DateOnly(2027, 1, 15);
        var archivedAt = new DateTimeOffset(2026, 6, 1, 12, 0, 0, TimeSpan.Zero);

        var item1 = new InventoryPackageSummary(
            Guid.NewGuid(),
            canonicalId,
            "Pilsner Malt",
            "Weyermann Pilsner",
            "Malt",
            5000m,
            "g",
            "Sealed",
            5.5m,
            openedOn,
            bestBefore,
            DateTimeOffset.UtcNow,
            archivedAt,
            2
        );

        var item2 = new InventoryPackageSummary(
            Guid.NewGuid(),
            null,
            null,
            "Lactic Acid 80%",
            "WaterAddition",
            250m,
            "ml",
            "Opened",
            null,
            null,
            null,
            DateTimeOffset.UtcNow,
            null,
            1
        );

        var item3 = new InventoryPackageSummary(
            Guid.NewGuid(),
            null,
            null,
            "Whirlfloc Tablets",
            "FiningOrProcessingAid",
            10m,
            "each",
            "Sealed",
            null,
            null,
            null,
            DateTimeOffset.UtcNow,
            null,
            1
        );

        var repo = new InventoryReadRepositoryFake
        {
            PackageCount = 3,
            Packages = [item1, item2, item3],
        };
        var queries = new InventoryPackageQueries(repo, actor);

        var result = await queries.ListPackagesAsync(new InventoryPackageFilter());

        Assert.True(result.IsSuccess);
        var items = result.Value!.Items;
        Assert.Equal(3, items.Count);

        Assert.Equal(item1.Id, items[0].Id);
        Assert.Equal(canonicalId, items[0].CanonicalIngredientId);
        Assert.Equal("Pilsner Malt", items[0].CanonicalName);
        Assert.Equal("Weyermann Pilsner", items[0].OriginalName);
        Assert.Equal("Malt", items[0].IngredientKind);
        Assert.Equal(5000m, items[0].CurrentAmount);
        Assert.Equal("g", items[0].Unit);
        Assert.Equal("Sealed", items[0].PackageState);
        Assert.Equal(5.5m, items[0].AlphaAcidPercent);
        Assert.Equal(openedOn, items[0].OpenedOn);
        Assert.Equal(bestBefore, items[0].BestBefore);
        Assert.Equal(archivedAt, items[0].ArchivedAt);
        Assert.Equal(2, items[0].ConcurrencyVersion);

        Assert.Equal(item2.Id, items[1].Id);
        Assert.Null(items[1].CanonicalIngredientId);
        Assert.Null(items[1].CanonicalName);
        Assert.Equal("ml", items[1].Unit);
        Assert.Null(items[1].AlphaAcidPercent);
        Assert.Null(items[1].OpenedOn);
        Assert.Null(items[1].BestBefore);
        Assert.Null(items[1].ArchivedAt);

        Assert.Equal(item3.Id, items[2].Id);
        Assert.Equal("each", items[2].Unit);
        Assert.Equal("FiningOrProcessingAid", items[2].IngredientKind);
    }

    [Fact]
    public async Task GetPackageAsync_RepoFailure_PropagatesException()
    {
        var actor = new ActorFake(Guid.NewGuid(), inventoryRead: true);
        var expectedEx = new InvalidOperationException("Get failed");
        var repo = new InventoryReadRepositoryFake { PackageGetFailure = expectedEx };
        var queries = new InventoryPackageQueries(repo, actor);

        var actualEx = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            queries.GetPackageAsync(new InventoryPackageQuery(Guid.NewGuid()))
        );

        Assert.Same(expectedEx, actualEx);
    }

    private static InventoryPackageSummary CreateSummary(Guid id, string name = "Cascade") =>
        new(
            id,
            null,
            null,
            name,
            "Hop",
            100m,
            "g",
            "Sealed",
            5.5m,
            null,
            null,
            DateTimeOffset.UtcNow,
            null,
            1
        );

    private static InventoryPackageDetails CreateDetails(Guid id) =>
        new(
            CreateSummary(id),
            100m,
            "Yakima",
            "US",
            "Pellet",
            2025,
            null,
            null,
            null,
            null,
            null,
            null,
            null,
            null,
            null,
            null,
            "Freezer",
            "Notes",
            DateTimeOffset.UtcNow
        );
}
