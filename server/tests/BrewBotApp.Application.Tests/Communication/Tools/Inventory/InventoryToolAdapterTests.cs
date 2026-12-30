using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Application.Common.Identity;
using BrewBotApp.Application.Common.Models.Ingredients;
using BrewBotApp.Application.Common.Queries;
using BrewBotApp.Application.Communication.Tools.Inventory;
using BrewBotApp.Application.Inventory.Models.Commands;
using BrewBotApp.Application.Inventory.Models.Queries;
using BrewBotApp.Application.Inventory.Models.Results;
using BrewBotApp.Application.Inventory.Packages;
using BrewBotApp.Application.Inventory.Queries;
using BrewBotApp.Application.Inventory.Receipts;
using Xunit;

namespace BrewBotApp.Application.Tests.Communication.Tools.Inventory;

public sealed class InventoryToolAdapterTests
{
    private static readonly Guid activeUserId = Guid.Parse("11111111-1111-4111-8111-111111111111");
    private static readonly Guid pilsnerCanonicalId = Guid.Parse(
        "22222222-2222-4222-8222-222222222222"
    );
    private static readonly Guid packageAId = Guid.Parse("33333333-3333-4333-8333-333333333333");
    private static readonly Guid packageBId = Guid.Parse("44444444-4444-4444-8444-444444444444");
    private static readonly Guid inaccessiblePackageId = Guid.Parse(
        "55555555-5555-4555-8555-555555555555"
    );

    [Fact]
    public async Task GetDetailedAsync_ForwardsFiltersFlagsPaginationAndToken_AndPreservesResult()
    {
        var queries = new RecordingInventoryQueries();
        var packageQueries = new RecordingInventoryPackageQueries();
        var receiptCommands = new RecordingInventoryReceiptCommands();
        var actor = new StubActorContext(activeUserId, canMutateDomain: true);
        using var cts = new CancellationTokenSource();

        var inputQuery = new InventoryDetailedQuery(
            Ingredients:
            [
                new IngredientIdentity(
                    IngredientKind: "fermentable",
                    CanonicalIngredientId: pilsnerCanonicalId
                ),
                new IngredientIdentity(IngredientKind: "hop", CanonicalIngredientId: null),
            ],
            IncludeArchived: true,
            IncludeEmpty: true,
            Offset: 2,
            Limit: 10
        );

        var expectedItems = new InventoryIngredientBalance[]
        {
            new(
                new IngredientIdentity("fermentable", pilsnerCanonicalId),
                Guid.Parse("66666666-6666-4666-8666-666666666666"),
                "Pilsner Malt",
                "g",
                2500m,
                2
            ),
            new(
                new IngredientIdentity("hop", null),
                Guid.Parse("77777777-7777-4777-8777-777777777777"),
                "Saaz",
                "g",
                125.5m,
                1
            ),
        };
        var expectedPage = new InventoryDetailedPage(
            expectedItems,
            inputQuery,
            TotalRows: 15,
            HasMore: true
        );
        var expectedResult = QueryResult<InventoryDetailedPage>.Success(expectedPage);

        queries.DetailedHandler = (_, _) => Task.FromResult(expectedResult);

        var adapter = new InventoryToolAdapter(queries, packageQueries, receiptCommands, actor);

        var actual = await adapter.GetDetailedAsync(inputQuery, cts.Token);

        Assert.Same(expectedResult, actual);
        Assert.True(actual.IsSuccess);
        Assert.Equal(expectedItems, actual.Value!.Items);
        Assert.Equal(inputQuery, actual.Value.Query);
        Assert.Equal(15, actual.Value.TotalRows);
        Assert.True(actual.Value.HasMore);

        var call = Assert.Single(queries.DetailedCalls);
        Assert.Same(inputQuery, call.Query);
        Assert.Equal(cts.Token, call.Token);
        Assert.Equal(0, queries.CommonCallCount);
        Assert.Empty(packageQueries.HistoryCalls);
        Assert.Empty(receiptCommands.ReceiptCalls);
    }

    [Fact]
    public async Task GetDetailedAsync_EmptyFilters_ForwardsToServiceAsAll()
    {
        var queries = new RecordingInventoryQueries();
        var packageQueries = new RecordingInventoryPackageQueries();
        var receiptCommands = new RecordingInventoryReceiptCommands();
        var actor = new StubActorContext(activeUserId, canMutateDomain: false);
        using var cts = new CancellationTokenSource();

        var inputQuery = new InventoryDetailedQuery(Ingredients: []);
        var expectedPage = new InventoryDetailedPage([], inputQuery, TotalRows: 0, HasMore: false);
        var expectedResult = QueryResult<InventoryDetailedPage>.Success(expectedPage);
        queries.DetailedHandler = (_, _) => Task.FromResult(expectedResult);

        var adapter = new InventoryToolAdapter(queries, packageQueries, receiptCommands, actor);

        var actual = await adapter.GetDetailedAsync(inputQuery, cts.Token);

        Assert.Same(expectedResult, actual);
        var call = Assert.Single(queries.DetailedCalls);
        Assert.Same(inputQuery, call.Query);
        Assert.Equal(cts.Token, call.Token);
    }

    [Fact]
    public async Task ListPackageHistoryAsync_SelectedPackageB_ForwardsExactIdPaginationAndToken()
    {
        var queries = new RecordingInventoryQueries();
        var packageQueries = new RecordingInventoryPackageQueries();
        var receiptCommands = new RecordingInventoryReceiptCommands();
        var actor = new StubActorContext(activeUserId, canMutateDomain: true);
        using var cts = new CancellationTokenSource();

        var queryForB = new InventoryPackageHistoryQuery(
            PackageId: packageBId,
            IncludeArchived: true,
            Offset: 5,
            Limit: 12
        );
        var movement = new InventoryPackageMovement(
            Id: Guid.Parse("88888888-8888-4888-8888-888888888888"),
            PackageId: packageBId,
            OperationId: Guid.Parse("99999999-9999-4999-8999-999999999999"),
            Kind: "receipt",
            AmountDelta: 1000m,
            Unit: "g",
            Reason: "restock",
            OccurredAt: new DateTimeOffset(2026, 12, 20, 10, 0, 0, TimeSpan.Zero),
            CreatedAt: new DateTimeOffset(2026, 12, 20, 10, 5, 0, TimeSpan.Zero),
            CorrectionOfId: null
        );
        var expectedPage = new InventoryPackageHistoryPage(
            packageBId,
            "g",
            [movement],
            queryForB,
            TotalRows: 18,
            HasMore: true
        );
        var expectedResult = QueryResult<InventoryPackageHistoryPage>.Success(expectedPage);

        packageQueries.HistoryHandler = (q, _) =>
        {
            if (q.PackageId == packageAId)
            {
                throw new InvalidOperationException("Adapter must not query Package A.");
            }

            return Task.FromResult(expectedResult);
        };

        var adapter = new InventoryToolAdapter(queries, packageQueries, receiptCommands, actor);

        var actual = await adapter.ListPackageHistoryAsync(queryForB, cts.Token);

        Assert.Same(expectedResult, actual);
        Assert.Equal(packageBId, actual.Value!.PackageId);
        var call = Assert.Single(packageQueries.HistoryCalls);
        Assert.Same(queryForB, call.Query);
        Assert.Equal(packageBId, call.Query.PackageId);
        Assert.Equal(cts.Token, call.Token);
        Assert.Equal(0, packageQueries.ListPackagesCallCount);
        Assert.Equal(0, packageQueries.GetPackageCallCount);
    }

    [Fact]
    public async Task ListPackageHistoryAsync_InaccessiblePackage_PropagatesNotFoundWithoutFallback()
    {
        var queries = new RecordingInventoryQueries();
        var packageQueries = new RecordingInventoryPackageQueries();
        var receiptCommands = new RecordingInventoryReceiptCommands();
        var actor = new StubActorContext(activeUserId, canMutateDomain: true);

        var query = new InventoryPackageHistoryQuery(PackageId: inaccessiblePackageId);
        var expectedFailure = QueryResult<InventoryPackageHistoryPage>.Failure(
            new QueryError(QueryFailureKind.NotFound, "packageId")
        );
        packageQueries.HistoryHandler = (_, _) => Task.FromResult(expectedFailure);

        var adapter = new InventoryToolAdapter(queries, packageQueries, receiptCommands, actor);

        var actual = await adapter.ListPackageHistoryAsync(query);

        Assert.Same(expectedFailure, actual);
        Assert.False(actual.IsSuccess);
        Assert.Equal(QueryFailureKind.NotFound, actual.Error!.Kind);
        var call = Assert.Single(packageQueries.HistoryCalls);
        Assert.Equal(inaccessiblePackageId, call.Query.PackageId);
    }

    [Fact]
    public async Task RecordReceiptAsync_ForwardsAllFieldsAndServerKey_AndPreservesResultAndReplay()
    {
        var queries = new RecordingInventoryQueries();
        var packageQueries = new RecordingInventoryPackageQueries();
        var receiptCommands = new RecordingInventoryReceiptCommands();
        var actor = new StubActorContext(activeUserId, canMutateDomain: true);
        using var cts = new CancellationTokenSource();

        var arguments = new InventoryReceiptArguments(
            OriginalName: "Pilsner",
            Amount: 1m,
            Unit: "kg",
            CanonicalIngredientId: pilsnerCanonicalId,
            IngredientKind: "fermentable",
            PurchasedOn: new DateOnly(2026, 12, 29)
        );
        const string serverKey = "tg:chat-1:msg-42:receipt-1";

        var opId = Guid.Parse("aaaaaaaa-aaaa-4aaa-8aaa-aaaaaaaaaaaa");
        var itemId = Guid.Parse("bbbbbbbb-bbbb-4bbb-8bbb-bbbbbbbbbbbb");
        var txId = Guid.Parse("cccccccc-cccc-4ccc-8ccc-cccccccccccc");
        var committedAt = new DateTimeOffset(2026, 12, 29, 12, 30, 0, TimeSpan.Zero);

        var freshResult = CommandResult<RecordInventoryReceiptResult>.Success(
            new RecordInventoryReceiptResult(opId, itemId, txId, 1000m, "g", committedAt, false)
        );
        var replayedResult = CommandResult<RecordInventoryReceiptResult>.Success(
            new RecordInventoryReceiptResult(opId, itemId, txId, 1000m, "g", committedAt, true)
        );

        var callNumber = 0;
        receiptCommands.ReceiptHandler = (_, _) =>
        {
            callNumber++;
            return Task.FromResult(callNumber == 1 ? freshResult : replayedResult);
        };

        var adapter = new InventoryToolAdapter(queries, packageQueries, receiptCommands, actor);

        var first = await adapter.RecordReceiptAsync(arguments, serverKey, cts.Token);
        var second = await adapter.RecordReceiptAsync(arguments, serverKey, cts.Token);

        Assert.Same(freshResult, first);
        Assert.False(first.Value!.WasReplayed);
        Assert.Equal(1000m, first.Value.ReceivedAmount);
        Assert.Equal("g", first.Value.Unit);

        Assert.Same(replayedResult, second);
        Assert.True(second.Value!.WasReplayed);

        Assert.Equal(2, receiptCommands.ReceiptCalls.Count);
        var expectedCommand = new RecordInventoryReceiptCommand(
            IdempotencyKey: serverKey,
            OriginalName: "Pilsner",
            Amount: 1m,
            Unit: "kg",
            CanonicalIngredientId: pilsnerCanonicalId,
            IngredientKind: "fermentable",
            PurchasedOn: new DateOnly(2026, 12, 29)
        );
        Assert.Equal(expectedCommand, receiptCommands.ReceiptCalls[0].Command);
        Assert.Equal(cts.Token, receiptCommands.ReceiptCalls[0].Token);
        Assert.Equal(expectedCommand, receiptCommands.ReceiptCalls[1].Command);
        Assert.Equal(cts.Token, receiptCommands.ReceiptCalls[1].Token);
    }

    [Fact]
    public async Task RecordReceiptAsync_PreservesOptionalNullsOriginalPunctuationAndFailure()
    {
        var queries = new RecordingInventoryQueries();
        var packageQueries = new RecordingInventoryPackageQueries();
        var receiptCommands = new RecordingInventoryReceiptCommands();
        var actor = new StubActorContext(activeUserId, canMutateDomain: true);

        var arguments = new InventoryReceiptArguments(
            OriginalName: "Weyermann® Pilsner (Floor-Malted), 2026!",
            Amount: 0m,
            Unit: "kg",
            CanonicalIngredientId: null,
            IngredientKind: null,
            PurchasedOn: null
        );
        const string serverKey = "tg:chat-1:msg-43:receipt-1";
        var expectedFailure = CommandResult<RecordInventoryReceiptResult>.Failure(
            new CommandError(CommandFailureKind.InvalidRequest, "amount")
        );
        receiptCommands.ReceiptHandler = (_, _) => Task.FromResult(expectedFailure);

        var adapter = new InventoryToolAdapter(queries, packageQueries, receiptCommands, actor);

        var actual = await adapter.RecordReceiptAsync(arguments, serverKey);

        Assert.Same(expectedFailure, actual);
        Assert.False(actual.IsSuccess);
        Assert.Equal(CommandFailureKind.InvalidRequest, actual.Error!.Kind);

        var call = Assert.Single(receiptCommands.ReceiptCalls);
        Assert.Equal("Weyermann® Pilsner (Floor-Malted), 2026!", call.Command.OriginalName);
        Assert.Equal(0m, call.Command.Amount);
        Assert.Null(call.Command.CanonicalIngredientId);
        Assert.Null(call.Command.IngredientKind);
        Assert.Null(call.Command.PurchasedOn);
    }

    [Fact]
    public async Task EmptyActor_RejectsAllOperationsWithoutCallingServices()
    {
        var queries = new RecordingInventoryQueries();
        var packageQueries = new RecordingInventoryPackageQueries();
        var receiptCommands = new RecordingInventoryReceiptCommands();
        var actor = new StubActorContext(Guid.Empty, canMutateDomain: true);

        var adapter = new InventoryToolAdapter(queries, packageQueries, receiptCommands, actor);

        var detailed = await adapter.GetDetailedAsync(new InventoryDetailedQuery());
        var history = await adapter.ListPackageHistoryAsync(
            new InventoryPackageHistoryQuery(packageBId)
        );
        var receipt = await adapter.RecordReceiptAsync(
            new InventoryReceiptArguments("Pilsner", 1m, "kg"),
            "key-1"
        );

        Assert.False(detailed.IsSuccess);
        Assert.Equal(QueryFailureKind.AuthenticationRequired, detailed.Error!.Kind);
        Assert.False(history.IsSuccess);
        Assert.Equal(QueryFailureKind.AuthenticationRequired, history.Error!.Kind);
        Assert.False(receipt.IsSuccess);
        Assert.Equal(CommandFailureKind.AuthenticationRequired, receipt.Error!.Kind);

        Assert.Empty(queries.DetailedCalls);
        Assert.Empty(packageQueries.HistoryCalls);
        Assert.Empty(receiptCommands.ReceiptCalls);
    }

    [Fact]
    public async Task ReadOnlyActor_AllowsReads_DeniesReceiptWithoutCallingCommand()
    {
        var queries = new RecordingInventoryQueries();
        var packageQueries = new RecordingInventoryPackageQueries();
        var receiptCommands = new RecordingInventoryReceiptCommands();
        var actor = new StubActorContext(activeUserId, canMutateDomain: false);

        var detailedQuery = new InventoryDetailedQuery();
        var historyQuery = new InventoryPackageHistoryQuery(packageBId);
        queries.DetailedHandler = (_, _) =>
            Task.FromResult(
                QueryResult<InventoryDetailedPage>.Success(
                    new InventoryDetailedPage([], detailedQuery, 0, false)
                )
            );
        packageQueries.HistoryHandler = (_, _) =>
            Task.FromResult(
                QueryResult<InventoryPackageHistoryPage>.Success(
                    new InventoryPackageHistoryPage(packageBId, "g", [], historyQuery, 0, false)
                )
            );

        var adapter = new InventoryToolAdapter(queries, packageQueries, receiptCommands, actor);

        var detailed = await adapter.GetDetailedAsync(detailedQuery);
        var history = await adapter.ListPackageHistoryAsync(historyQuery);
        var receipt = await adapter.RecordReceiptAsync(
            new InventoryReceiptArguments("Pilsner", 1m, "kg"),
            "key-readonly"
        );

        Assert.True(detailed.IsSuccess);
        Assert.True(history.IsSuccess);
        Assert.False(receipt.IsSuccess);
        Assert.Equal(CommandFailureKind.PermissionDenied, receipt.Error!.Kind);
        Assert.Single(queries.DetailedCalls);
        Assert.Single(packageQueries.HistoryCalls);
        Assert.Empty(receiptCommands.ReceiptCalls);
    }

    [Fact]
    public async Task PreCancelledToken_ThrowsBeforeCallingAnyService()
    {
        var queries = new RecordingInventoryQueries();
        var packageQueries = new RecordingInventoryPackageQueries();
        var receiptCommands = new RecordingInventoryReceiptCommands();
        var actor = new StubActorContext(activeUserId, canMutateDomain: true);
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        var adapter = new InventoryToolAdapter(queries, packageQueries, receiptCommands, actor);

        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            adapter.GetDetailedAsync(new InventoryDetailedQuery(), cts.Token)
        );
        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            adapter.ListPackageHistoryAsync(new InventoryPackageHistoryQuery(packageBId), cts.Token)
        );
        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            adapter.RecordReceiptAsync(
                new InventoryReceiptArguments("Pilsner", 1m, "kg"),
                "key-cancel",
                cts.Token
            )
        );

        Assert.Empty(queries.DetailedCalls);
        Assert.Empty(packageQueries.HistoryCalls);
        Assert.Empty(receiptCommands.ReceiptCalls);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task RecordReceiptAsync_MissingIdempotencyKey_FailsWithoutCallingCommand(
        string? invalidKey
    )
    {
        var queries = new RecordingInventoryQueries();
        var packageQueries = new RecordingInventoryPackageQueries();
        var receiptCommands = new RecordingInventoryReceiptCommands();
        var actor = new StubActorContext(activeUserId, canMutateDomain: true);

        var adapter = new InventoryToolAdapter(queries, packageQueries, receiptCommands, actor);

        var actual = await adapter.RecordReceiptAsync(
            new InventoryReceiptArguments("Pilsner", 1m, "kg"),
            invalidKey!
        );

        Assert.False(actual.IsSuccess);
        Assert.Equal(CommandFailureKind.InvalidRequest, actual.Error!.Kind);
        Assert.Equal(nameof(RecordInventoryReceiptCommand.IdempotencyKey), actual.Error.Field);
        Assert.Empty(receiptCommands.ReceiptCalls);
    }

    [Fact]
    public async Task RecordReceiptAsync_InvalidIdempotencyKey_RejectsEmbeddedNulAndOver256Utf8BytesAfterTrim()
    {
        var invalidKeys = new[]
        {
            "tg:chat-1\0msg-1",
            new string('a', 257),
            new string('ж', 129),
            "  " + new string('ж', 129) + "  ",
        };

        foreach (var invalidKey in invalidKeys)
        {
            var queries = new RecordingInventoryQueries();
            var packageQueries = new RecordingInventoryPackageQueries();
            var receiptCommands = new RecordingInventoryReceiptCommands();
            var actor = new StubActorContext(activeUserId, canMutateDomain: true);
            var adapter = new InventoryToolAdapter(queries, packageQueries, receiptCommands, actor);

            var actual = await adapter.RecordReceiptAsync(
                new InventoryReceiptArguments("Pilsner", 1m, "kg"),
                invalidKey
            );

            Assert.False(actual.IsSuccess);
            Assert.Equal(CommandFailureKind.InvalidRequest, actual.Error!.Kind);
            Assert.Equal(nameof(RecordInventoryReceiptCommand.IdempotencyKey), actual.Error.Field);
            Assert.Empty(receiptCommands.ReceiptCalls);
        }
    }

    [Fact]
    public async Task RecordReceiptAsync_Boundary256Utf8BytesAfterTrim_ForwardsKeyUnchanged()
    {
        var boundaryKeys = new[]
        {
            new string('a', 256),
            new string('ж', 128),
            "  " + new string('ж', 128) + "  ",
        };

        foreach (var key in boundaryKeys)
        {
            var queries = new RecordingInventoryQueries();
            var packageQueries = new RecordingInventoryPackageQueries();
            var receiptCommands = new RecordingInventoryReceiptCommands();
            var actor = new StubActorContext(activeUserId, canMutateDomain: true);
            var expected = CommandResult<RecordInventoryReceiptResult>.Success(
                new RecordInventoryReceiptResult(
                    Guid.Parse("aaaaaaaa-aaaa-4aaa-8aaa-aaaaaaaaaaaa"),
                    Guid.Parse("bbbbbbbb-bbbb-4bbb-8bbb-bbbbbbbbbbbb"),
                    Guid.Parse("cccccccc-cccc-4ccc-8ccc-cccccccccccc"),
                    1000m,
                    "g",
                    new DateTimeOffset(2026, 12, 29, 12, 30, 0, TimeSpan.Zero),
                    false
                )
            );
            receiptCommands.ReceiptHandler = (_, _) => Task.FromResult(expected);
            var adapter = new InventoryToolAdapter(queries, packageQueries, receiptCommands, actor);

            var actual = await adapter.RecordReceiptAsync(
                new InventoryReceiptArguments("Pilsner", 1m, "kg"),
                key
            );

            Assert.Same(expected, actual);
            var call = Assert.Single(receiptCommands.ReceiptCalls);
            Assert.Equal(key, call.Command.IdempotencyKey);
        }
    }

    [Fact]
    public void Constructor_UsesExplicitTypedInterfaceInjection()
    {
        var constructors = typeof(InventoryToolAdapter).GetConstructors();
        var ctor = Assert.Single(constructors);
        var parameterTypes = ctor.GetParameters().Select(p => p.ParameterType).ToArray();

        Assert.Equal(
            [
                typeof(IInventoryQueries),
                typeof(IInventoryPackageQueries),
                typeof(IInventoryReceiptCommands),
                typeof(IApplicationActorContext),
            ],
            parameterTypes
        );

        var queries = new RecordingInventoryQueries();
        var packageQueries = new RecordingInventoryPackageQueries();
        var receiptCommands = new RecordingInventoryReceiptCommands();
        var actor = new StubActorContext(activeUserId, canMutateDomain: true);

        Assert.Throws<ArgumentNullException>(() =>
            new InventoryToolAdapter(null!, packageQueries, receiptCommands, actor)
        );
        Assert.Throws<ArgumentNullException>(() =>
            new InventoryToolAdapter(queries, null!, receiptCommands, actor)
        );
        Assert.Throws<ArgumentNullException>(() =>
            new InventoryToolAdapter(queries, packageQueries, null!, actor)
        );
        Assert.Throws<ArgumentNullException>(() =>
            new InventoryToolAdapter(queries, packageQueries, receiptCommands, null!)
        );
    }
}
