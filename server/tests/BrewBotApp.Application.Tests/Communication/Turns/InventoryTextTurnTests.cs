using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Application.Common.Models.Ingredients;
using BrewBotApp.Application.Common.Queries;
using BrewBotApp.Application.Communication.Tools.Binding;
using BrewBotApp.Application.Communication.Tools.Inventory;
using BrewBotApp.Application.Communication.Turns;
using BrewBotApp.Application.Inventory.Models.Queries;
using BrewBotApp.Application.Inventory.Models.Results;
using BrewBotApp.Application.Tests.Communication.Tools.Inventory;
using Xunit;

namespace BrewBotApp.Application.Tests.Communication.Turns;

public sealed class InventoryTextTurnTests
{
    private static readonly Guid ownerUserId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid otherUserId = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly Guid magnumCanonicalId = Guid.Parse(
        "aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa"
    );
    private static readonly Guid pilsnerCanonicalId = Guid.Parse(
        "bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb"
    );
    private static readonly Guid packageAId = Guid.Parse("cccccccc-cccc-cccc-cccc-cccccccccccc");
    private static readonly Guid packageBId = Guid.Parse("dddddddd-dddd-dddd-dddd-dddddddddddd");

    [Fact]
    public async Task HandleAsync_PreCancelledToken_ThrowsBeforeModelOrTools()
    {
        var harness = CreateHarness(ownerUserId, canMutateDomain: true);
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            harness.Handler.HandleAsync(
                CreateEnvelope(text: "Сколько у меня Magnum?"),
                CreateControls(),
                cts.Token
            )
        );

        Assert.Empty(harness.Model.RecordedCalls);
        Assert.Empty(harness.Queries.DetailedCalls);
        Assert.Empty(harness.PackageQueries.HistoryCalls);
        Assert.Empty(harness.ReceiptCommands.ReceiptCalls);
    }

    [Fact]
    public async Task HandleAsync_EmptyActor_ReturnsAuthenticationRequiredWithoutCalls()
    {
        var harness = CreateHarness(Guid.Empty, canMutateDomain: false);
        var correlationId = Guid.NewGuid();

        var result = await harness.Handler.HandleAsync(
            CreateEnvelope(correlationId: correlationId, text: "Сколько у меня Magnum?"),
            CreateControls()
        );

        Assert.Equal(InventoryTurnOutcome.AuthenticationRequired, result.Outcome);
        Assert.Equal(correlationId, result.CorrelationId);
        Assert.Empty(harness.Model.RecordedCalls);
        Assert.Empty(harness.Queries.DetailedCalls);
        Assert.Empty(result.ProposalTrace);
        Assert.Empty(result.DispatchTrace);
    }

    [Theory]
    [InlineData(false, true, true)]
    [InlineData(true, false, true)]
    [InlineData(true, true, false)]
    public async Task HandleAsync_PermissionDeniedOrOwnerMismatch_RejectsBeforeModelOrTools(
        bool isAllowed,
        bool isActive,
        bool matchesActor
    )
    {
        var harness = CreateHarness(ownerUserId, canMutateDomain: true);
        var envelope = new InventoryVerifiedTurnEnvelope(
            CorrelationId: Guid.NewGuid(),
            ResolvedUserId: matchesActor ? ownerUserId : otherUserId,
            IsIdentityAllowed: isAllowed,
            IsIdentityActive: isActive,
            UpdateKind: InventoryTurnUpdateKind.TextMessage,
            Text: "Сколько у меня Magnum?"
        );

        var result = await harness.Handler.HandleAsync(envelope, CreateControls());

        Assert.Equal(InventoryTurnOutcome.PermissionDenied, result.Outcome);
        Assert.Empty(harness.Model.RecordedCalls);
        Assert.Empty(harness.Queries.DetailedCalls);
        Assert.Empty(harness.PackageQueries.HistoryCalls);
        Assert.Empty(harness.ReceiptCommands.ReceiptCalls);
    }

    [Theory]
    [InlineData(InventoryTurnUpdateKind.Unknown)]
    [InlineData(InventoryTurnUpdateKind.Voice)]
    [InlineData(InventoryTurnUpdateKind.Photo)]
    [InlineData(InventoryTurnUpdateKind.CallbackQuery)]
    public async Task HandleAsync_UnsupportedUpdateKind_RejectsBeforeModelOrTools(
        InventoryTurnUpdateKind kind
    )
    {
        var harness = CreateHarness(ownerUserId, canMutateDomain: true);
        var envelope = CreateEnvelope(updateKind: kind, text: "Hello");

        var result = await harness.Handler.HandleAsync(envelope, CreateControls());

        Assert.Equal(InventoryTurnOutcome.UnsupportedUpdateKind, result.Outcome);
        Assert.Empty(harness.Model.RecordedCalls);
        Assert.Empty(harness.Queries.DetailedCalls);
    }

    [Fact]
    public async Task HandleAsync_MissingCorrelationOrTextOrInvalidControls_RejectsBeforeModelOrTools()
    {
        var harness = CreateHarness(ownerUserId, canMutateDomain: true);

        var noCorrelation = await harness.Handler.HandleAsync(
            CreateEnvelope(correlationId: Guid.Empty, text: "Сколько Magnum?"),
            CreateControls()
        );
        var blankText = await harness.Handler.HandleAsync(
            CreateEnvelope(text: "   "),
            CreateControls()
        );
        var zeroSteps = await harness.Handler.HandleAsync(
            CreateEnvelope(text: "Сколько Magnum?"),
            CreateControls(maxModelSteps: 0)
        );
        var zeroTools = await harness.Handler.HandleAsync(
            CreateEnvelope(text: "Сколько Magnum?"),
            CreateControls(maxToolCalls: 0)
        );
        var zeroBudget = await harness.Handler.HandleAsync(
            CreateEnvelope(text: "Сколько Magnum?"),
            CreateControls(totalTokenBudget: 0)
        );

        Assert.Equal(InventoryTurnOutcome.InvalidRequest, noCorrelation.Outcome);
        Assert.Equal(InventoryTurnOutcome.InvalidRequest, blankText.Outcome);
        Assert.Equal(InventoryTurnOutcome.InvalidRequest, zeroSteps.Outcome);
        Assert.Equal(InventoryTurnOutcome.InvalidRequest, zeroTools.Outcome);
        Assert.Equal(InventoryTurnOutcome.InvalidRequest, zeroBudget.Outcome);
        Assert.Empty(harness.Model.RecordedCalls);
        Assert.Empty(harness.Queries.DetailedCalls);
    }

    [Fact]
    public async Task HandleAsync_ExactStockCommand_BypassesModelAndTokenQuota()
    {
        var harness = CreateHarness(ownerUserId, canMutateDomain: false);
        harness.Model.FallbackHandler = (_, _) =>
            throw new InvalidOperationException("Model is unavailable.");
        var page = CreateDetailedPage(magnumCanonicalId, 230m, "g");
        harness.Queries.DetailedHandler = (_, _) =>
            Task.FromResult(QueryResult<InventoryDetailedPage>.Success(page));

        var correlationId = Guid.NewGuid();
        using var cts = new CancellationTokenSource();
        var controls = new InventoryTurnControls(
            InventoryGroupEnabled: true,
            WritesEnabled: false,
            MutationIdempotencyKey: null,
            MaxModelSteps: 0,
            MaxToolCalls: 0,
            TotalTokenBudget: 0
        );

        var result = await harness.Handler.HandleAsync(
            CreateEnvelope(correlationId: correlationId, text: "/stock"),
            controls,
            cts.Token
        );

        Assert.Equal(InventoryTurnOutcome.StockDetailed, result.Outcome);
        Assert.Equal(correlationId, result.CorrelationId);
        Assert.Same(page, result.DetailedPage);
        Assert.Null(result.ReplyText);
        Assert.Null(result.CommittedReceipt);
        Assert.Equal(0, result.ModelStepsExecuted);
        Assert.Equal(1, result.ToolCallsDispatched);
        Assert.Equal(InventoryTurnTokenTotals.Zero, result.TokenUsage);
        Assert.Empty(harness.Model.RecordedCalls);
        Assert.Empty(result.ProposalTrace);
        var dispatch = Assert.Single(result.DispatchTrace);
        Assert.Equal(correlationId, dispatch.CorrelationId);
        Assert.Equal(1, dispatch.Ordinal);
        Assert.Equal(InventoryTurnTraceTool.InventoryGetDetailed, dispatch.Tool);
        Assert.Equal(InventoryToolDispatchOutcome.Succeeded, dispatch.Outcome);
        var call = Assert.Single(harness.Queries.DetailedCalls);
        Assert.Equal(new InventoryDetailedQuery(), call.Query);
        Assert.Equal(cts.Token, call.Token);
    }

    [Fact]
    public async Task HandleAsync_ExactStockCommand_WhenGroupDisabledOrAdapterFails_ReturnsTypedFailure()
    {
        var harness = CreateHarness(ownerUserId, canMutateDomain: false);
        harness.Model.FallbackHandler = (_, _) =>
            throw new InvalidOperationException("Model should not be called.");

        var denied = await harness.Handler.HandleAsync(
            CreateEnvelope(text: "/stock"),
            CreateControls(inventoryGroupEnabled: false)
        );
        Assert.Equal(InventoryTurnOutcome.PermissionDenied, denied.Outcome);
        Assert.Empty(harness.Queries.DetailedCalls);

        var queryError = new QueryError(QueryFailureKind.PermissionDenied);
        harness.Queries.DetailedHandler = (_, _) =>
            Task.FromResult(QueryResult<InventoryDetailedPage>.Failure(queryError));

        var failed = await harness.Handler.HandleAsync(
            CreateEnvelope(text: "/stock"),
            CreateControls(inventoryGroupEnabled: true)
        );
        Assert.Equal(InventoryTurnOutcome.ApplicationFailed, failed.Outcome);
        Assert.Equal(queryError, failed.QueryError);
        var dispatch = Assert.Single(failed.DispatchTrace);
        Assert.Equal(InventoryToolDispatchOutcome.ApplicationFailed, dispatch.Outcome);
        Assert.Empty(harness.Model.RecordedCalls);
    }

    [Theory]
    [InlineData("/status")]
    [InlineData("/stock extra")]
    [InlineData("/STOCK")]
    [InlineData("/receipt 1kg Pilsner")]
    public async Task HandleAsync_OtherSlashCommands_ReturnsUnsupportedAndNeverRoutesToMutations(
        string commandText
    )
    {
        var harness = CreateHarness(ownerUserId, canMutateDomain: true);
        var result = await harness.Handler.HandleAsync(
            CreateEnvelope(text: commandText),
            CreateControls(writesEnabled: true, mutationIdempotencyKey: "srv-key-1")
        );

        Assert.Equal(InventoryTurnOutcome.UnsupportedCommand, result.Outcome);
        Assert.Empty(harness.Model.RecordedCalls);
        Assert.Empty(harness.Queries.DetailedCalls);
        Assert.Empty(harness.ReceiptCommands.ReceiptCalls);
    }

    [Fact]
    public async Task HandleAsync_DefaultAndFilteredDetailedRead_PreservesFiltersAndReturnsObservation()
    {
        var harness = CreateHarness(ownerUserId, canMutateDomain: false);
        var defaultPage = CreateDetailedPage(magnumCanonicalId, 230m, "g");
        var filteredPage = CreateDetailedPage(magnumCanonicalId, 230m, "g");
        var callIndex = 0;
        harness.Queries.DetailedHandler = (_, _) =>
        {
            callIndex++;
            return Task.FromResult(
                QueryResult<InventoryDetailedPage>.Success(
                    callIndex == 1 ? defaultPage : filteredPage
                )
            );
        };

        harness.Model.EnqueueResult(
            new InventoryTurnModelStepResult(
                Proposal: new InventoryToolCallProposal(
                    "call-1",
                    InventoryToolNames.GetDetailed,
                    "{}"
                ),
                FinalText: null,
                Usage: new InventoryTokenUsage(20, 10, InventoryTokenUsageKind.Actual)
            )
        );
        harness.Model.EnqueueResult(
            new InventoryTurnModelStepResult(
                Proposal: new InventoryToolCallProposal(
                    "call-2",
                    InventoryToolNames.GetDetailed,
                    $$"""{"ingredients":[{"canonicalIngredientId":"{{magnumCanonicalId}}"}]}"""
                ),
                FinalText: null,
                Usage: new InventoryTokenUsage(15, 5, InventoryTokenUsageKind.Estimated)
            )
        );
        harness.Model.EnqueueResult(
            new InventoryTurnModelStepResult(
                Proposal: null,
                FinalText: "У вас 230 g Magnum.",
                Usage: new InventoryTokenUsage(10, 10, InventoryTokenUsageKind.Actual)
            )
        );

        var correlationId = Guid.NewGuid();
        var result = await harness.Handler.HandleAsync(
            CreateEnvelope(correlationId: correlationId, text: "Сколько у меня Magnum?"),
            CreateControls(totalTokenBudget: 200)
        );

        Assert.Equal(InventoryTurnOutcome.TextReply, result.Outcome);
        Assert.Equal("У вас 230 g Magnum.", result.ReplyText);
        Assert.Null(result.CommittedReceipt);
        Assert.Equal(3, result.ModelStepsExecuted);
        Assert.Equal(2, result.ToolCallsDispatched);
        Assert.Equal(50, result.TokenUsage.ActualTokens);
        Assert.Equal(20, result.TokenUsage.EstimatedTokens);
        Assert.Equal(70, result.TokenUsage.TotalTokens);

        Assert.Equal(3, harness.Model.RecordedCalls.Count);
        var step1Request = harness.Model.RecordedCalls[0].Request;
        Assert.Equal(correlationId, step1Request.CorrelationId);
        Assert.Equal(200, step1Request.RemainingTokenBudget);
        Assert.Empty(step1Request.ToolObservations);
        Assert.DoesNotContain(
            step1Request.AvailableTools,
            t => t.Name == InventoryToolNames.RecordReceipt
        );

        var step2Request = harness.Model.RecordedCalls[1].Request;
        Assert.Equal(170, step2Request.RemainingTokenBudget);
        var obs1 = Assert.Single(step2Request.ToolObservations);
        var detailedObs1 = Assert.IsType<InventoryDetailedToolObservation>(obs1);
        Assert.Equal("call-1", detailedObs1.CallId);
        Assert.Same(defaultPage, detailedObs1.Page);

        var step3Request = harness.Model.RecordedCalls[2].Request;
        Assert.Equal(150, step3Request.RemainingTokenBudget);
        Assert.Equal(2, step3Request.ToolObservations.Count);

        Assert.Equal(2, harness.Queries.DetailedCalls.Count);
        Assert.Equal(new InventoryDetailedQuery(), harness.Queries.DetailedCalls[0].Query);
        var filteredQuery = harness.Queries.DetailedCalls[1].Query;
        var ingredientFilter = Assert.Single(filteredQuery.Ingredients!);
        Assert.Equal(magnumCanonicalId, ingredientFilter.CanonicalIngredientId);
        Assert.Equal(2, result.ProposalTrace.Count);
        Assert.Equal(2, result.DispatchTrace.Count);
    }

    [Fact]
    public async Task HandleAsync_SelectedPackageBHistory_PreservesExactPackageId()
    {
        var harness = CreateHarness(ownerUserId, canMutateDomain: false);
        var historyPage = new InventoryPackageHistoryPage(
            PackageId: packageBId,
            Unit: "g",
            Items: [],
            Query: new InventoryPackageHistoryQuery(packageBId),
            TotalRows: 0,
            HasMore: false
        );
        harness.PackageQueries.HistoryHandler = (_, _) =>
            Task.FromResult(QueryResult<InventoryPackageHistoryPage>.Success(historyPage));

        harness.Model.EnqueueResult(
            new InventoryTurnModelStepResult(
                Proposal: new InventoryToolCallProposal(
                    "hist-1",
                    InventoryToolNames.ListPackageHistory,
                    $$"""{"packageId":"{{packageBId}}"}"""
                ),
                FinalText: null,
                Usage: new InventoryTokenUsage(12, 8, InventoryTokenUsageKind.Actual)
            )
        );
        harness.Model.EnqueueResult(
            new InventoryTurnModelStepResult(
                Proposal: null,
                FinalText: "История упаковки B.",
                Usage: new InventoryTokenUsage(10, 5, InventoryTokenUsageKind.Actual)
            )
        );

        var result = await harness.Handler.HandleAsync(
            CreateEnvelope(text: "Покажи историю этой упаковки"),
            CreateControls()
        );

        Assert.Equal(InventoryTurnOutcome.TextReply, result.Outcome);
        var call = Assert.Single(harness.PackageQueries.HistoryCalls);
        Assert.Equal(packageBId, call.Query.PackageId);
        Assert.NotEqual(packageAId, call.Query.PackageId);
        Assert.Same(historyPage, result.PackageHistoryPage);
        var obs = Assert.Single(harness.Model.RecordedCalls[1].Request.ToolObservations);
        var historyObs = Assert.IsType<InventoryPackageHistoryToolObservation>(obs);
        Assert.Same(historyPage, historyObs.Page);
    }

    [Fact]
    public async Task HandleAsync_InaccessiblePackageNotFound_PropagatesTypedFailureWithoutRetry()
    {
        var harness = CreateHarness(ownerUserId, canMutateDomain: false);
        var notFound = new QueryError(QueryFailureKind.NotFound, "PackageId");
        harness.PackageQueries.HistoryHandler = (_, _) =>
            Task.FromResult(QueryResult<InventoryPackageHistoryPage>.Failure(notFound));

        harness.Model.EnqueueResult(
            new InventoryTurnModelStepResult(
                Proposal: new InventoryToolCallProposal(
                    "hist-foreign",
                    InventoryToolNames.ListPackageHistory,
                    $$"""{"packageId":"{{packageAId}}"}"""
                ),
                FinalText: null,
                Usage: new InventoryTokenUsage(10, 5, InventoryTokenUsageKind.Actual)
            )
        );

        var result = await harness.Handler.HandleAsync(
            CreateEnvelope(text: "История чужой упаковки"),
            CreateControls()
        );

        Assert.Equal(InventoryTurnOutcome.ApplicationFailed, result.Outcome);
        Assert.Equal(notFound, result.QueryError);
        Assert.Single(harness.Model.RecordedCalls);
        Assert.Single(harness.PackageQueries.HistoryCalls);
        var dispatch = Assert.Single(result.DispatchTrace);
        Assert.Equal(InventoryToolDispatchOutcome.ApplicationFailed, dispatch.Outcome);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task HandleAsync_SuccessfulReceiptAndReplay_TerminatesImmediatelyWithAuthoritativeResult(
        bool wasReplayed
    )
    {
        var harness = CreateHarness(ownerUserId, canMutateDomain: true);
        var operationId = Guid.NewGuid();
        var receiptResult = new RecordInventoryReceiptResult(
            OperationId: operationId,
            InventoryItemId: Guid.NewGuid(),
            InventoryTransactionId: Guid.NewGuid(),
            ReceivedAmount: 1m,
            Unit: "kg",
            CommittedAt: DateTimeOffset.UtcNow,
            WasReplayed: wasReplayed
        );
        harness.ReceiptCommands.ReceiptHandler = (_, _) =>
            Task.FromResult(CommandResult<RecordInventoryReceiptResult>.Success(receiptResult));

        harness.Model.EnqueueResult(
            new InventoryTurnModelStepResult(
                Proposal: new InventoryToolCallProposal(
                    "rcpt-1",
                    InventoryToolNames.RecordReceipt,
                    $$"""{"originalName":"Pilsner","amount":1,"unit":"kg","canonicalIngredientId":"{{pilsnerCanonicalId}}","ingredientKind":"Malt"}"""
                ),
                FinalText: null,
                Usage: new InventoryTokenUsage(25, 15, InventoryTokenUsageKind.Actual)
            )
        );

        const string serverKey = "srv-idemp-key-unique-42";
        var result = await harness.Handler.HandleAsync(
            CreateEnvelope(text: "Купил 1 кг солода Pilsner"),
            CreateControls(writesEnabled: true, mutationIdempotencyKey: serverKey)
        );

        Assert.Equal(InventoryTurnOutcome.ReceiptCommitted, result.Outcome);
        Assert.Null(result.ReplyText);
        Assert.NotNull(result.CommittedReceipt);
        Assert.Equal(operationId, result.CommittedReceipt.OperationId);
        Assert.Equal(1m, result.CommittedReceipt.ReceivedAmount);
        Assert.Equal("kg", result.CommittedReceipt.Unit);
        Assert.Equal(wasReplayed, result.CommittedReceipt.WasReplayed);
        Assert.Single(harness.Model.RecordedCalls);
        Assert.Contains(
            harness.Model.RecordedCalls[0].Request.AvailableTools,
            t => t.Name == InventoryToolNames.RecordReceipt
        );

        var receiptCall = Assert.Single(harness.ReceiptCommands.ReceiptCalls);
        Assert.Equal(serverKey, receiptCall.Command.IdempotencyKey);
        Assert.Equal("Pilsner", receiptCall.Command.OriginalName);
        Assert.Equal(1m, receiptCall.Command.Amount);
        Assert.Equal("kg", receiptCall.Command.Unit);
        Assert.Equal(pilsnerCanonicalId, receiptCall.Command.CanonicalIngredientId);
    }

    [Fact]
    public async Task HandleAsync_FinalTextWithoutToolCall_IsNotACommittedAction()
    {
        var harness = CreateHarness(ownerUserId, canMutateDomain: true);
        harness.Model.EnqueueResult(
            new InventoryTurnModelStepResult(
                Proposal: null,
                FinalText: "Записал 1 кг Pilsner!",
                Usage: new InventoryTokenUsage(10, 10, InventoryTokenUsageKind.Actual)
            )
        );

        var result = await harness.Handler.HandleAsync(
            CreateEnvelope(text: "Купил 1 кг Pilsner"),
            CreateControls(writesEnabled: true, mutationIdempotencyKey: "srv-key-9")
        );

        Assert.Equal(InventoryTurnOutcome.TextReply, result.Outcome);
        Assert.Equal("Записал 1 кг Pilsner!", result.ReplyText);
        Assert.Null(result.CommittedReceipt);
        Assert.Empty(result.ProposalTrace);
        Assert.Empty(result.DispatchTrace);
        Assert.Empty(harness.ReceiptCommands.ReceiptCalls);
    }

    [Fact]
    public async Task HandleAsync_ReadOnlyWriteProposal_RejectsBeforeDispatch()
    {
        var harness = CreateHarness(ownerUserId, canMutateDomain: true);
        harness.Model.EnqueueResult(
            new InventoryTurnModelStepResult(
                Proposal: new InventoryToolCallProposal(
                    "rcpt-ro",
                    InventoryToolNames.RecordReceipt,
                    $$"""{"originalName":"Pilsner","amount":1,"unit":"kg","canonicalIngredientId":"{{pilsnerCanonicalId}}"}"""
                ),
                FinalText: null,
                Usage: new InventoryTokenUsage(15, 10, InventoryTokenUsageKind.Actual)
            )
        );

        var result = await harness.Handler.HandleAsync(
            CreateEnvelope(text: "Купил 1 кг Pilsner"),
            CreateControls(writesEnabled: false, mutationIdempotencyKey: "srv-key-ro")
        );

        Assert.Equal(InventoryTurnOutcome.ProposalRejected, result.Outcome);
        Assert.Equal(InventoryToolBindingErrorCode.ToolNotAvailable, result.BindingErrorCode);
        Assert.Null(result.CommittedReceipt);
        Assert.Empty(harness.ReceiptCommands.ReceiptCalls);
        Assert.Empty(result.DispatchTrace);
        var proposal = Assert.Single(result.ProposalTrace);
        Assert.Equal(InventoryTurnTraceTool.InventoryRecordReceipt, proposal.Tool);
        Assert.Equal(InventoryToolProposalOutcome.RejectedToolNotAvailable, proposal.Outcome);
        Assert.DoesNotContain(
            harness.Model.RecordedCalls[0].Request.AvailableTools,
            t => t.Name == InventoryToolNames.RecordReceipt
        );
    }

    [Fact]
    public async Task HandleAsync_ForgedIdempotencyKeyInArguments_RejectsBeforeDispatchWithoutLeakingKey()
    {
        var harness = CreateHarness(ownerUserId, canMutateDomain: true);
        harness.Model.EnqueueResult(
            new InventoryTurnModelStepResult(
                Proposal: new InventoryToolCallProposal(
                    "rcpt-forged",
                    InventoryToolNames.RecordReceipt,
                    $$"""{"originalName":"Pilsner","amount":1,"unit":"kg","canonicalIngredientId":"{{pilsnerCanonicalId}}","idempotencyKey":"forged-key-secret"}"""
                ),
                FinalText: null,
                Usage: new InventoryTokenUsage(15, 10, InventoryTokenUsageKind.Actual)
            )
        );

        var result = await harness.Handler.HandleAsync(
            CreateEnvelope(text: "Купил 1 кг Pilsner"),
            CreateControls(writesEnabled: true, mutationIdempotencyKey: "srv-key-real")
        );

        Assert.Equal(InventoryTurnOutcome.ProposalRejected, result.Outcome);
        Assert.Equal(InventoryToolBindingErrorCode.UnknownProperty, result.BindingErrorCode);
        Assert.Empty(harness.ReceiptCommands.ReceiptCalls);
        Assert.Empty(result.DispatchTrace);
        var proposal = Assert.Single(result.ProposalTrace);
        Assert.Equal(InventoryToolProposalOutcome.RejectedInvalidArguments, proposal.Outcome);
    }

    [Fact]
    public async Task HandleAsync_LoopingZeroCostModel_BoundedByMaxToolCallsAndPreservesLastRead()
    {
        var harness = CreateHarness(ownerUserId, canMutateDomain: false);
        var page1 = CreateDetailedPage(magnumCanonicalId, 100m, "g");
        var page2 = CreateDetailedPage(magnumCanonicalId, 230m, "g");
        var dispatchCount = 0;
        harness.Queries.DetailedHandler = (_, _) =>
        {
            dispatchCount++;
            return Task.FromResult(
                QueryResult<InventoryDetailedPage>.Success(dispatchCount == 1 ? page1 : page2)
            );
        };

        var step = 0;
        harness.Model.FallbackHandler = (_, _) =>
        {
            step++;
            return Task.FromResult(
                new InventoryTurnModelStepResult(
                    Proposal: new InventoryToolCallProposal(
                        $"loop-{step}",
                        InventoryToolNames.GetDetailed,
                        "{}"
                    ),
                    FinalText: null,
                    Usage: new InventoryTokenUsage(0, 0, InventoryTokenUsageKind.Estimated)
                )
            );
        };

        var result = await harness.Handler.HandleAsync(
            CreateEnvelope(text: "Сколько Magnum?"),
            CreateControls(maxModelSteps: 10, maxToolCalls: 2, totalTokenBudget: 100)
        );

        Assert.Equal(InventoryTurnOutcome.IterationLimitExceeded, result.Outcome);
        Assert.Equal(3, result.ModelStepsExecuted);
        Assert.Equal(2, result.ToolCallsDispatched);
        Assert.Equal(2, harness.Queries.DetailedCalls.Count);
        Assert.Same(page2, result.DetailedPage);
        Assert.Equal(
            InventoryToolProposalOutcome.RejectedToolAllowanceExhausted,
            result.ProposalTrace[2].Outcome
        );
    }

    [Fact]
    public async Task HandleAsync_BudgetExhaustedAfterRead_PreservesLastReadAndSkipsNextModelCall()
    {
        var harness = CreateHarness(ownerUserId, canMutateDomain: false);
        var page = CreateDetailedPage(magnumCanonicalId, 230m, "g");
        harness.Queries.DetailedHandler = (_, _) =>
            Task.FromResult(QueryResult<InventoryDetailedPage>.Success(page));

        harness.Model.EnqueueResult(
            new InventoryTurnModelStepResult(
                Proposal: new InventoryToolCallProposal(
                    "call-exact",
                    InventoryToolNames.GetDetailed,
                    "{}"
                ),
                FinalText: null,
                Usage: new InventoryTokenUsage(30, 20, InventoryTokenUsageKind.Actual)
            )
        );

        var result = await harness.Handler.HandleAsync(
            CreateEnvelope(text: "Сколько Magnum?"),
            CreateControls(totalTokenBudget: 50)
        );

        Assert.Equal(InventoryTurnOutcome.TokenBudgetExhausted, result.Outcome);
        Assert.Same(page, result.DetailedPage);
        Assert.Single(harness.Model.RecordedCalls);
        Assert.Single(harness.Queries.DetailedCalls);
        Assert.Equal(50, result.TokenUsage.ActualTokens);
        Assert.Equal(0, result.TokenUsage.EstimatedTokens);
    }

    [Fact]
    public async Task HandleAsync_OverspendAndIntegerOverflow_BlocksToolDispatchSafely()
    {
        var harness = CreateHarness(ownerUserId, canMutateDomain: false);
        harness.Model.EnqueueResult(
            new InventoryTurnModelStepResult(
                Proposal: new InventoryToolCallProposal(
                    "call-over",
                    InventoryToolNames.GetDetailed,
                    "{}"
                ),
                FinalText: null,
                Usage: new InventoryTokenUsage(
                    int.MaxValue,
                    int.MaxValue,
                    InventoryTokenUsageKind.Actual
                )
            )
        );

        var result = await harness.Handler.HandleAsync(
            CreateEnvelope(text: "Сколько Magnum?"),
            CreateControls(totalTokenBudget: 100)
        );

        Assert.Equal(InventoryTurnOutcome.TokenBudgetExhausted, result.Outcome);
        Assert.Equal(2L * int.MaxValue, result.TokenUsage.ActualTokens);
        Assert.Empty(harness.Queries.DetailedCalls);
        Assert.Empty(result.DispatchTrace);
        var proposal = Assert.Single(result.ProposalTrace);
        Assert.Equal(InventoryToolProposalOutcome.RejectedBudgetExceeded, proposal.Outcome);
    }

    [Fact]
    public async Task HandleAsync_DuplicateCallId_RejectsSecondProposalBeforeDispatch()
    {
        var harness = CreateHarness(ownerUserId, canMutateDomain: false);
        var page = CreateDetailedPage(magnumCanonicalId, 230m, "g");
        harness.Queries.DetailedHandler = (_, _) =>
            Task.FromResult(QueryResult<InventoryDetailedPage>.Success(page));

        harness.Model.EnqueueResult(
            new InventoryTurnModelStepResult(
                Proposal: new InventoryToolCallProposal(
                    "dup-1",
                    InventoryToolNames.GetDetailed,
                    "{}"
                ),
                FinalText: null,
                Usage: new InventoryTokenUsage(10, 5, InventoryTokenUsageKind.Actual)
            )
        );
        harness.Model.EnqueueResult(
            new InventoryTurnModelStepResult(
                Proposal: new InventoryToolCallProposal(
                    " dup-1 ",
                    InventoryToolNames.GetDetailed,
                    "{}"
                ),
                FinalText: null,
                Usage: new InventoryTokenUsage(10, 5, InventoryTokenUsageKind.Actual)
            )
        );

        var result = await harness.Handler.HandleAsync(
            CreateEnvelope(text: "Сколько Magnum?"),
            CreateControls()
        );

        Assert.Equal(InventoryTurnOutcome.ProposalRejected, result.Outcome);
        Assert.Single(harness.Queries.DetailedCalls);
        Assert.Single(result.DispatchTrace);
        Assert.Equal(2, result.ProposalTrace.Count);
        Assert.Equal(InventoryToolProposalOutcome.Accepted, result.ProposalTrace[0].Outcome);
        Assert.Equal(
            InventoryToolProposalOutcome.RejectedDuplicateCallId,
            result.ProposalTrace[1].Outcome
        );
    }

    [Fact]
    public async Task HandleAsync_CancellationBetweenProposalAndService_ThrowsWithoutDispatch()
    {
        var harness = CreateHarness(ownerUserId, canMutateDomain: true);
        using var cts = new CancellationTokenSource();

        harness.Model.EnqueueStep(
            (_, _) =>
            {
                cts.Cancel();
                return Task.FromResult(
                    new InventoryTurnModelStepResult(
                        Proposal: new InventoryToolCallProposal(
                            "cancel-1",
                            InventoryToolNames.RecordReceipt,
                            $$"""{"originalName":"Pilsner","amount":1,"unit":"kg","canonicalIngredientId":"{{pilsnerCanonicalId}}"}"""
                        ),
                        FinalText: null,
                        Usage: new InventoryTokenUsage(10, 5, InventoryTokenUsageKind.Actual)
                    )
                );
            }
        );

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            harness.Handler.HandleAsync(
                CreateEnvelope(text: "Купил 1 кг Pilsner"),
                CreateControls(writesEnabled: true, mutationIdempotencyKey: "srv-key-cancel"),
                cts.Token
            )
        );

        Assert.Single(harness.Model.RecordedCalls);
        Assert.Empty(harness.ReceiptCommands.ReceiptCalls);
    }

    [Fact]
    public async Task HandleAsync_PrivacyAndCrossTurnIsolation_HidesSecretsAndResetsPerTurnState()
    {
        var harness = CreateHarness(ownerUserId, canMutateDomain: true);
        const string secretText = "SECRET_USER_TEXT_123";
        const string secretTool = "evil_secret_tool_456";
        const string secretCallId = "secret_call_id_789";
        const string secretKey = "srv_secret_key_000";

        harness.Model.EnqueueResult(
            new InventoryTurnModelStepResult(
                Proposal: new InventoryToolCallProposal(
                    secretCallId,
                    secretTool,
                    """{"secret":"value"}"""
                ),
                FinalText: null,
                Usage: new InventoryTokenUsage(10, 5, InventoryTokenUsageKind.Actual)
            )
        );

        var turn1 = await harness.Handler.HandleAsync(
            CreateEnvelope(text: secretText),
            CreateControls(writesEnabled: true, mutationIdempotencyKey: secretKey)
        );

        Assert.Equal(InventoryTurnOutcome.ProposalRejected, turn1.Outcome);
        var proposal = Assert.Single(turn1.ProposalTrace);
        Assert.Equal(InventoryTurnTraceTool.Unknown, proposal.Tool);
        var diagnosticsText = turn1.ToString();
        Assert.DoesNotContain(secretText, diagnosticsText, StringComparison.Ordinal);
        Assert.DoesNotContain(secretTool, diagnosticsText, StringComparison.Ordinal);
        Assert.DoesNotContain(secretCallId, diagnosticsText, StringComparison.Ordinal);
        Assert.DoesNotContain(secretKey, diagnosticsText, StringComparison.Ordinal);

        // Turn 2 on the same handler instance must not inherit observations, call IDs, or token totals.
        var page = CreateDetailedPage(magnumCanonicalId, 230m, "g");
        harness.Queries.DetailedHandler = (_, _) =>
            Task.FromResult(QueryResult<InventoryDetailedPage>.Success(page));
        harness.Model.EnqueueResult(
            new InventoryTurnModelStepResult(
                Proposal: new InventoryToolCallProposal(
                    secretCallId,
                    InventoryToolNames.GetDetailed,
                    "{}"
                ),
                FinalText: null,
                Usage: new InventoryTokenUsage(7, 3, InventoryTokenUsageKind.Actual)
            )
        );
        harness.Model.EnqueueResult(
            new InventoryTurnModelStepResult(
                Proposal: null,
                FinalText: "Готово.",
                Usage: new InventoryTokenUsage(5, 5, InventoryTokenUsageKind.Actual)
            )
        );

        var turn2 = await harness.Handler.HandleAsync(
            CreateEnvelope(text: "Новый ход"),
            CreateControls(totalTokenBudget: 100)
        );

        Assert.Equal(InventoryTurnOutcome.TextReply, turn2.Outcome);
        Assert.Empty(harness.Model.RecordedCalls[1].Request.ToolObservations);
        Assert.Equal(100, harness.Model.RecordedCalls[1].Request.RemainingTokenBudget);
        Assert.Equal(20, turn2.TokenUsage.ActualTokens);
        Assert.Single(turn2.ProposalTrace);
        Assert.Single(turn2.DispatchTrace);
    }

    [Fact]
    public async Task HandleAsync_BlankCallId_RejectsBeforeDispatch()
    {
        var harness = CreateHarness(ownerUserId, canMutateDomain: false);
        harness.Model.EnqueueResult(
            new InventoryTurnModelStepResult(
                Proposal: new InventoryToolCallProposal(
                    "   ",
                    InventoryToolNames.GetDetailed,
                    "{}"
                ),
                FinalText: null,
                Usage: new InventoryTokenUsage(10, 5, InventoryTokenUsageKind.Actual)
            )
        );

        var result = await harness.Handler.HandleAsync(
            CreateEnvelope(text: "Сколько Magnum?"),
            CreateControls()
        );

        Assert.Equal(InventoryTurnOutcome.ProposalRejected, result.Outcome);
        Assert.Empty(harness.Queries.DetailedCalls);
        Assert.Empty(result.DispatchTrace);
        var proposal = Assert.Single(result.ProposalTrace);
        Assert.Equal(InventoryToolProposalOutcome.RejectedInvalidCallId, proposal.Outcome);
    }

    [Fact]
    public async Task HandleAsync_ModelThrowsOrReturnsInvalidUsage_ReturnsModelFailedWithoutLeakingOrDispatching()
    {
        var harness = CreateHarness(ownerUserId, canMutateDomain: true);
        const string secretBody = "SECRET_PROVIDER_EXCEPTION_BODY";
        harness.Model.EnqueueStep((_, _) => throw new InvalidOperationException(secretBody));

        var failed = await harness.Handler.HandleAsync(
            CreateEnvelope(text: "Сколько Magnum?"),
            CreateControls(writesEnabled: true, mutationIdempotencyKey: "srv-key-err")
        );

        Assert.Equal(InventoryTurnOutcome.ModelFailed, failed.Outcome);
        Assert.Empty(harness.Queries.DetailedCalls);
        Assert.Empty(harness.ReceiptCommands.ReceiptCalls);
        Assert.DoesNotContain(secretBody, failed.ToString(), StringComparison.Ordinal);

        harness.Model.EnqueueResult(
            new InventoryTurnModelStepResult(
                Proposal: new InventoryToolCallProposal("c1", InventoryToolNames.GetDetailed, "{}"),
                FinalText: null,
                Usage: new InventoryTokenUsage(-1, 5, InventoryTokenUsageKind.Actual)
            )
        );

        var invalidUsage = await harness.Handler.HandleAsync(
            CreateEnvelope(text: "Сколько Magnum?"),
            CreateControls()
        );

        Assert.Equal(InventoryTurnOutcome.ModelFailed, invalidUsage.Outcome);
        Assert.Empty(harness.Queries.DetailedCalls);
        var proposal = Assert.Single(invalidUsage.ProposalTrace);
        Assert.Equal(InventoryToolProposalOutcome.RejectedInvalidUsage, proposal.Outcome);
    }

    [Fact]
    public async Task HandleAsync_ReceiptApplicationFailure_PropagatesTypedErrorWithoutFalseSuccess()
    {
        var harness = CreateHarness(ownerUserId, canMutateDomain: true);
        var commandError = new CommandError(CommandFailureKind.InvalidRequest, "Amount");
        harness.ReceiptCommands.ReceiptHandler = (_, _) =>
            Task.FromResult(CommandResult<RecordInventoryReceiptResult>.Failure(commandError));

        harness.Model.EnqueueResult(
            new InventoryTurnModelStepResult(
                Proposal: new InventoryToolCallProposal(
                    "rcpt-fail",
                    InventoryToolNames.RecordReceipt,
                    $$"""{"originalName":"Pilsner","amount":1,"unit":"kg","canonicalIngredientId":"{{pilsnerCanonicalId}}"}"""
                ),
                FinalText: null,
                Usage: new InventoryTokenUsage(15, 10, InventoryTokenUsageKind.Actual)
            )
        );

        var result = await harness.Handler.HandleAsync(
            CreateEnvelope(text: "Купил 1 кг Pilsner"),
            CreateControls(writesEnabled: true, mutationIdempotencyKey: "srv-key-fail")
        );

        Assert.Equal(InventoryTurnOutcome.ApplicationFailed, result.Outcome);
        Assert.Equal(commandError, result.CommandError);
        Assert.Null(result.CommittedReceipt);
        Assert.Single(harness.Model.RecordedCalls);
        var dispatch = Assert.Single(result.DispatchTrace);
        Assert.Equal(InventoryToolDispatchOutcome.ApplicationFailed, dispatch.Outcome);
    }

    [Theory]
    [InlineData(false, "srv-key-valid")]
    [InlineData(true, null)]
    [InlineData(true, "   ")]
    [InlineData(true, "bad\0key")]
    public async Task HandleAsync_MissingMutateRightOrUnusableKey_HidesAndBlocksMutationTool(
        bool canMutateDomain,
        string? serverKey
    )
    {
        var harness = CreateHarness(ownerUserId, canMutateDomain: canMutateDomain);
        harness.Model.EnqueueResult(
            new InventoryTurnModelStepResult(
                Proposal: new InventoryToolCallProposal(
                    "rcpt-no-key",
                    InventoryToolNames.RecordReceipt,
                    $$"""{"originalName":"Pilsner","amount":1,"unit":"kg","canonicalIngredientId":"{{pilsnerCanonicalId}}"}"""
                ),
                FinalText: null,
                Usage: new InventoryTokenUsage(10, 5, InventoryTokenUsageKind.Actual)
            )
        );

        var result = await harness.Handler.HandleAsync(
            CreateEnvelope(text: "Купил 1 кг Pilsner"),
            CreateControls(writesEnabled: true, mutationIdempotencyKey: serverKey)
        );

        Assert.Equal(InventoryTurnOutcome.ProposalRejected, result.Outcome);
        Assert.Equal(InventoryToolBindingErrorCode.ToolNotAvailable, result.BindingErrorCode);
        Assert.Empty(harness.ReceiptCommands.ReceiptCalls);
        Assert.DoesNotContain(
            harness.Model.RecordedCalls[0].Request.AvailableTools,
            t => t.Name == InventoryToolNames.RecordReceipt
        );
    }

    [Fact]
    public async Task HandleAsync_MaxModelStepsReachedAfterRead_PreservesLastRead()
    {
        var harness = CreateHarness(ownerUserId, canMutateDomain: false);
        var page = CreateDetailedPage(magnumCanonicalId, 230m, "g");
        harness.Queries.DetailedHandler = (_, _) =>
            Task.FromResult(QueryResult<InventoryDetailedPage>.Success(page));

        harness.Model.EnqueueResult(
            new InventoryTurnModelStepResult(
                Proposal: new InventoryToolCallProposal(
                    "step-1",
                    InventoryToolNames.GetDetailed,
                    "{}"
                ),
                FinalText: null,
                Usage: new InventoryTokenUsage(10, 5, InventoryTokenUsageKind.Actual)
            )
        );

        var result = await harness.Handler.HandleAsync(
            CreateEnvelope(text: "Сколько Magnum?"),
            CreateControls(maxModelSteps: 1, maxToolCalls: 5, totalTokenBudget: 100)
        );

        Assert.Equal(InventoryTurnOutcome.IterationLimitExceeded, result.Outcome);
        Assert.Equal(1, result.ModelStepsExecuted);
        Assert.Equal(1, result.ToolCallsDispatched);
        Assert.Same(page, result.DetailedPage);
        Assert.Single(harness.Model.RecordedCalls);
    }

    [Fact]
    public async Task HandleAsync_MalformedStepWithBothProposalAndFinalText_ReturnsModelFailedWithSafeProposalTrace()
    {
        var harness = CreateHarness(ownerUserId, canMutateDomain: true);
        const string secretCallId = "secret-malformed-call-id";
        const string secretReply = "SECRET_UNTRUSTED_FINAL_TEXT";
        const string secretKey = "srv-secret-key-malformed";
        var correlationId = Guid.NewGuid();

        harness.Model.EnqueueResult(
            new InventoryTurnModelStepResult(
                Proposal: new InventoryToolCallProposal(
                    secretCallId,
                    InventoryToolNames.RecordReceipt,
                    $$"""{"originalName":"Pilsner","amount":1,"unit":"kg","canonicalIngredientId":"{{pilsnerCanonicalId}}"}"""
                ),
                FinalText: secretReply,
                Usage: new InventoryTokenUsage(15, 10, InventoryTokenUsageKind.Actual)
            )
        );

        var result = await harness.Handler.HandleAsync(
            CreateEnvelope(correlationId: correlationId, text: "Купил 1 кг Pilsner"),
            CreateControls(writesEnabled: true, mutationIdempotencyKey: secretKey)
        );

        Assert.Equal(InventoryTurnOutcome.ModelFailed, result.Outcome);
        Assert.Equal(correlationId, result.CorrelationId);
        Assert.Null(result.ReplyText);
        Assert.Null(result.CommittedReceipt);
        Assert.Equal(1, result.ModelStepsExecuted);
        Assert.Equal(0, result.ToolCallsDispatched);
        Assert.Equal(25, result.TokenUsage.ActualTokens);
        Assert.Equal(0, result.TokenUsage.EstimatedTokens);
        Assert.Empty(result.DispatchTrace);
        Assert.Empty(harness.ReceiptCommands.ReceiptCalls);
        Assert.Empty(harness.Queries.DetailedCalls);
        Assert.Empty(harness.PackageQueries.HistoryCalls);

        var proposal = Assert.Single(result.ProposalTrace);
        Assert.Equal(correlationId, proposal.CorrelationId);
        Assert.Equal(1, proposal.Ordinal);
        Assert.Equal(InventoryTurnTraceTool.InventoryRecordReceipt, proposal.Tool);
        Assert.Equal(InventoryToolProposalOutcome.RejectedMalformedProposal, proposal.Outcome);

        var diagnosticsText = result.ToString();
        Assert.DoesNotContain(secretCallId, diagnosticsText, StringComparison.Ordinal);
        Assert.DoesNotContain(secretReply, diagnosticsText, StringComparison.Ordinal);
        Assert.DoesNotContain(secretKey, diagnosticsText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task HandleAsync_MalformedStepWithNeitherProposalNorFinalText_ReturnsModelFailedWithoutProposalTrace()
    {
        var harness = CreateHarness(ownerUserId, canMutateDomain: true);
        harness.Model.EnqueueResult(
            new InventoryTurnModelStepResult(
                Proposal: null,
                FinalText: "   ",
                Usage: new InventoryTokenUsage(12, 8, InventoryTokenUsageKind.Estimated)
            )
        );

        var result = await harness.Handler.HandleAsync(
            CreateEnvelope(text: "Сколько Magnum?"),
            CreateControls(writesEnabled: true, mutationIdempotencyKey: "srv-key-empty-step")
        );

        Assert.Equal(InventoryTurnOutcome.ModelFailed, result.Outcome);
        Assert.Null(result.ReplyText);
        Assert.Null(result.CommittedReceipt);
        Assert.Equal(1, result.ModelStepsExecuted);
        Assert.Equal(0, result.ToolCallsDispatched);
        Assert.Equal(0, result.TokenUsage.ActualTokens);
        Assert.Equal(20, result.TokenUsage.EstimatedTokens);
        Assert.Empty(result.ProposalTrace);
        Assert.Empty(result.DispatchTrace);
        Assert.Empty(harness.Queries.DetailedCalls);
        Assert.Empty(harness.ReceiptCommands.ReceiptCalls);
    }

    [Fact]
    public async Task HandleAsync_CancellationDuringModelReturningTerminalText_ThrowsOperationCanceledException()
    {
        var harness = CreateHarness(ownerUserId, canMutateDomain: false);
        using var cts = new CancellationTokenSource();

        harness.Model.EnqueueStep(
            (_, _) =>
            {
                cts.Cancel();
                return Task.FromResult(
                    new InventoryTurnModelStepResult(
                        Proposal: null,
                        FinalText: "У вас 230 g Magnum.",
                        Usage: new InventoryTokenUsage(10, 5, InventoryTokenUsageKind.Actual)
                    )
                );
            }
        );

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            harness.Handler.HandleAsync(
                CreateEnvelope(text: "Сколько Magnum?"),
                CreateControls(),
                cts.Token
            )
        );

        Assert.Single(harness.Model.RecordedCalls);
        Assert.Empty(harness.Queries.DetailedCalls);
    }

    [Fact]
    public async Task HandleAsync_LateCancellationDuringReceiptCommit_PreservesCommittedReceipt()
    {
        var harness = CreateHarness(ownerUserId, canMutateDomain: true);
        using var cts = new CancellationTokenSource();
        var operationId = Guid.NewGuid();
        var receiptResult = new RecordInventoryReceiptResult(
            OperationId: operationId,
            InventoryItemId: Guid.NewGuid(),
            InventoryTransactionId: Guid.NewGuid(),
            ReceivedAmount: 1m,
            Unit: "kg",
            CommittedAt: DateTimeOffset.UtcNow,
            WasReplayed: false
        );
        harness.ReceiptCommands.ReceiptHandler = (_, _) =>
        {
            cts.Cancel();
            return Task.FromResult(
                CommandResult<RecordInventoryReceiptResult>.Success(receiptResult)
            );
        };

        harness.Model.EnqueueResult(
            new InventoryTurnModelStepResult(
                Proposal: new InventoryToolCallProposal(
                    "rcpt-late-cancel",
                    InventoryToolNames.RecordReceipt,
                    $$"""{"originalName":"Pilsner","amount":1,"unit":"kg","canonicalIngredientId":"{{pilsnerCanonicalId}}"}"""
                ),
                FinalText: null,
                Usage: new InventoryTokenUsage(15, 10, InventoryTokenUsageKind.Actual)
            )
        );

        var result = await harness.Handler.HandleAsync(
            CreateEnvelope(text: "Купил 1 кг Pilsner"),
            CreateControls(writesEnabled: true, mutationIdempotencyKey: "srv-key-late-cancel"),
            cts.Token
        );

        Assert.Equal(InventoryTurnOutcome.ReceiptCommitted, result.Outcome);
        Assert.Same(receiptResult, result.CommittedReceipt);
        Assert.Equal(operationId, result.CommittedReceipt!.OperationId);
        Assert.Equal(1, result.ToolCallsDispatched);
        var proposal = Assert.Single(result.ProposalTrace);
        Assert.Equal(InventoryToolProposalOutcome.Accepted, proposal.Outcome);
        var dispatch = Assert.Single(result.DispatchTrace);
        Assert.Equal(InventoryTurnTraceTool.InventoryRecordReceipt, dispatch.Tool);
        Assert.Equal(InventoryToolDispatchOutcome.Succeeded, dispatch.Outcome);
    }

    private static TurnTestHarness CreateHarness(Guid userId, bool canMutateDomain)
    {
        var actorContext = new StubActorContext(userId, canMutateDomain);
        var queries = new RecordingInventoryQueries();
        var packageQueries = new RecordingInventoryPackageQueries();
        var receiptCommands = new RecordingInventoryReceiptCommands();
        var binder = new InventoryToolBinder();
        var adapter = new InventoryToolAdapter(
            queries,
            packageQueries,
            receiptCommands,
            actorContext
        );
        var canonicalQueries = new RecordingCanonicalIngredientQueries();
        var model = new ScriptedInventoryTurnModel();
        var handler = new InventoryTextTurnHandler(
            actorContext,
            binder,
            adapter,
            canonicalQueries,
            model
        );
        return new TurnTestHarness(handler, queries, packageQueries, receiptCommands, model);
    }

    private static InventoryVerifiedTurnEnvelope CreateEnvelope(
        Guid? correlationId = null,
        Guid? resolvedUserId = null,
        bool isAllowed = true,
        bool isActive = true,
        InventoryTurnUpdateKind updateKind = InventoryTurnUpdateKind.TextMessage,
        string? text = "Сколько у меня Magnum?"
    ) =>
        new(
            CorrelationId: correlationId ?? Guid.NewGuid(),
            ResolvedUserId: resolvedUserId ?? ownerUserId,
            IsIdentityAllowed: isAllowed,
            IsIdentityActive: isActive,
            UpdateKind: updateKind,
            Text: text
        );

    private static InventoryTurnControls CreateControls(
        bool inventoryGroupEnabled = true,
        bool writesEnabled = false,
        string? mutationIdempotencyKey = null,
        int maxModelSteps = 5,
        int maxToolCalls = 5,
        int totalTokenBudget = 500
    ) =>
        new(
            InventoryGroupEnabled: inventoryGroupEnabled,
            WritesEnabled: writesEnabled,
            MutationIdempotencyKey: mutationIdempotencyKey,
            MaxModelSteps: maxModelSteps,
            MaxToolCalls: maxToolCalls,
            TotalTokenBudget: totalTokenBudget
        );

    private static InventoryDetailedPage CreateDetailedPage(
        Guid canonicalIngredientId,
        decimal amount,
        string unit
    ) =>
        new(
            Items:
            [
                new InventoryIngredientBalance(
                    Ingredient: new IngredientIdentity(
                        CanonicalIngredientId: canonicalIngredientId
                    ),
                    InventoryItemId: null,
                    Name: "Magnum",
                    Unit: unit,
                    Amount: amount,
                    PackageCount: 1
                ),
            ],
            Query: new InventoryDetailedQuery(),
            TotalRows: 1,
            HasMore: false
        );

    private sealed record TurnTestHarness(
        InventoryTextTurnHandler Handler,
        RecordingInventoryQueries Queries,
        RecordingInventoryPackageQueries PackageQueries,
        RecordingInventoryReceiptCommands ReceiptCommands,
        ScriptedInventoryTurnModel Model
    );
}
