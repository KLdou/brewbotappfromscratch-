using BrewBotApp.Application.Common.Identity;
using BrewBotApp.Application.Common.Queries;
using BrewBotApp.Application.Common.Validation;
using BrewBotApp.Application.Inventory;
using BrewBotApp.Application.Inventory.Models.Queries;
using BrewBotApp.Application.Inventory.Models.Results;
using BrewBotApp.Application.Inventory.Packages;
using Xunit;

namespace BrewBotApp.Application.Tests.Inventory.Packages;

public sealed class InventoryPackageHistoryQueriesTests
{
    private static InventoryPackageQueries CreateQueries(
        IInventoryRepository repo,
        IApplicationActorContext actor,
        IQueryRequestValidator? validator = null
    ) => new(repo, new QueryAccessService(actor), validator ?? new QueryRequestValidator());

    [Fact]
    public async Task ListPackageHistoryAsync_PreCancelledToken_ThrowsBeforeActorReadOrRepoCalls()
    {
        var actor = new ActorFake(Guid.NewGuid());
        var repo = new InventoryReadRepositoryFake();
        var queries = CreateQueries(repo, actor);
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            queries.ListPackageHistoryAsync(
                new InventoryPackageHistoryQuery(Guid.NewGuid()),
                cts.Token
            )
        );

        Assert.Equal(0, actor.UserIdReadCount);
        Assert.Empty(repo.CallOrder);
        Assert.Empty(repo.PackageHistoryCalls);
    }

    [Fact]
    public async Task ListPackageHistoryAsync_UnauthenticatedActor_PrecedesInputValidationAndExecutesNoRepoCalls()
    {
        var actor = new ActorFake(Guid.Empty);
        var repo = new InventoryReadRepositoryFake();
        var queries = CreateQueries(repo, actor);

        var nullResult = await queries.ListPackageHistoryAsync(null!);
        var emptyPackageResult = await queries.ListPackageHistoryAsync(
            new InventoryPackageHistoryQuery(Guid.Empty, Offset: -1, Limit: 201)
        );

        Assert.False(nullResult.IsSuccess);
        Assert.Equal(QueryFailureKind.AuthenticationRequired, nullResult.Error!.Kind);
        Assert.Null(nullResult.Error.Field);
        Assert.False(emptyPackageResult.IsSuccess);
        Assert.Equal(QueryFailureKind.AuthenticationRequired, emptyPackageResult.Error!.Kind);
        Assert.Null(emptyPackageResult.Error.Field);
        Assert.Equal(2, actor.UserIdReadCount);
        Assert.Empty(repo.CallOrder);
    }

    [Fact]
    public async Task ListPackageHistoryAsync_NullQuery_ReturnsInvalidRequestWithoutRepoCalls()
    {
        var actor = new ActorFake(Guid.NewGuid());
        var repo = new InventoryReadRepositoryFake();
        var queries = CreateQueries(repo, actor);

        var result = await queries.ListPackageHistoryAsync(null!);

        Assert.False(result.IsSuccess);
        Assert.Equal(QueryFailureKind.InvalidRequest, result.Error!.Kind);
        Assert.Equal("query", result.Error.Field);
        Assert.Empty(repo.CallOrder);
    }

    [Fact]
    public async Task ListPackageHistoryAsync_EmptyPackageId_TakesPrecedenceOverInvalidPaginationWithoutRepoCalls()
    {
        var actor = new ActorFake(Guid.NewGuid());
        var repo = new InventoryReadRepositoryFake();
        var queries = CreateQueries(repo, actor);

        var result = await queries.ListPackageHistoryAsync(
            new InventoryPackageHistoryQuery(
                Guid.Empty,
                IncludeArchived: true,
                Offset: -5,
                Limit: 0
            )
        );

        Assert.False(result.IsSuccess);
        Assert.Equal(QueryFailureKind.InvalidRequest, result.Error!.Kind);
        Assert.Equal("PackageId", result.Error.Field);
        Assert.Empty(repo.CallOrder);
    }

    [Theory]
    [InlineData(-1, 50, "Offset")]
    [InlineData(int.MinValue, 0, "Offset")]
    [InlineData(0, 0, "Limit")]
    [InlineData(0, -1, "Limit")]
    [InlineData(0, 201, "Limit")]
    [InlineData(0, int.MaxValue, "Limit")]
    public async Task ListPackageHistoryAsync_InvalidPagination_ReturnsFieldErrorWithoutRepoCalls(
        int offset,
        int limit,
        string expectedField
    )
    {
        var actor = new ActorFake(Guid.NewGuid());
        var repo = new InventoryReadRepositoryFake();
        var queries = CreateQueries(repo, actor);

        var result = await queries.ListPackageHistoryAsync(
            new InventoryPackageHistoryQuery(Guid.NewGuid(), Offset: offset, Limit: limit)
        );

        Assert.False(result.IsSuccess);
        Assert.Equal(QueryFailureKind.InvalidRequest, result.Error!.Kind);
        Assert.Equal(expectedField, result.Error.Field);
        Assert.Empty(repo.CallOrder);
    }

    [Fact]
    public async Task ListPackageHistoryAsync_DefaultAndCustomQueries_ForwardOwnerTokenAndExactFilter()
    {
        var ownerId = Guid.NewGuid();
        var packageId = Guid.NewGuid();
        var actor = new ActorFake(ownerId);
        using var cts = new CancellationTokenSource();
        var defaultQuery = new InventoryPackageHistoryQuery(packageId);
        var customQuery = new InventoryPackageHistoryQuery(
            packageId,
            IncludeArchived: true,
            Offset: int.MaxValue,
            Limit: 200
        );
        var emptyPage = new InventoryPackageHistoryPage(
            packageId,
            "ml",
            [],
            defaultQuery,
            0,
            false
        );
        var repo = new InventoryReadRepositoryFake { PackageHistory = emptyPage };
        var queries = CreateQueries(repo, actor);

        var defaultResult = await queries.ListPackageHistoryAsync(defaultQuery, cts.Token);
        repo.PackageHistory = new InventoryPackageHistoryPage(
            packageId,
            "ml",
            [],
            customQuery,
            10,
            false
        );
        var customResult = await queries.ListPackageHistoryAsync(customQuery, cts.Token);

        Assert.True(defaultResult.IsSuccess);
        Assert.Same(emptyPage, defaultResult.Value);
        Assert.True(customResult.IsSuccess);
        Assert.Equal(10, customResult.Value!.TotalRows);
        Assert.False(customResult.Value.HasMore);
        Assert.Collection(
            repo.PackageHistoryCalls,
            call =>
            {
                Assert.Equal(ownerId, call.OwnerId);
                Assert.False(call.Query.IncludeArchived);
                Assert.Equal(0, call.Query.Offset);
                Assert.Equal(50, call.Query.Limit);
                Assert.Equal(cts.Token, call.Token);
            },
            call =>
            {
                Assert.Equal(ownerId, call.OwnerId);
                Assert.True(call.Query.IncludeArchived);
                Assert.Equal(int.MaxValue, call.Query.Offset);
                Assert.Equal(200, call.Query.Limit);
                Assert.Equal(cts.Token, call.Token);
            }
        );
    }

    [Fact]
    public async Task ListPackageHistoryAsync_PopulatedPage_PreservesSignedDeltasUnitsReasonsTimestampsAndCorrectionLinks()
    {
        var ownerId = Guid.NewGuid();
        var packageId = Guid.NewGuid();
        var op1 = Guid.NewGuid();
        var op2 = Guid.NewGuid();
        var tx1 = Guid.NewGuid();
        var tx2 = Guid.NewGuid();
        var created = new DateTimeOffset(2026, 10, 17, 9, 2, 0, TimeSpan.Zero);
        var occurred = new DateTimeOffset(2026, 10, 16, 18, 15, 0, TimeSpan.Zero);
        var query = new InventoryPackageHistoryQuery(packageId, IncludeArchived: false, 0, 2);
        var movements = new[]
        {
            new InventoryPackageMovement(
                tx2,
                packageId,
                op2,
                "Correction",
                0.125m,
                "g",
                "  Recount fix (keep spacing)  ",
                null,
                created,
                tx1
            ),
            new InventoryPackageMovement(
                tx1,
                packageId,
                op1,
                "ManualAdjustment",
                -400.125m,
                "g",
                "Scale adjustment",
                occurred,
                created,
                null
            ),
        };
        var expectedPage = new InventoryPackageHistoryPage(
            packageId,
            "g",
            movements,
            query,
            4,
            true
        );
        var repo = new InventoryReadRepositoryFake { PackageHistory = expectedPage };
        var queries = CreateQueries(repo, new ActorFake(ownerId));

        var result = await queries.ListPackageHistoryAsync(query);

        Assert.True(result.IsSuccess);
        Assert.Same(expectedPage, result.Value);
        Assert.Equal("  Recount fix (keep spacing)  ", result.Value!.Items[0].Reason);
        Assert.Equal(tx1, result.Value.Items[0].CorrectionOfId);
        Assert.Equal(-400.125m, result.Value.Items[1].AmountDelta);
        Assert.Equal(occurred, result.Value.Items[1].OccurredAt);
    }

    [Fact]
    public async Task ListPackageHistoryAsync_NullFromRepository_ReturnsUniformNotFoundWithoutField()
    {
        var actor = new ActorFake(Guid.NewGuid());
        var repo = new InventoryReadRepositoryFake { PackageHistory = null };
        var queries = CreateQueries(repo, actor);

        var result = await queries.ListPackageHistoryAsync(
            new InventoryPackageHistoryQuery(Guid.NewGuid(), IncludeArchived: true)
        );

        Assert.False(result.IsSuccess);
        Assert.Equal(QueryFailureKind.NotFound, result.Error!.Kind);
        Assert.Null(result.Error.Field);
        Assert.Single(repo.PackageHistoryCalls);
    }
}
