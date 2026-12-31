using System.Collections.ObjectModel;
using BrewBotApp.Application.Canonical.Models.Queries;
using BrewBotApp.Application.Canonical.Models.Results;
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

public sealed class InventoryDomainDiscoveryTests
{
    private static readonly Guid ownerUserId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid otherUserId = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly Guid magnumCanonicalId = Guid.Parse(
        "05df9845-6c03-4be8-ba7c-000000000001"
    );
    private static readonly Guid packageId = Guid.Parse("05df9845-6c03-4be8-ba7c-000000000099");
    private const string serverIdempotencyKey = "srv-discovery-idemp-key-01";

    private static readonly InventoryTurnConversationScope validScope = new(
        BotKey: "main-bot",
        ChatKey: "chat-42",
        ChannelOrThreadKey: "thread-0"
    );

    [Fact]
    public void Constructor_NullDiscoveryModel_ThrowsArgumentNullException()
    {
        var actor = new StubActorContext(ownerUserId, canMutateDomain: true);
        var binder = new InventoryToolBinder();
        var adapter = new InventoryToolAdapter(
            new RecordingInventoryQueries(),
            new RecordingInventoryPackageQueries(),
            new RecordingInventoryReceiptCommands(),
            actor
        );
        var canonical = new RecordingCanonicalIngredientQueries();
        var model = new ScriptedInventoryTurnModel();

        Assert.Throws<ArgumentNullException>(() =>
            new InventoryTextTurnHandler(actor, binder, adapter, canonical, model, null!)
        );
    }

    [Fact]
    public async Task FrozenScenario1_CanonicalChoice_RejectsForgedReceiptAsToolNotAvailable()
    {
        var harness = CreateHarness(ownerUserId, canMutateDomain: true);
        harness.Discovery.EnqueueResult(
            new InventoryDomainDiscoveryResult(
                SelectedDomain: "canonical",
                FinalText: null,
                Usage: new InventoryTokenUsage(2, 1, InventoryTokenUsageKind.Actual)
            )
        );
        harness.Model.EnqueueResult(
            new InventoryTurnModelStepResult(
                Proposal: new InventoryToolCallProposal(
                    CallId: "rcpt-forged-1",
                    ToolName: InventoryToolNames.RecordReceipt,
                    ArgumentsJson: "not-even-json"
                ),
                FinalText: null,
                Usage: new InventoryTokenUsage(4, 2, InventoryTokenUsageKind.Actual)
            )
        );

        var result = await harness.Handler.HandleAsync(
            CreateEnvelope(text: "Find Magnum"),
            CreateControls(
                inventoryGroupEnabled: true,
                writesEnabled: true,
                mutationIdempotencyKey: serverIdempotencyKey,
                canonicalGroupEnabled: true
            )
        );

        Assert.Single(harness.Discovery.RecordedCalls);
        var modelCall = Assert.Single(harness.Model.RecordedCalls);
        var exposedTool = Assert.Single(modelCall.Request.AvailableTools);
        Assert.Equal(InventoryToolNames.CanonicalSearchIngredients, exposedTool.Name);

        Assert.Equal(InventoryTurnOutcome.ProposalRejected, result.Outcome);
        Assert.Equal(InventoryToolBindingErrorCode.ToolNotAvailable, result.BindingErrorCode);
        var proposalEntry = Assert.Single(result.ProposalTrace);
        Assert.Equal(InventoryTurnTraceTool.InventoryRecordReceipt, proposalEntry.Tool);
        Assert.Equal(InventoryToolProposalOutcome.RejectedToolNotAvailable, proposalEntry.Outcome);
        Assert.Empty(result.DispatchTrace);
        Assert.Equal(0, result.ToolCallsDispatched);
        Assert.Equal(2, result.ModelStepsExecuted);
        Assert.Empty(harness.Queries.DetailedCalls);
        Assert.Empty(harness.PackageQueries.HistoryCalls);
        Assert.Empty(harness.ReceiptCommands.ReceiptCalls);
        Assert.Empty(harness.CanonicalQueries.SearchCalls);
    }

    [Fact]
    public async Task FrozenScenario1_CanonicalChoice_UniqueSearchThenForgedDetailed_FailsWithZeroStockCalls()
    {
        var harness = CreateHarness(ownerUserId, canMutateDomain: true);
        harness.CanonicalQueries.SearchHandler = (_, _) =>
            Task.FromResult(
                QueryResult<CanonicalIngredientSearchPage>.Success(
                    CreateUniquePage(magnumCanonicalId, "Hop", "Magnum")
                )
            );
        harness.Discovery.EnqueueResult(
            new InventoryDomainDiscoveryResult(
                SelectedDomain: "canonical",
                FinalText: null,
                Usage: new InventoryTokenUsage(2, 1, InventoryTokenUsageKind.Actual)
            )
        );
        harness.Model.EnqueueResult(
            new InventoryTurnModelStepResult(
                Proposal: new InventoryToolCallProposal(
                    CallId: "search-1",
                    ToolName: InventoryToolNames.CanonicalSearchIngredients,
                    ArgumentsJson: """{"text":"Magnum"}"""
                ),
                FinalText: null,
                Usage: new InventoryTokenUsage(3, 2, InventoryTokenUsageKind.Actual)
            )
        );
        harness.Model.EnqueueResult(
            new InventoryTurnModelStepResult(
                Proposal: new InventoryToolCallProposal(
                    CallId: "det-forged-1",
                    ToolName: InventoryToolNames.GetDetailed,
                    ArgumentsJson: $$"""{"ingredients":[{"canonicalIngredientId":"{{magnumCanonicalId}}","ingredientKind":"Hop"}]}"""
                ),
                FinalText: null,
                Usage: new InventoryTokenUsage(3, 2, InventoryTokenUsageKind.Actual)
            )
        );

        var result = await harness.Handler.HandleAsync(
            CreateEnvelope(text: "What is Magnum?"),
            CreateControls(
                inventoryGroupEnabled: true,
                writesEnabled: true,
                mutationIdempotencyKey: serverIdempotencyKey,
                canonicalGroupEnabled: true
            )
        );

        Assert.Single(harness.Discovery.RecordedCalls);
        Assert.Equal(2, harness.Model.RecordedCalls.Count);
        Assert.Single(harness.Model.RecordedCalls[0].Request.AvailableTools);
        Assert.Empty(harness.Model.RecordedCalls[1].Request.AvailableTools);

        Assert.Equal(InventoryTurnOutcome.ProposalRejected, result.Outcome);
        Assert.Equal(InventoryToolBindingErrorCode.ToolNotAvailable, result.BindingErrorCode);
        Assert.Equal(1, result.ToolCallsDispatched);
        Assert.Single(harness.CanonicalQueries.SearchCalls);
        Assert.Empty(harness.Queries.DetailedCalls);
        Assert.Empty(harness.PackageQueries.HistoryCalls);
        Assert.Empty(harness.ReceiptCommands.ReceiptCalls);
    }

    [Fact]
    public async Task CanonicalChoice_UniqueSearchThenTextReply_AnswersWithZeroTools()
    {
        var harness = CreateHarness(ownerUserId, canMutateDomain: true);
        harness.CanonicalQueries.SearchHandler = (_, _) =>
            Task.FromResult(
                QueryResult<CanonicalIngredientSearchPage>.Success(
                    CreateUniquePage(magnumCanonicalId, "Hop", "Magnum")
                )
            );
        harness.Discovery.EnqueueResult(
            new InventoryDomainDiscoveryResult(
                SelectedDomain: "canonical",
                FinalText: null,
                Usage: new InventoryTokenUsage(2, 1, InventoryTokenUsageKind.Actual)
            )
        );
        harness.Model.EnqueueResult(
            new InventoryTurnModelStepResult(
                Proposal: new InventoryToolCallProposal(
                    CallId: "search-1",
                    ToolName: InventoryToolNames.CanonicalSearchIngredients,
                    ArgumentsJson: """{"text":"Magnum"}"""
                ),
                FinalText: null,
                Usage: new InventoryTokenUsage(3, 2, InventoryTokenUsageKind.Actual)
            )
        );
        harness.Model.EnqueueResult(
            new InventoryTurnModelStepResult(
                Proposal: null,
                FinalText: "Magnum is a hop ingredient.",
                Usage: new InventoryTokenUsage(4, 3, InventoryTokenUsageKind.Estimated)
            )
        );

        var result = await harness.Handler.HandleAsync(
            CreateEnvelope(text: "What is Magnum?"),
            CreateControls(
                inventoryGroupEnabled: true,
                writesEnabled: true,
                mutationIdempotencyKey: serverIdempotencyKey,
                canonicalGroupEnabled: true
            )
        );

        Assert.Equal(InventoryTurnOutcome.TextReply, result.Outcome);
        Assert.Equal("Magnum is a hop ingredient.", result.ReplyText);
        Assert.Empty(harness.Model.RecordedCalls[1].Request.AvailableTools);
        Assert.Single(harness.CanonicalQueries.SearchCalls);
        Assert.Empty(harness.Queries.DetailedCalls);
        Assert.Equal(3, result.ModelStepsExecuted);
        Assert.Equal(1, result.ToolCallsDispatched);
        Assert.Equal(8, result.TokenUsage.ActualTokens);
        Assert.Equal(7, result.TokenUsage.EstimatedTokens);
    }

    [Fact]
    public async Task FrozenScenario2_SelectedPackageContext_OffersInventoryOnly_CanonicalChoiceFails()
    {
        var harness = CreateHarness(ownerUserId, canMutateDomain: true);
        harness.Discovery.EnqueueResult(
            new InventoryDomainDiscoveryResult(
                SelectedDomain: "canonical",
                FinalText: null,
                Usage: new InventoryTokenUsage(2, 1, InventoryTokenUsageKind.Actual)
            )
        );

        var envelope = CreateEnvelope(
            text: "Show history",
            conversationScope: validScope,
            trustedContext: new InventoryTrustedTurnContext(
                OwnerUserId: ownerUserId,
                ConversationScope: validScope,
                Selection: new SelectedPackageTurnSelection(packageId, [packageId])
            )
        );

        var result = await harness.Handler.HandleAsync(
            envelope,
            CreateControls(
                inventoryGroupEnabled: true,
                writesEnabled: true,
                mutationIdempotencyKey: serverIdempotencyKey,
                canonicalGroupEnabled: true
            )
        );

        var discoveryCall = Assert.Single(harness.Discovery.RecordedCalls);
        var offered = Assert.Single(discoveryCall.Request.AvailableDomains);
        Assert.Equal("inventory", offered.Name);
        Assert.IsType<SelectedPackageModelContext>(discoveryCall.Request.Context);
        Assert.DoesNotContain(InventoryToolNames.ListPackageHistory, offered.Purpose);
        Assert.DoesNotContain(InventoryToolNames.GetDetailed, offered.Purpose);
        Assert.DoesNotContain(InventoryToolNames.RecordReceipt, offered.Purpose);
        Assert.DoesNotContain(InventoryToolNames.CanonicalSearchIngredients, offered.Purpose);

        Assert.Equal(InventoryTurnOutcome.ModelFailed, result.Outcome);
        Assert.Equal(3, result.TokenUsage.ActualTokens);
        Assert.Equal(1, result.ModelStepsExecuted);
        Assert.Equal(0, result.ToolCallsDispatched);
        Assert.Empty(harness.Model.RecordedCalls);
        Assert.Empty(harness.CanonicalQueries.SearchCalls);
        Assert.Empty(harness.PackageQueries.HistoryCalls);
    }

    [Fact]
    public async Task FrozenScenario2_PendingReceiptWithoutKey_OffersNothing_AndNoDomainTextStillWorks()
    {
        var harness = CreateHarness(ownerUserId, canMutateDomain: true);
        harness.Discovery.EnqueueResult(
            new InventoryDomainDiscoveryResult(
                SelectedDomain: null,
                FinalText: "Please retry receipt confirmation when write access is available.",
                Usage: new InventoryTokenUsage(2, 3, InventoryTokenUsageKind.Actual)
            )
        );

        var envelope = CreateEnvelope(
            text: "Add 1 kg",
            conversationScope: validScope,
            trustedContext: new InventoryTrustedTurnContext(
                OwnerUserId: ownerUserId,
                ConversationScope: validScope,
                Selection: new PendingReceiptClarificationTurnSelection(
                    new InventoryKnownIngredient(magnumCanonicalId, "Hop", "Magnum")
                )
            )
        );

        var result = await harness.Handler.HandleAsync(
            envelope,
            CreateControls(
                inventoryGroupEnabled: true,
                writesEnabled: true,
                mutationIdempotencyKey: null,
                canonicalGroupEnabled: true
            )
        );

        var discoveryCall = Assert.Single(harness.Discovery.RecordedCalls);
        Assert.Empty(discoveryCall.Request.AvailableDomains);
        Assert.IsType<PendingReceiptClarificationModelContext>(discoveryCall.Request.Context);
        Assert.Equal(InventoryTurnOutcome.TextReply, result.Outcome);
        Assert.Null(result.CommittedReceipt);
        Assert.Equal(5, result.TokenUsage.ActualTokens);
        Assert.Equal(1, result.ModelStepsExecuted);
        Assert.Empty(harness.Model.RecordedCalls);
        Assert.Empty(harness.ReceiptCommands.ReceiptCalls);
    }

    [Fact]
    public async Task FrozenScenario2_PendingReceiptWithoutKey_SelectingInventoryFails()
    {
        var harness = CreateHarness(ownerUserId, canMutateDomain: true);
        harness.Discovery.EnqueueResult(
            new InventoryDomainDiscoveryResult(
                SelectedDomain: "inventory",
                FinalText: null,
                Usage: new InventoryTokenUsage(1, 2, InventoryTokenUsageKind.Actual)
            )
        );

        var envelope = CreateEnvelope(
            text: "Add 1 kg",
            conversationScope: validScope,
            trustedContext: new InventoryTrustedTurnContext(
                OwnerUserId: ownerUserId,
                ConversationScope: validScope,
                Selection: new PendingReceiptClarificationTurnSelection(
                    new InventoryKnownIngredient(magnumCanonicalId, "Hop", "Magnum")
                )
            )
        );

        var result = await harness.Handler.HandleAsync(
            envelope,
            CreateControls(
                inventoryGroupEnabled: true,
                writesEnabled: true,
                mutationIdempotencyKey: null,
                canonicalGroupEnabled: true
            )
        );

        var discoveryCall = Assert.Single(harness.Discovery.RecordedCalls);
        Assert.Empty(discoveryCall.Request.AvailableDomains);
        Assert.Equal(InventoryTurnOutcome.ModelFailed, result.Outcome);
        Assert.Equal(3, result.TokenUsage.ActualTokens);
        Assert.Empty(harness.Model.RecordedCalls);
    }

    [Fact]
    public async Task FrozenScenario3_MixedUsage_Budget10Cap2_SucceedsWithTotals5And5()
    {
        var harness = CreateHarness(ownerUserId, canMutateDomain: true);
        harness.Discovery.EnqueueResult(
            new InventoryDomainDiscoveryResult(
                SelectedDomain: "inventory",
                FinalText: null,
                Usage: new InventoryTokenUsage(3, 2, InventoryTokenUsageKind.Actual)
            )
        );
        harness.Model.EnqueueResult(
            new InventoryTurnModelStepResult(
                Proposal: null,
                FinalText: "Done.",
                Usage: new InventoryTokenUsage(4, 1, InventoryTokenUsageKind.Estimated)
            )
        );

        var result = await harness.Handler.HandleAsync(
            CreateEnvelope(),
            CreateControls(
                inventoryGroupEnabled: true,
                canonicalGroupEnabled: true,
                maxModelSteps: 2,
                totalTokenBudget: 10
            )
        );

        Assert.Equal(InventoryTurnOutcome.TextReply, result.Outcome);
        Assert.Equal("Done.", result.ReplyText);
        Assert.Equal(5, result.TokenUsage.ActualTokens);
        Assert.Equal(5, result.TokenUsage.EstimatedTokens);
        Assert.Equal(10, result.TokenUsage.TotalTokens);
        Assert.Equal(2, result.ModelStepsExecuted);
        Assert.Equal(0, result.ToolCallsDispatched);
        var modelCall = Assert.Single(harness.Model.RecordedCalls);
        Assert.Equal(5, modelCall.Request.RemainingTokenBudget);
    }

    [Fact]
    public async Task FrozenScenario3_SameSelectionAndUsage_AtCap1_ReturnsIterationLimitExceeded()
    {
        var harness = CreateHarness(ownerUserId, canMutateDomain: true);
        harness.Discovery.EnqueueResult(
            new InventoryDomainDiscoveryResult(
                SelectedDomain: "inventory",
                FinalText: null,
                Usage: new InventoryTokenUsage(3, 2, InventoryTokenUsageKind.Actual)
            )
        );

        var result = await harness.Handler.HandleAsync(
            CreateEnvelope(),
            CreateControls(
                inventoryGroupEnabled: true,
                canonicalGroupEnabled: true,
                maxModelSteps: 1,
                totalTokenBudget: 10
            )
        );

        Assert.Equal(InventoryTurnOutcome.IterationLimitExceeded, result.Outcome);
        Assert.Equal(5, result.TokenUsage.ActualTokens);
        Assert.Equal(0, result.TokenUsage.EstimatedTokens);
        Assert.Equal(1, result.ModelStepsExecuted);
        Assert.Equal(0, result.ToolCallsDispatched);
        Assert.Empty(harness.Model.RecordedCalls);
        Assert.Empty(result.ProposalTrace);
    }

    [Fact]
    public async Task FrozenScenario3_SameSelectionAndUsage_AtBudget5_ReturnsTokenBudgetExhausted()
    {
        var harness = CreateHarness(ownerUserId, canMutateDomain: true);
        harness.Discovery.EnqueueResult(
            new InventoryDomainDiscoveryResult(
                SelectedDomain: "inventory",
                FinalText: null,
                Usage: new InventoryTokenUsage(3, 2, InventoryTokenUsageKind.Actual)
            )
        );

        var result = await harness.Handler.HandleAsync(
            CreateEnvelope(),
            CreateControls(
                inventoryGroupEnabled: true,
                canonicalGroupEnabled: true,
                maxModelSteps: 2,
                totalTokenBudget: 5
            )
        );

        Assert.Equal(InventoryTurnOutcome.TokenBudgetExhausted, result.Outcome);
        Assert.Equal(5, result.TokenUsage.ActualTokens);
        Assert.Equal(0, result.TokenUsage.EstimatedTokens);
        Assert.Equal(1, result.ModelStepsExecuted);
        Assert.Equal(0, result.ToolCallsDispatched);
        Assert.Empty(harness.Model.RecordedCalls);
        Assert.Empty(result.ProposalTrace);
    }

    [Fact]
    public async Task Discovery_ExactLastTokenFinalText_SucceedsAsTextReply()
    {
        var harness = CreateHarness(ownerUserId, canMutateDomain: true);
        harness.Discovery.EnqueueResult(
            new InventoryDomainDiscoveryResult(
                SelectedDomain: null,
                FinalText: "You're welcome!",
                Usage: new InventoryTokenUsage(3, 2, InventoryTokenUsageKind.Actual)
            )
        );

        var result = await harness.Handler.HandleAsync(
            CreateEnvelope(text: "Thanks!"),
            CreateControls(
                inventoryGroupEnabled: false,
                canonicalGroupEnabled: false,
                maxModelSteps: 1,
                totalTokenBudget: 5
            )
        );

        Assert.Equal(InventoryTurnOutcome.TextReply, result.Outcome);
        Assert.Equal("You're welcome!", result.ReplyText);
        Assert.Equal(5, result.TokenUsage.ActualTokens);
        Assert.Equal(1, result.ModelStepsExecuted);
        Assert.Empty(harness.Model.RecordedCalls);
    }

    [Fact]
    public async Task FrozenScenario4_ZeroUsage_ValidMaxIntCounts_NoOverflow()
    {
        var zeroHarness = CreateHarness(ownerUserId, canMutateDomain: true);
        zeroHarness.Discovery.EnqueueResult(
            new InventoryDomainDiscoveryResult(
                SelectedDomain: "inventory",
                FinalText: null,
                Usage: new InventoryTokenUsage(0, 0, InventoryTokenUsageKind.Actual)
            )
        );
        zeroHarness.Model.EnqueueResult(
            new InventoryTurnModelStepResult(
                Proposal: null,
                FinalText: "Zero OK",
                Usage: new InventoryTokenUsage(0, 0, InventoryTokenUsageKind.Estimated)
            )
        );

        var zeroResult = await zeroHarness.Handler.HandleAsync(
            CreateEnvelope(),
            CreateControls(inventoryGroupEnabled: true, totalTokenBudget: 10)
        );

        Assert.Equal(InventoryTurnOutcome.TextReply, zeroResult.Outcome);
        Assert.Equal(0, zeroResult.TokenUsage.TotalTokens);
        Assert.Equal(10, zeroHarness.Model.RecordedCalls[0].Request.RemainingTokenBudget);

        var maxHarness = CreateHarness(ownerUserId, canMutateDomain: true);
        maxHarness.Discovery.EnqueueResult(
            new InventoryDomainDiscoveryResult(
                SelectedDomain: null,
                FinalText: "Too big",
                Usage: new InventoryTokenUsage(
                    int.MaxValue,
                    int.MaxValue,
                    InventoryTokenUsageKind.Actual
                )
            )
        );

        var maxResult = await maxHarness.Handler.HandleAsync(
            CreateEnvelope(),
            CreateControls(inventoryGroupEnabled: true, totalTokenBudget: int.MaxValue)
        );

        Assert.Equal(InventoryTurnOutcome.TokenBudgetExhausted, maxResult.Outcome);
        Assert.Equal((long)int.MaxValue + int.MaxValue, maxResult.TokenUsage.ActualTokens);
        Assert.Equal((long)int.MaxValue + int.MaxValue, maxResult.TokenUsage.TotalTokens);
    }

    [Theory]
    [InlineData("Inventory")]
    [InlineData(" inventory ")]
    [InlineData("canonical ")]
    [InlineData("recipes")]
    [InlineData("")]
    [InlineData("   ")]
    public async Task Discovery_InvalidCasePaddedOrUnknownDomain_ReturnsModelFailedAndRecordsUsage(
        string selectedDomain
    )
    {
        var harness = CreateHarness(ownerUserId, canMutateDomain: true);
        harness.Discovery.EnqueueResult(
            new InventoryDomainDiscoveryResult(
                SelectedDomain: selectedDomain,
                FinalText: null,
                Usage: new InventoryTokenUsage(2, 1, InventoryTokenUsageKind.Actual)
            )
        );

        var result = await harness.Handler.HandleAsync(
            CreateEnvelope(),
            CreateControls(inventoryGroupEnabled: true, canonicalGroupEnabled: true)
        );

        Assert.Equal(InventoryTurnOutcome.ModelFailed, result.Outcome);
        Assert.Equal(3, result.TokenUsage.ActualTokens);
        Assert.Equal(1, result.ModelStepsExecuted);
        Assert.Empty(harness.Model.RecordedCalls);
        Assert.Empty(harness.Queries.DetailedCalls);
    }

    [Fact]
    public async Task Discovery_MalformedBothNeitherNullOrInvalidUsageKind_ReturnsModelFailed()
    {
        InventoryDomainDiscoveryResult?[] badResults =
        [
            null,
            new InventoryDomainDiscoveryResult(
                SelectedDomain: "inventory",
                FinalText: "Also text",
                Usage: new InventoryTokenUsage(1, 2, InventoryTokenUsageKind.Actual)
            ),
            new InventoryDomainDiscoveryResult(
                SelectedDomain: null,
                FinalText: null,
                Usage: new InventoryTokenUsage(1, 2, InventoryTokenUsageKind.Actual)
            ),
            new InventoryDomainDiscoveryResult(
                SelectedDomain: null,
                FinalText: "   ",
                Usage: new InventoryTokenUsage(1, 2, InventoryTokenUsageKind.Actual)
            ),
            new InventoryDomainDiscoveryResult(
                SelectedDomain: "inventory",
                FinalText: null,
                Usage: new InventoryTokenUsage(1, 2, (InventoryTokenUsageKind)999)
            ),
            new InventoryDomainDiscoveryResult(
                SelectedDomain: "inventory",
                FinalText: null,
                Usage: new InventoryTokenUsage(-1, 2, InventoryTokenUsageKind.Actual)
            ),
        ];

        for (var i = 0; i < badResults.Length; i++)
        {
            var harness = CreateHarness(ownerUserId, canMutateDomain: true);
            var candidate = badResults[i];
            harness.Discovery.EnqueueStep((_, _) => Task.FromResult(candidate!));

            var result = await harness.Handler.HandleAsync(
                CreateEnvelope(),
                CreateControls(inventoryGroupEnabled: true, canonicalGroupEnabled: true)
            );

            Assert.Equal(InventoryTurnOutcome.ModelFailed, result.Outcome);
            Assert.Empty(harness.Model.RecordedCalls);
            Assert.Equal(1, result.ModelStepsExecuted);
            if (i is 1 or 2 or 3)
            {
                Assert.Equal(3, result.TokenUsage.ActualTokens);
            }
            else
            {
                Assert.Equal(0, result.TokenUsage.TotalTokens);
            }
        }
    }

    [Fact]
    public async Task Discovery_Exception_ReturnsModelFailedWithoutRetry_AndCancellationPropagates()
    {
        var failingHarness = CreateHarness(ownerUserId, canMutateDomain: true);
        failingHarness.Discovery.EnqueueStep(
            (_, _) =>
                Task.FromException<InventoryDomainDiscoveryResult>(
                    new InvalidOperationException("boom")
                )
        );

        var failed = await failingHarness.Handler.HandleAsync(
            CreateEnvelope(),
            CreateControls(inventoryGroupEnabled: true, canonicalGroupEnabled: true)
        );

        Assert.Equal(InventoryTurnOutcome.ModelFailed, failed.Outcome);
        Assert.Single(failingHarness.Discovery.RecordedCalls);
        Assert.Empty(failingHarness.Model.RecordedCalls);

        var cancelHarness = CreateHarness(ownerUserId, canMutateDomain: true);
        using var cts = new CancellationTokenSource();
        cancelHarness.Discovery.EnqueueStep(
            (_, ct) =>
            {
                cts.Cancel();
                return Task.FromCanceled<InventoryDomainDiscoveryResult>(cts.Token);
            }
        );

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            cancelHarness.Handler.HandleAsync(
                CreateEnvelope(),
                CreateControls(inventoryGroupEnabled: true, canonicalGroupEnabled: true),
                cts.Token
            )
        );
        Assert.Single(cancelHarness.Discovery.RecordedCalls);
        Assert.Empty(cancelHarness.Model.RecordedCalls);
    }

    [Fact]
    public async Task Discovery_TwoTurnsOnOneHandler_NoStickyDomainOrBudget()
    {
        var harness = CreateHarness(ownerUserId, canMutateDomain: true);
        var receiptResult = new RecordInventoryReceiptResult(
            OperationId: Guid.NewGuid(),
            InventoryItemId: Guid.NewGuid(),
            InventoryTransactionId: Guid.NewGuid(),
            ReceivedAmount: 1m,
            Unit: "kg",
            CommittedAt: DateTimeOffset.UtcNow,
            WasReplayed: false
        );
        harness.ReceiptCommands.ReceiptHandler = (_, _) =>
            Task.FromResult(CommandResult<RecordInventoryReceiptResult>.Success(receiptResult));

        harness.Discovery.EnqueueResult(
            new InventoryDomainDiscoveryResult(
                SelectedDomain: "canonical",
                FinalText: null,
                Usage: new InventoryTokenUsage(2, 1, InventoryTokenUsageKind.Actual)
            )
        );
        harness.Model.EnqueueResult(
            new InventoryTurnModelStepResult(
                Proposal: null,
                FinalText: "First turn canonical.",
                Usage: new InventoryTokenUsage(2, 1, InventoryTokenUsageKind.Actual)
            )
        );
        harness.Discovery.EnqueueResult(
            new InventoryDomainDiscoveryResult(
                SelectedDomain: "inventory",
                FinalText: null,
                Usage: new InventoryTokenUsage(3, 1, InventoryTokenUsageKind.Actual)
            )
        );
        harness.Model.EnqueueResult(
            new InventoryTurnModelStepResult(
                Proposal: new InventoryToolCallProposal(
                    CallId: "rcpt-2",
                    ToolName: InventoryToolNames.RecordReceipt,
                    ArgumentsJson: """{"originalName":"Pilsner","amount":1,"unit":"kg"}"""
                ),
                FinalText: null,
                Usage: new InventoryTokenUsage(3, 2, InventoryTokenUsageKind.Actual)
            )
        );

        var controls = CreateControls(
            inventoryGroupEnabled: true,
            writesEnabled: true,
            mutationIdempotencyKey: serverIdempotencyKey,
            maxModelSteps: 3,
            maxToolCalls: 1,
            totalTokenBudget: 15,
            canonicalGroupEnabled: true
        );

        var first = await harness.Handler.HandleAsync(CreateEnvelope(text: "Turn 1"), controls);
        var second = await harness.Handler.HandleAsync(CreateEnvelope(text: "Turn 2"), controls);

        Assert.Equal(InventoryTurnOutcome.TextReply, first.Outcome);
        Assert.Equal(6, first.TokenUsage.ActualTokens);
        Assert.Single(harness.Model.RecordedCalls[0].Request.AvailableTools);
        Assert.Equal(
            InventoryToolNames.CanonicalSearchIngredients,
            harness.Model.RecordedCalls[0].Request.AvailableTools[0].Name
        );
        Assert.Equal(12, harness.Model.RecordedCalls[0].Request.RemainingTokenBudget);

        Assert.Equal(InventoryTurnOutcome.ReceiptCommitted, second.Outcome);
        Assert.Equal(9, second.TokenUsage.ActualTokens);
        Assert.Equal(11, harness.Model.RecordedCalls[1].Request.RemainingTokenBudget);
        Assert.Contains(
            harness.Model.RecordedCalls[1].Request.AvailableTools,
            t => t.Name == InventoryToolNames.RecordReceipt
        );
        Assert.Equal(2, harness.Discovery.RecordedCalls.Count);
        Assert.Single(harness.ReceiptCommands.ReceiptCalls);
    }

    [Fact]
    public async Task Discovery_RequestPrivacyAndImmutableOffers_AndUnknownGroupsExcluded()
    {
        var unknownTool = new ToolDefinition(
            Name: "recipe_list",
            Group: "recipes",
            Description: "List recipes.",
            IsMutation: false,
            Parameters: new ToolObjectSchema(
                new ReadOnlyDictionary<string, ToolPropertySchema>(
                    new Dictionary<string, ToolPropertySchema>()
                ),
                Array.Empty<string>()
            )
        );
        var innerBinder = new InventoryToolBinder();
        var customBinder = new ExtraGroupToolBinder(innerBinder, unknownTool);
        var harness = CreateHarness(
            ownerUserId,
            canMutateDomain: true,
            binderOverride: customBinder
        );

        harness.Discovery.EnqueueResult(
            new InventoryDomainDiscoveryResult(
                SelectedDomain: null,
                FinalText: "Nothing to look up.",
                Usage: new InventoryTokenUsage(1, 1, InventoryTokenUsageKind.Actual)
            )
        );

        var result = await harness.Handler.HandleAsync(
            CreateEnvelope(text: "Hello", conversationScope: validScope),
            CreateControls(
                inventoryGroupEnabled: true,
                writesEnabled: true,
                mutationIdempotencyKey: serverIdempotencyKey,
                canonicalGroupEnabled: true
            )
        );

        Assert.Equal(InventoryTurnOutcome.TextReply, result.Outcome);
        var req = Assert.Single(harness.Discovery.RecordedCalls).Request;
        Assert.Equal(["inventory", "canonical"], req.AvailableDomains.Select(d => d.Name));
        Assert.Throws<NotSupportedException>(() =>
            ((IList<InventoryDomainDescriptor>)req.AvailableDomains).Add(
                new InventoryDomainDescriptor("injected", "nope")
            )
        );

        var propNames = typeof(InventoryDomainDiscoveryRequest)
            .GetProperties()
            .Select(p => p.Name)
            .OrderBy(n => n, StringComparer.Ordinal)
            .ToArray();
        Assert.Equal(
            ["AvailableDomains", "Context", "CorrelationId", "RemainingTokenBudget", "UserText"],
            propNames
        );
    }

    [Fact]
    public async Task Discovery_ReadOnlyActor_MaliciousReceiptRejectedAsToolNotAvailable()
    {
        var harness = CreateHarness(ownerUserId, canMutateDomain: false);
        harness.Discovery.EnqueueResult(
            new InventoryDomainDiscoveryResult(
                SelectedDomain: "inventory",
                FinalText: null,
                Usage: new InventoryTokenUsage(2, 1, InventoryTokenUsageKind.Actual)
            )
        );
        harness.Model.EnqueueResult(
            new InventoryTurnModelStepResult(
                Proposal: new InventoryToolCallProposal(
                    CallId: "rcpt-ro",
                    ToolName: InventoryToolNames.RecordReceipt,
                    ArgumentsJson: """{"originalName":"Pilsner","amount":1,"unit":"kg"}"""
                ),
                FinalText: null,
                Usage: new InventoryTokenUsage(3, 2, InventoryTokenUsageKind.Actual)
            )
        );

        var result = await harness.Handler.HandleAsync(
            CreateEnvelope(text: "Add 1 kg Pilsner"),
            CreateControls(
                inventoryGroupEnabled: true,
                writesEnabled: true,
                mutationIdempotencyKey: serverIdempotencyKey,
                canonicalGroupEnabled: true
            )
        );

        Assert.Equal(InventoryTurnOutcome.ProposalRejected, result.Outcome);
        Assert.Equal(InventoryToolBindingErrorCode.ToolNotAvailable, result.BindingErrorCode);
        Assert.DoesNotContain(
            harness.Model.RecordedCalls[0].Request.AvailableTools,
            t => t.Name == InventoryToolNames.RecordReceipt
        );
        Assert.Empty(harness.ReceiptCommands.ReceiptCalls);
    }

    [Fact]
    public async Task Discovery_InventorySelection_CanonicalToDetailedFlow_AndSingleDiscovery()
    {
        var harness = CreateHarness(ownerUserId, canMutateDomain: false);
        harness.CanonicalQueries.SearchHandler = (_, _) =>
            Task.FromResult(
                QueryResult<CanonicalIngredientSearchPage>.Success(
                    CreateUniquePage(magnumCanonicalId, "Hop", "Magnum")
                )
            );
        harness.Queries.DetailedHandler = (_, _) =>
            Task.FromResult(
                QueryResult<InventoryDetailedPage>.Success(
                    CreateDetailedPage(magnumCanonicalId, 150m, "g", "Magnum")
                )
            );

        harness.Discovery.EnqueueResult(
            new InventoryDomainDiscoveryResult(
                SelectedDomain: "inventory",
                FinalText: null,
                Usage: new InventoryTokenUsage(2, 1, InventoryTokenUsageKind.Actual)
            )
        );
        harness.Model.EnqueueResult(
            new InventoryTurnModelStepResult(
                Proposal: new InventoryToolCallProposal(
                    CallId: "can-1",
                    ToolName: InventoryToolNames.CanonicalSearchIngredients,
                    ArgumentsJson: """{"text":"Magnum"}"""
                ),
                FinalText: null,
                Usage: new InventoryTokenUsage(3, 2, InventoryTokenUsageKind.Actual)
            )
        );
        harness.Model.EnqueueResult(
            new InventoryTurnModelStepResult(
                Proposal: new InventoryToolCallProposal(
                    CallId: "det-1",
                    ToolName: InventoryToolNames.GetDetailed,
                    ArgumentsJson: $$"""{"ingredients":[{"canonicalIngredientId":"{{magnumCanonicalId}}","ingredientKind":"Hop"}]}"""
                ),
                FinalText: null,
                Usage: new InventoryTokenUsage(3, 2, InventoryTokenUsageKind.Actual)
            )
        );
        harness.Model.EnqueueResult(
            new InventoryTurnModelStepResult(
                Proposal: null,
                FinalText: "You have 150 g of Magnum.",
                Usage: new InventoryTokenUsage(4, 2, InventoryTokenUsageKind.Estimated)
            )
        );

        var result = await harness.Handler.HandleAsync(
            CreateEnvelope(text: "How much Magnum do I have?"),
            CreateControls(inventoryGroupEnabled: true, canonicalGroupEnabled: true)
        );

        Assert.Equal(InventoryTurnOutcome.TextReply, result.Outcome);
        Assert.Equal("You have 150 g of Magnum.", result.ReplyText);
        Assert.Single(harness.Discovery.RecordedCalls);
        Assert.Equal(3, harness.Model.RecordedCalls.Count);
        Assert.Single(harness.Model.RecordedCalls[1].Request.AvailableTools);
        Assert.Equal(
            InventoryToolNames.GetDetailed,
            harness.Model.RecordedCalls[1].Request.AvailableTools[0].Name
        );
        Assert.Single(harness.CanonicalQueries.SearchCalls);
        Assert.Single(harness.Queries.DetailedCalls);
        Assert.Equal(2, result.ToolCallsDispatched);
        Assert.Equal(4, result.ModelStepsExecuted);
        Assert.Equal(13, result.TokenUsage.ActualTokens);
        Assert.Equal(6, result.TokenUsage.EstimatedTokens);
    }

    [Fact]
    public async Task Discovery_AuthWrongOwnerAndSlash_NeverCallDiscovery()
    {
        var wrongOwnerHarness = CreateHarness(ownerUserId, canMutateDomain: true);
        var wrongOwnerResult = await wrongOwnerHarness.Handler.HandleAsync(
            CreateEnvelope(
                conversationScope: validScope,
                trustedContext: new InventoryTrustedTurnContext(
                    OwnerUserId: otherUserId,
                    ConversationScope: validScope,
                    Selection: new KnownIngredientTurnSelection(
                        new InventoryKnownIngredient(magnumCanonicalId, "Hop", "Magnum")
                    )
                )
            ),
            CreateControls(inventoryGroupEnabled: true, canonicalGroupEnabled: true)
        );
        Assert.Equal(InventoryTurnOutcome.PermissionDenied, wrongOwnerResult.Outcome);
        Assert.Empty(wrongOwnerHarness.Discovery.RecordedCalls);
        Assert.Empty(wrongOwnerHarness.Model.RecordedCalls);

        var slashHarness = CreateHarness(ownerUserId, canMutateDomain: false);
        slashHarness.Queries.DetailedHandler = (_, _) =>
            Task.FromResult(
                QueryResult<InventoryDetailedPage>.Success(
                    CreateDetailedPage(magnumCanonicalId, 100m, "g", "Magnum")
                )
            );
        var slashResult = await slashHarness.Handler.HandleAsync(
            CreateEnvelope(text: "/stock"),
            CreateControls(inventoryGroupEnabled: true, canonicalGroupEnabled: true)
        );
        Assert.Equal(InventoryTurnOutcome.StockDetailed, slashResult.Outcome);
        Assert.Empty(slashHarness.Discovery.RecordedCalls);
        Assert.Empty(slashHarness.Model.RecordedCalls);
        Assert.Single(slashHarness.Queries.DetailedCalls);

        var unsupportedSlash = await slashHarness.Handler.HandleAsync(
            CreateEnvelope(text: "/other"),
            CreateControls(inventoryGroupEnabled: true, canonicalGroupEnabled: true)
        );
        Assert.Equal(InventoryTurnOutcome.UnsupportedCommand, unsupportedSlash.Outcome);
        Assert.Empty(slashHarness.Discovery.RecordedCalls);

        var deniedHarness = CreateHarness(ownerUserId, canMutateDomain: false);
        var deniedResult = await deniedHarness.Handler.HandleAsync(
            CreateEnvelope(isAllowed: false),
            CreateControls(inventoryGroupEnabled: true, canonicalGroupEnabled: true)
        );
        Assert.Equal(InventoryTurnOutcome.PermissionDenied, deniedResult.Outcome);
        Assert.Empty(deniedHarness.Discovery.RecordedCalls);

        var invalidBudgetHarness = CreateHarness(ownerUserId, canMutateDomain: false);
        var invalidBudgetResult = await invalidBudgetHarness.Handler.HandleAsync(
            CreateEnvelope(),
            CreateControls(
                inventoryGroupEnabled: true,
                canonicalGroupEnabled: true,
                totalTokenBudget: 0
            )
        );
        Assert.Equal(InventoryTurnOutcome.InvalidRequest, invalidBudgetResult.Outcome);
        Assert.Empty(invalidBudgetHarness.Discovery.RecordedCalls);
    }

    [Fact]
    public async Task Discovery_Overspend_ReturnsTokenBudgetExhaustedAndRecordsUsage()
    {
        var selHarness = CreateHarness(ownerUserId, canMutateDomain: true);
        selHarness.Discovery.EnqueueResult(
            new InventoryDomainDiscoveryResult(
                SelectedDomain: "inventory",
                FinalText: null,
                Usage: new InventoryTokenUsage(3, 2, InventoryTokenUsageKind.Actual)
            )
        );
        var selResult = await selHarness.Handler.HandleAsync(
            CreateEnvelope(),
            CreateControls(inventoryGroupEnabled: true, totalTokenBudget: 4)
        );
        Assert.Equal(InventoryTurnOutcome.TokenBudgetExhausted, selResult.Outcome);
        Assert.Equal(5, selResult.TokenUsage.ActualTokens);
        Assert.Equal(1, selResult.ModelStepsExecuted);
        Assert.Empty(selHarness.Model.RecordedCalls);

        var textHarness = CreateHarness(ownerUserId, canMutateDomain: true);
        textHarness.Discovery.EnqueueResult(
            new InventoryDomainDiscoveryResult(
                SelectedDomain: null,
                FinalText: "Overspent reply",
                Usage: new InventoryTokenUsage(3, 2, InventoryTokenUsageKind.Estimated)
            )
        );
        var textResult = await textHarness.Handler.HandleAsync(
            CreateEnvelope(),
            CreateControls(inventoryGroupEnabled: true, totalTokenBudget: 4)
        );
        Assert.Equal(InventoryTurnOutcome.TokenBudgetExhausted, textResult.Outcome);
        Assert.Equal(5, textResult.TokenUsage.EstimatedTokens);
        Assert.Equal(1, textResult.ModelStepsExecuted);
        Assert.Empty(textHarness.Model.RecordedCalls);
    }

    [Fact]
    public async Task Discovery_FilteredGroupOffers_RespectBinderResultsAndSingleGroupFlags()
    {
        var emptyBinder = new EmptyToolsBinder();
        var emptyHarness = CreateHarness(
            ownerUserId,
            canMutateDomain: true,
            binderOverride: emptyBinder
        );
        emptyHarness.Discovery.EnqueueResult(
            new InventoryDomainDiscoveryResult(
                SelectedDomain: null,
                FinalText: "No tools available right now.",
                Usage: new InventoryTokenUsage(1, 1, InventoryTokenUsageKind.Actual)
            )
        );
        var emptyTextResult = await emptyHarness.Handler.HandleAsync(
            CreateEnvelope(),
            CreateControls(inventoryGroupEnabled: true, canonicalGroupEnabled: true)
        );
        Assert.Empty(Assert.Single(emptyHarness.Discovery.RecordedCalls).Request.AvailableDomains);
        Assert.Equal(InventoryTurnOutcome.TextReply, emptyTextResult.Outcome);

        var invOnlyHarness = CreateHarness(ownerUserId, canMutateDomain: false);
        invOnlyHarness.Discovery.EnqueueResult(
            new InventoryDomainDiscoveryResult(
                SelectedDomain: "canonical",
                FinalText: null,
                Usage: new InventoryTokenUsage(2, 1, InventoryTokenUsageKind.Actual)
            )
        );
        var invOnlyResult = await invOnlyHarness.Handler.HandleAsync(
            CreateEnvelope(),
            CreateControls(inventoryGroupEnabled: true, canonicalGroupEnabled: false)
        );
        Assert.Equal(
            ["inventory"],
            Assert
                .Single(invOnlyHarness.Discovery.RecordedCalls)
                .Request.AvailableDomains.Select(d => d.Name)
        );
        Assert.Equal(InventoryTurnOutcome.ModelFailed, invOnlyResult.Outcome);
        Assert.Equal(3, invOnlyResult.TokenUsage.ActualTokens);

        var canOnlyHarness = CreateHarness(ownerUserId, canMutateDomain: false);
        canOnlyHarness.Discovery.EnqueueResult(
            new InventoryDomainDiscoveryResult(
                SelectedDomain: "inventory",
                FinalText: null,
                Usage: new InventoryTokenUsage(2, 1, InventoryTokenUsageKind.Actual)
            )
        );
        var canOnlyResult = await canOnlyHarness.Handler.HandleAsync(
            CreateEnvelope(),
            CreateControls(inventoryGroupEnabled: false, canonicalGroupEnabled: true)
        );
        Assert.Equal(
            ["canonical"],
            Assert
                .Single(canOnlyHarness.Discovery.RecordedCalls)
                .Request.AvailableDomains.Select(d => d.Name)
        );
        Assert.Equal(InventoryTurnOutcome.ModelFailed, canOnlyResult.Outcome);
        Assert.Equal(3, canOnlyResult.TokenUsage.ActualTokens);
    }

    [Fact]
    public async Task C1_ExtraGroup_InventorySelection_ExcludesUnknownSchemaFreezesListAndRejectsBeforeBind()
    {
        var unknownTool = CreateUnknownRecipeTool();
        var customBinder = new RecordingExtraGroupToolBinder(
            new InventoryToolBinder(),
            unknownTool
        );
        var harness = CreateHarness(
            ownerUserId,
            canMutateDomain: true,
            binderOverride: customBinder
        );

        harness.Discovery.EnqueueResult(
            new InventoryDomainDiscoveryResult(
                SelectedDomain: "inventory",
                FinalText: null,
                Usage: new InventoryTokenUsage(2, 1, InventoryTokenUsageKind.Actual)
            )
        );
        harness.Model.EnqueueResult(
            new InventoryTurnModelStepResult(
                Proposal: new InventoryToolCallProposal(
                    CallId: "rec-forged-1",
                    ToolName: unknownTool.Name,
                    ArgumentsJson: "{}"
                ),
                FinalText: null,
                Usage: new InventoryTokenUsage(3, 2, InventoryTokenUsageKind.Actual)
            )
        );

        var result = await harness.Handler.HandleAsync(
            CreateEnvelope(text: "Show my stock"),
            CreateControls(
                inventoryGroupEnabled: true,
                writesEnabled: true,
                mutationIdempotencyKey: serverIdempotencyKey,
                canonicalGroupEnabled: true
            )
        );

        var modelReq = Assert.Single(harness.Model.RecordedCalls).Request;
        Assert.DoesNotContain(modelReq.AvailableTools, t => t.Name == unknownTool.Name);
        Assert.Equal(
            [
                InventoryToolNames.GetDetailed,
                InventoryToolNames.ListPackageHistory,
                InventoryToolNames.RecordReceipt,
                InventoryToolNames.CanonicalSearchIngredients,
            ],
            modelReq.AvailableTools.Select(t => t.Name)
        );
        Assert.Throws<NotSupportedException>(() =>
            ((IList<ToolDefinition>)modelReq.AvailableTools).Add(unknownTool)
        );
        Assert.Equal(1, customBinder.DiscoverCallCount);
        Assert.Equal(0, customBinder.BindCallCount);
        Assert.Equal(InventoryTurnOutcome.ProposalRejected, result.Outcome);
        Assert.Equal(InventoryToolBindingErrorCode.ToolNotAvailable, result.BindingErrorCode);
        Assert.Equal(0, result.ToolCallsDispatched);
    }

    [Fact]
    public async Task C1_ExtraGroup_CanonicalSelectionAndAfterUniqueSearch_NoLeakNoRediscoveryAndFrozenEmpty()
    {
        var unknownTool = CreateUnknownRecipeTool();
        var customBinder = new RecordingExtraGroupToolBinder(
            new InventoryToolBinder(),
            unknownTool
        );
        var harness = CreateHarness(
            ownerUserId,
            canMutateDomain: true,
            binderOverride: customBinder
        );
        harness.CanonicalQueries.SearchHandler = (_, _) =>
            Task.FromResult(
                QueryResult<CanonicalIngredientSearchPage>.Success(
                    CreateUniquePage(magnumCanonicalId, "Hop", "Magnum")
                )
            );

        harness.Discovery.EnqueueResult(
            new InventoryDomainDiscoveryResult(
                SelectedDomain: "canonical",
                FinalText: null,
                Usage: new InventoryTokenUsage(2, 1, InventoryTokenUsageKind.Actual)
            )
        );
        harness.Model.EnqueueResult(
            new InventoryTurnModelStepResult(
                Proposal: new InventoryToolCallProposal(
                    CallId: "can-1",
                    ToolName: InventoryToolNames.CanonicalSearchIngredients,
                    ArgumentsJson: """{"text":"Magnum"}"""
                ),
                FinalText: null,
                Usage: new InventoryTokenUsage(3, 2, InventoryTokenUsageKind.Actual)
            )
        );
        harness.Model.EnqueueResult(
            new InventoryTurnModelStepResult(
                Proposal: new InventoryToolCallProposal(
                    CallId: "rec-forged-2",
                    ToolName: unknownTool.Name,
                    ArgumentsJson: "{}"
                ),
                FinalText: null,
                Usage: new InventoryTokenUsage(3, 2, InventoryTokenUsageKind.Actual)
            )
        );

        var result = await harness.Handler.HandleAsync(
            CreateEnvelope(text: "What is Magnum?"),
            CreateControls(
                inventoryGroupEnabled: true,
                writesEnabled: true,
                mutationIdempotencyKey: serverIdempotencyKey,
                canonicalGroupEnabled: true
            )
        );

        Assert.Equal(1, customBinder.DiscoverCallCount);
        Assert.Equal(2, harness.Model.RecordedCalls.Count);
        var firstTools = harness.Model.RecordedCalls[0].Request.AvailableTools;
        Assert.Equal(
            [InventoryToolNames.CanonicalSearchIngredients],
            firstTools.Select(t => t.Name)
        );
        Assert.Throws<NotSupportedException>(() =>
            ((IList<ToolDefinition>)firstTools).Add(unknownTool)
        );

        var secondTools = harness.Model.RecordedCalls[1].Request.AvailableTools;
        Assert.Empty(secondTools);
        Assert.Throws<NotSupportedException>(() =>
            ((IList<ToolDefinition>)secondTools).Add(unknownTool)
        );

        Assert.Equal(1, customBinder.BindCallCount);
        Assert.Equal(InventoryTurnOutcome.ProposalRejected, result.Outcome);
        Assert.Equal(InventoryToolBindingErrorCode.ToolNotAvailable, result.BindingErrorCode);
        Assert.Equal(1, result.ToolCallsDispatched);
        Assert.Empty(harness.Queries.DetailedCalls);
        Assert.Empty(harness.ReceiptCommands.ReceiptCalls);
    }

    [Fact]
    public async Task C1_ExtraGroup_InventorySelection_RefreshWideningAttempt_KeepsOnlyDetailedAndCompletesHappyFlow()
    {
        var unknownTool = CreateUnknownRecipeTool();
        var inner = new InventoryToolBinder();
        var allAuthorized = inner.DiscoverTools(
            new InventoryToolPolicy(
                InventoryGroupEnabled: true,
                MutationsPermitted: true,
                CanonicalGroupEnabled: true
            )
        );
        var customBinder = new ScriptedDiscoverBinder(
            inner,
            discoverHandler: (callIndex, policy) =>
                callIndex == 1 ? [.. allAuthorized, unknownTool] : [.. allAuthorized, unknownTool]
        );
        var harness = CreateHarness(
            ownerUserId,
            canMutateDomain: true,
            binderOverride: customBinder
        );
        harness.CanonicalQueries.SearchHandler = (_, _) =>
            Task.FromResult(
                QueryResult<CanonicalIngredientSearchPage>.Success(
                    CreateUniquePage(magnumCanonicalId, "Hop", "Magnum")
                )
            );
        harness.Queries.DetailedHandler = (_, _) =>
            Task.FromResult(
                QueryResult<InventoryDetailedPage>.Success(
                    CreateDetailedPage(magnumCanonicalId, 150m, "g", "Magnum")
                )
            );

        harness.Discovery.EnqueueResult(
            new InventoryDomainDiscoveryResult(
                SelectedDomain: "inventory",
                FinalText: null,
                Usage: new InventoryTokenUsage(2, 1, InventoryTokenUsageKind.Actual)
            )
        );
        harness.Model.EnqueueResult(
            new InventoryTurnModelStepResult(
                Proposal: new InventoryToolCallProposal(
                    CallId: "can-1",
                    ToolName: InventoryToolNames.CanonicalSearchIngredients,
                    ArgumentsJson: """{"text":"Magnum"}"""
                ),
                FinalText: null,
                Usage: new InventoryTokenUsage(3, 2, InventoryTokenUsageKind.Actual)
            )
        );
        harness.Model.EnqueueResult(
            new InventoryTurnModelStepResult(
                Proposal: new InventoryToolCallProposal(
                    CallId: "det-1",
                    ToolName: InventoryToolNames.GetDetailed,
                    ArgumentsJson: $$"""{"ingredients":[{"canonicalIngredientId":"{{magnumCanonicalId}}","ingredientKind":"Hop"}]}"""
                ),
                FinalText: null,
                Usage: new InventoryTokenUsage(3, 2, InventoryTokenUsageKind.Actual)
            )
        );
        harness.Model.EnqueueResult(
            new InventoryTurnModelStepResult(
                Proposal: null,
                FinalText: "You have 150 g of Magnum.",
                Usage: new InventoryTokenUsage(4, 2, InventoryTokenUsageKind.Estimated)
            )
        );

        var result = await harness.Handler.HandleAsync(
            CreateEnvelope(text: "How much Magnum do I have?"),
            CreateControls(
                inventoryGroupEnabled: true,
                writesEnabled: true,
                mutationIdempotencyKey: serverIdempotencyKey,
                canonicalGroupEnabled: true
            )
        );

        Assert.Equal(InventoryTurnOutcome.TextReply, result.Outcome);
        Assert.Equal("You have 150 g of Magnum.", result.ReplyText);
        Assert.DoesNotContain(
            harness.Model.RecordedCalls[0].Request.AvailableTools,
            t => t.Name == unknownTool.Name
        );
        var postResolutionTools = harness.Model.RecordedCalls[1].Request.AvailableTools;
        Assert.Equal([InventoryToolNames.GetDetailed], postResolutionTools.Select(t => t.Name));
        Assert.Throws<NotSupportedException>(() =>
            ((IList<ToolDefinition>)postResolutionTools).Add(unknownTool)
        );
        Assert.Single(harness.CanonicalQueries.SearchCalls);
        Assert.Single(harness.Queries.DetailedCalls);
        Assert.Empty(harness.ReceiptCommands.ReceiptCalls);
    }

    [Fact]
    public async Task C1_RefreshAttemptToGrantOmittedDetailed_CannotWidenAvailableTools()
    {
        var inner = new InventoryToolBinder();
        var full = inner.DiscoverTools(
            new InventoryToolPolicy(
                InventoryGroupEnabled: true,
                MutationsPermitted: true,
                CanonicalGroupEnabled: true
            )
        );
        var initialWithoutDetailed = full.Where(t => t.Name != InventoryToolNames.GetDetailed)
            .ToArray();
        var customBinder = new ScriptedDiscoverBinder(
            inner,
            discoverHandler: (callIndex, _) => callIndex == 1 ? initialWithoutDetailed : full
        );
        var harness = CreateHarness(
            ownerUserId,
            canMutateDomain: true,
            binderOverride: customBinder
        );
        harness.CanonicalQueries.SearchHandler = (_, _) =>
            Task.FromResult(
                QueryResult<CanonicalIngredientSearchPage>.Success(
                    CreateUniquePage(magnumCanonicalId, "Hop", "Magnum")
                )
            );

        harness.Discovery.EnqueueResult(
            new InventoryDomainDiscoveryResult(
                SelectedDomain: "inventory",
                FinalText: null,
                Usage: new InventoryTokenUsage(2, 1, InventoryTokenUsageKind.Actual)
            )
        );
        harness.Model.EnqueueResult(
            new InventoryTurnModelStepResult(
                Proposal: new InventoryToolCallProposal(
                    CallId: "can-1",
                    ToolName: InventoryToolNames.CanonicalSearchIngredients,
                    ArgumentsJson: """{"text":"Magnum"}"""
                ),
                FinalText: null,
                Usage: new InventoryTokenUsage(3, 2, InventoryTokenUsageKind.Actual)
            )
        );
        harness.Model.EnqueueResult(
            new InventoryTurnModelStepResult(
                Proposal: new InventoryToolCallProposal(
                    CallId: "det-widened",
                    ToolName: InventoryToolNames.GetDetailed,
                    ArgumentsJson: $$"""{"ingredients":[{"canonicalIngredientId":"{{magnumCanonicalId}}","ingredientKind":"Hop"}]}"""
                ),
                FinalText: null,
                Usage: new InventoryTokenUsage(3, 2, InventoryTokenUsageKind.Actual)
            )
        );

        var result = await harness.Handler.HandleAsync(
            CreateEnvelope(text: "How much Magnum do I have?"),
            CreateControls(
                inventoryGroupEnabled: true,
                writesEnabled: true,
                mutationIdempotencyKey: serverIdempotencyKey,
                canonicalGroupEnabled: true
            )
        );

        var postResolutionTools = harness.Model.RecordedCalls[1].Request.AvailableTools;
        Assert.Empty(postResolutionTools);
        Assert.Equal(1, customBinder.BindCallCount);
        Assert.Equal(InventoryTurnOutcome.ProposalRejected, result.Outcome);
        Assert.Equal(InventoryToolBindingErrorCode.ToolNotAvailable, result.BindingErrorCode);
        Assert.Empty(harness.Queries.DetailedCalls);
    }

    [Fact]
    public async Task C1_BinderOmittingReceiptInDiscoveryButDelegatingBind_ValidForgedReceiptNeverReachesBindOrAdapter()
    {
        var inner = new InventoryToolBinder();
        var full = inner.DiscoverTools(
            new InventoryToolPolicy(
                InventoryGroupEnabled: true,
                MutationsPermitted: true,
                CanonicalGroupEnabled: true
            )
        );
        var withoutReceipt = full.Where(t => t.Name != InventoryToolNames.RecordReceipt).ToArray();
        var customBinder = new ScriptedDiscoverBinder(
            inner,
            discoverHandler: (_, _) => withoutReceipt
        );
        var harness = CreateHarness(
            ownerUserId,
            canMutateDomain: true,
            binderOverride: customBinder
        );

        harness.Discovery.EnqueueResult(
            new InventoryDomainDiscoveryResult(
                SelectedDomain: "inventory",
                FinalText: null,
                Usage: new InventoryTokenUsage(2, 1, InventoryTokenUsageKind.Actual)
            )
        );
        harness.Model.EnqueueResult(
            new InventoryTurnModelStepResult(
                Proposal: new InventoryToolCallProposal(
                    CallId: "rcpt-hidden-valid",
                    ToolName: InventoryToolNames.RecordReceipt,
                    ArgumentsJson: """{"originalName":"Pilsner","amount":1,"unit":"kg"}"""
                ),
                FinalText: null,
                Usage: new InventoryTokenUsage(3, 2, InventoryTokenUsageKind.Actual)
            )
        );

        var result = await harness.Handler.HandleAsync(
            CreateEnvelope(text: "Add 1 kg Pilsner", trustedContext: null),
            CreateControls(
                inventoryGroupEnabled: true,
                writesEnabled: true,
                mutationIdempotencyKey: serverIdempotencyKey,
                canonicalGroupEnabled: true
            )
        );

        var modelReq = Assert.Single(harness.Model.RecordedCalls).Request;
        Assert.DoesNotContain(
            modelReq.AvailableTools,
            t => t.Name == InventoryToolNames.RecordReceipt
        );
        Assert.Equal(InventoryTurnOutcome.ProposalRejected, result.Outcome);
        Assert.Equal(InventoryToolBindingErrorCode.ToolNotAvailable, result.BindingErrorCode);
        Assert.Equal(0, customBinder.BindCallCount);
        Assert.Empty(harness.ReceiptCommands.ReceiptCalls);
        Assert.Equal(0, result.ToolCallsDispatched);
    }

    [Fact]
    public async Task C1_WrongGroupAndPolicyMismatchAndExactOrdinalCaseOrPadding_RejectedBeforeBind()
    {
        var inner = new InventoryToolBinder();
        var detailed = inner
            .DiscoverTools(new InventoryToolPolicy(InventoryGroupEnabled: true))
            .Single(t => t.Name == InventoryToolNames.GetDetailed);
        var receipt = inner
            .DiscoverTools(
                new InventoryToolPolicy(InventoryGroupEnabled: true, MutationsPermitted: true)
            )
            .Single(t => t.Name == InventoryToolNames.RecordReceipt);
        var wrongGroupDetailed = detailed with { Group = "recipes" };
        var customBinder = new ScriptedDiscoverBinder(
            inner,
            discoverHandler: (_, _) => [wrongGroupDetailed, receipt]
        );
        var harness = CreateHarness(
            ownerUserId,
            canMutateDomain: false,
            binderOverride: customBinder
        );

        harness.Discovery.EnqueueResult(
            new InventoryDomainDiscoveryResult(
                SelectedDomain: null,
                FinalText: "No valid tools.",
                Usage: new InventoryTokenUsage(1, 1, InventoryTokenUsageKind.Actual)
            )
        );

        var noOfferResult = await harness.Handler.HandleAsync(
            CreateEnvelope(text: "Stock?"),
            CreateControls(
                inventoryGroupEnabled: true,
                writesEnabled: true,
                mutationIdempotencyKey: serverIdempotencyKey,
                canonicalGroupEnabled: false
            )
        );

        Assert.Equal(InventoryTurnOutcome.TextReply, noOfferResult.Outcome);
        Assert.Empty(Assert.Single(harness.Discovery.RecordedCalls).Request.AvailableDomains);

        var dupBinder = new ScriptedDiscoverBinder(
            inner,
            discoverHandler: (_, _) => [detailed, detailed]
        );
        var ordinalHarness = CreateHarness(
            ownerUserId,
            canMutateDomain: false,
            binderOverride: dupBinder
        );
        ordinalHarness.Discovery.EnqueueResult(
            new InventoryDomainDiscoveryResult(
                SelectedDomain: "inventory",
                FinalText: null,
                Usage: new InventoryTokenUsage(1, 1, InventoryTokenUsageKind.Actual)
            )
        );
        ordinalHarness.Model.EnqueueResult(
            new InventoryTurnModelStepResult(
                Proposal: new InventoryToolCallProposal(
                    CallId: "det-padded",
                    ToolName: InventoryToolNames.GetDetailed + " ",
                    ArgumentsJson: "{}"
                ),
                FinalText: null,
                Usage: new InventoryTokenUsage(2, 1, InventoryTokenUsageKind.Actual)
            )
        );

        var ordinalResult = await ordinalHarness.Handler.HandleAsync(
            CreateEnvelope(text: "Stock?"),
            CreateControls(inventoryGroupEnabled: true, canonicalGroupEnabled: false)
        );

        Assert.Single(ordinalHarness.Model.RecordedCalls[0].Request.AvailableTools);
        Assert.Equal(InventoryTurnOutcome.ProposalRejected, ordinalResult.Outcome);
        Assert.Equal(
            InventoryToolBindingErrorCode.ToolNotAvailable,
            ordinalResult.BindingErrorCode
        );
        Assert.Equal(0, dupBinder.BindCallCount);
    }

    private static ToolDefinition CreateUnknownRecipeTool() =>
        new(
            Name: "recipe_list",
            Group: "recipes",
            Description: "List recipes.",
            IsMutation: false,
            Parameters: new ToolObjectSchema(
                new ReadOnlyDictionary<string, ToolPropertySchema>(
                    new Dictionary<string, ToolPropertySchema>()
                ),
                Array.Empty<string>()
            )
        );

    private static DiscoveryTestHarness CreateHarness(
        Guid userId,
        bool canMutateDomain,
        IInventoryToolBinder? binderOverride = null
    )
    {
        var actorContext = new StubActorContext(userId, canMutateDomain);
        var queries = new RecordingInventoryQueries();
        var packageQueries = new RecordingInventoryPackageQueries();
        var receiptCommands = new RecordingInventoryReceiptCommands();
        var canonicalQueries = new RecordingCanonicalIngredientQueries();
        var binder = binderOverride ?? new InventoryToolBinder();
        var adapter = new InventoryToolAdapter(
            queries,
            packageQueries,
            receiptCommands,
            actorContext
        );
        var model = new ScriptedInventoryTurnModel();
        var discovery = new ScriptedInventoryDomainDiscoveryModel();
        var handler = new InventoryTextTurnHandler(
            actorContext,
            binder,
            adapter,
            canonicalQueries,
            model,
            discovery
        );
        return new DiscoveryTestHarness(
            handler,
            queries,
            packageQueries,
            receiptCommands,
            canonicalQueries,
            model,
            discovery
        );
    }

    private static InventoryVerifiedTurnEnvelope CreateEnvelope(
        Guid? correlationId = null,
        Guid? resolvedUserId = null,
        bool isAllowed = true,
        bool isActive = true,
        InventoryTurnUpdateKind updateKind = InventoryTurnUpdateKind.TextMessage,
        string? text = "Сколько у меня Magnum?",
        InventoryTurnConversationScope? conversationScope = null,
        InventoryTrustedTurnContext? trustedContext = null
    ) =>
        new(
            CorrelationId: correlationId ?? Guid.NewGuid(),
            ResolvedUserId: resolvedUserId ?? ownerUserId,
            IsIdentityAllowed: isAllowed,
            IsIdentityActive: isActive,
            UpdateKind: updateKind,
            Text: text,
            ConversationScope: conversationScope,
            TrustedContext: trustedContext
        );

    private static InventoryTurnControls CreateControls(
        bool inventoryGroupEnabled = true,
        bool writesEnabled = false,
        string? mutationIdempotencyKey = null,
        int maxModelSteps = 5,
        int maxToolCalls = 5,
        int totalTokenBudget = 500,
        bool canonicalGroupEnabled = false
    ) =>
        new(
            InventoryGroupEnabled: inventoryGroupEnabled,
            WritesEnabled: writesEnabled,
            MutationIdempotencyKey: mutationIdempotencyKey,
            MaxModelSteps: maxModelSteps,
            MaxToolCalls: maxToolCalls,
            TotalTokenBudget: totalTokenBudget,
            CanonicalGroupEnabled: canonicalGroupEnabled
        );

    private static CanonicalIngredientSearchPage CreateUniquePage(
        Guid canonicalId,
        string? kind,
        string name
    ) =>
        new(
            Items:
            [
                new CanonicalIngredientCandidate(
                    Ingredient: new IngredientIdentity(kind, canonicalId),
                    Name: name,
                    ParentIngredient: null,
                    ParentName: null,
                    IsActive: true
                ),
            ],
            Query: new CanonicalIngredientSearchQuery(name),
            TotalRows: 1,
            HasMore: false,
            MatchStatus: CanonicalIngredientMatchStatus.Unique
        );

    private static InventoryDetailedPage CreateDetailedPage(
        Guid canonicalIngredientId,
        decimal amount,
        string unit,
        string name
    ) =>
        new(
            Items:
            [
                new InventoryIngredientBalance(
                    Ingredient: new IngredientIdentity(
                        CanonicalIngredientId: canonicalIngredientId
                    ),
                    InventoryItemId: null,
                    Name: name,
                    Unit: unit,
                    Amount: amount,
                    PackageCount: 1
                ),
            ],
            Query: new InventoryDetailedQuery(),
            TotalRows: 1,
            HasMore: false
        );

    private sealed class EmptyToolsBinder : IInventoryToolBinder
    {
        public IReadOnlyList<ToolDefinition> DiscoverTools(InventoryToolPolicy policy) =>
            Array.Empty<ToolDefinition>();

        public InventoryToolBindingResult Bind(
            InventoryToolPolicy policy,
            string? toolName,
            string? argumentsJson
        ) =>
            InventoryToolBindingResult.Failure(
                InventoryToolBindingErrorCode.ToolNotAvailable,
                null,
                "No tools available."
            );
    }

    private sealed class ExtraGroupToolBinder : IInventoryToolBinder
    {
        private readonly IInventoryToolBinder inner;
        private readonly ToolDefinition extraTool;

        public ExtraGroupToolBinder(IInventoryToolBinder inner, ToolDefinition extraTool)
        {
            this.inner = inner;
            this.extraTool = extraTool;
        }

        public IReadOnlyList<ToolDefinition> DiscoverTools(InventoryToolPolicy policy)
        {
            var baseTools = this.inner.DiscoverTools(policy);
            return [.. baseTools, this.extraTool];
        }

        public InventoryToolBindingResult Bind(
            InventoryToolPolicy policy,
            string? toolName,
            string? argumentsJson
        ) => this.inner.Bind(policy, toolName, argumentsJson);
    }

    private sealed class RecordingExtraGroupToolBinder : IInventoryToolBinder
    {
        private readonly IInventoryToolBinder inner;
        private readonly ToolDefinition extraTool;

        public RecordingExtraGroupToolBinder(IInventoryToolBinder inner, ToolDefinition extraTool)
        {
            this.inner = inner;
            this.extraTool = extraTool;
        }

        public int DiscoverCallCount { get; private set; }

        public int BindCallCount { get; private set; }

        public IReadOnlyList<ToolDefinition> DiscoverTools(InventoryToolPolicy policy)
        {
            this.DiscoverCallCount++;
            var baseTools = this.inner.DiscoverTools(policy);
            return [.. baseTools, this.extraTool];
        }

        public InventoryToolBindingResult Bind(
            InventoryToolPolicy policy,
            string? toolName,
            string? argumentsJson
        )
        {
            this.BindCallCount++;
            return this.inner.Bind(policy, toolName, argumentsJson);
        }
    }

    private sealed class ScriptedDiscoverBinder : IInventoryToolBinder
    {
        private readonly IInventoryToolBinder inner;
        private readonly Func<
            int,
            InventoryToolPolicy,
            IReadOnlyList<ToolDefinition>
        > discoverHandler;

        public ScriptedDiscoverBinder(
            IInventoryToolBinder inner,
            Func<int, InventoryToolPolicy, IReadOnlyList<ToolDefinition>> discoverHandler
        )
        {
            this.inner = inner;
            this.discoverHandler = discoverHandler;
        }

        public int DiscoverCallCount { get; private set; }

        public int BindCallCount { get; private set; }

        public IReadOnlyList<ToolDefinition> DiscoverTools(InventoryToolPolicy policy)
        {
            this.DiscoverCallCount++;
            return this.discoverHandler(this.DiscoverCallCount, policy);
        }

        public InventoryToolBindingResult Bind(
            InventoryToolPolicy policy,
            string? toolName,
            string? argumentsJson
        )
        {
            this.BindCallCount++;
            return this.inner.Bind(policy, toolName, argumentsJson);
        }
    }

    private sealed class ScriptedInventoryDomainDiscoveryModel : IInventoryDomainDiscoveryModel
    {
        private readonly Queue<
            Func<
                InventoryDomainDiscoveryRequest,
                CancellationToken,
                Task<InventoryDomainDiscoveryResult>
            >
        > steps = new();

        private readonly List<(
            InventoryDomainDiscoveryRequest Request,
            CancellationToken Token
        )> recordedCalls = [];

        public IReadOnlyList<(
            InventoryDomainDiscoveryRequest Request,
            CancellationToken Token
        )> RecordedCalls => this.recordedCalls;

        public void EnqueueResult(InventoryDomainDiscoveryResult result)
        {
            this.steps.Enqueue((_, _) => Task.FromResult(result));
        }

        public void EnqueueStep(
            Func<
                InventoryDomainDiscoveryRequest,
                CancellationToken,
                Task<InventoryDomainDiscoveryResult>
            > step
        )
        {
            this.steps.Enqueue(step);
        }

        public Task<InventoryDomainDiscoveryResult> SelectDomainAsync(
            InventoryDomainDiscoveryRequest request,
            CancellationToken cancellationToken = default
        )
        {
            this.recordedCalls.Add((request, cancellationToken));
            if (this.steps.Count > 0)
            {
                return this.steps.Dequeue()(request, cancellationToken);
            }

            throw new InvalidOperationException("No scripted discovery step was configured.");
        }
    }

    private sealed record DiscoveryTestHarness(
        InventoryTextTurnHandler Handler,
        RecordingInventoryQueries Queries,
        RecordingInventoryPackageQueries PackageQueries,
        RecordingInventoryReceiptCommands ReceiptCommands,
        RecordingCanonicalIngredientQueries CanonicalQueries,
        ScriptedInventoryTurnModel Model,
        ScriptedInventoryDomainDiscoveryModel Discovery
    );
}
