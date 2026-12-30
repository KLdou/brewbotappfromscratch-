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

public sealed class InventoryTurnContextTests
{
    private static readonly Guid ownerUserId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid foreignUserId = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly Guid magnumCanonicalId = Guid.Parse(
        "05df9845-6c03-4be8-ba7c-000000000001"
    );
    private static readonly Guid pilsnerCanonicalId = Guid.Parse(
        "05df9845-6c03-4be8-ba7c-000000000002"
    );
    private static readonly Guid packageAId = Guid.Parse("05df9845-6c03-4be8-ba7c-000000000003");
    private static readonly Guid packageBId = Guid.Parse("05df9845-6c03-4be8-ba7c-000000000004");

    private static readonly InventoryKnownIngredient magnumIngredient = new(
        CanonicalIngredientId: magnumCanonicalId,
        IngredientKind: "Hop",
        Name: "Magnum"
    );

    private static readonly InventoryKnownIngredient pilsnerIngredient = new(
        CanonicalIngredientId: pilsnerCanonicalId,
        IngredientKind: "Malt",
        Name: "Pilsner"
    );

    private static readonly InventoryTurnConversationScope defaultScope = new(
        BotKey: "bot-main",
        ChatKey: "chat-42",
        ChannelOrThreadKey: "thread-7"
    );

    [Fact]
    public async Task Seed_MagnumKnownIngredient_ProjectsKnownIngredientRestrictsDiscoveryAndReturns230gStock()
    {
        var harness = CreateHarness(ownerUserId, canMutateDomain: false);
        var detailedPage = CreateDetailedPage(magnumCanonicalId, "Hop", "Magnum", 230m, "g", 2);
        harness.Queries.DetailedHandler = (_, _) =>
            Task.FromResult(QueryResult<InventoryDetailedPage>.Success(detailedPage));

        harness.Model.EnqueueStep(
            (request, _) =>
            {
                var projected = Assert.IsType<KnownIngredientModelContext>(request.Context);
                Assert.Equal(magnumIngredient, projected.Ingredient);
                Assert.Equal(
                    [InventoryToolNames.GetDetailed],
                    request.AvailableTools.Select(t => t.Name)
                );
                Assert.Empty(request.ToolObservations);

                return Task.FromResult(
                    new InventoryTurnModelStepResult(
                        Proposal: new InventoryToolCallProposal(
                            CallId: "q-magnum-1",
                            ToolName: InventoryToolNames.GetDetailed,
                            ArgumentsJson: $$"""{"ingredients":[{"canonicalIngredientId":"{{magnumCanonicalId}}","ingredientKind":"Hop"}]}"""
                        ),
                        FinalText: null,
                        Usage: new InventoryTokenUsage(30, 15, InventoryTokenUsageKind.Actual)
                    )
                );
            }
        );

        harness.Model.EnqueueStep(
            (request, _) =>
            {
                var projected = Assert.IsType<KnownIngredientModelContext>(request.Context);
                Assert.Equal(magnumIngredient, projected.Ingredient);
                var obs = Assert.Single(request.ToolObservations);
                var detailedObs = Assert.IsType<InventoryDetailedToolObservation>(obs);
                Assert.Equal(230m, detailedObs.Page.Items[0].Amount);
                Assert.Equal("g", detailedObs.Page.Items[0].Unit);

                return Task.FromResult(
                    new InventoryTurnModelStepResult(
                        Proposal: null,
                        FinalText: "Осталось 230 г Magnum.",
                        Usage: new InventoryTokenUsage(40, 10, InventoryTokenUsageKind.Actual)
                    )
                );
            }
        );

        var context = new InventoryTrustedTurnContext(
            OwnerUserId: ownerUserId,
            ConversationScope: defaultScope,
            Selection: new KnownIngredientTurnSelection(magnumIngredient)
        );

        var result = await harness.Handler.HandleAsync(
            CreateEnvelope(
                text: "Сколько у меня Magnum?",
                scope: defaultScope,
                trustedContext: context
            ),
            CreateControls(
                inventoryGroupEnabled: true,
                writesEnabled: false,
                canonicalGroupEnabled: true
            )
        );

        Assert.Equal(InventoryTurnOutcome.TextReply, result.Outcome);
        Assert.Equal("Осталось 230 г Magnum.", result.ReplyText);
        Assert.Same(detailedPage, result.DetailedPage);
        Assert.Equal(230m, result.DetailedPage!.Items[0].Amount);
        Assert.Equal("g", result.DetailedPage.Items[0].Unit);
        Assert.Equal(2, result.ModelStepsExecuted);
        Assert.Equal(1, result.ToolCallsDispatched);
        var queryCall = Assert.Single(harness.Queries.DetailedCalls);
        var filter = Assert.Single(queryCall.Query.Ingredients!);
        Assert.Equal(magnumCanonicalId, filter.CanonicalIngredientId);
        Assert.Equal("Hop", filter.IngredientKind);
        Assert.Empty(harness.CanonicalQueries.SearchCalls);
        Assert.Empty(harness.PackageQueries.HistoryCalls);
        Assert.Empty(harness.ReceiptCommands.ReceiptCalls);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Seed_SelectedPackageB_InBothCandidateOrders_ProjectsSelectedIdOnlyAndDispatchesHistoryB(
        bool reversedOrder
    )
    {
        var harness = CreateHarness(ownerUserId, canMutateDomain: true);
        var historyPage = CreatePackageHistoryPage(packageBId);
        harness.PackageQueries.HistoryHandler = (_, _) =>
            Task.FromResult(QueryResult<InventoryPackageHistoryPage>.Success(historyPage));

        harness.Model.EnqueueStep(
            (request, _) =>
            {
                var projected = Assert.IsType<SelectedPackageModelContext>(request.Context);
                Assert.Equal(packageBId, projected.SelectedPackageId);
                Assert.Equal(
                    [InventoryToolNames.ListPackageHistory],
                    request.AvailableTools.Select(t => t.Name)
                );

                return Task.FromResult(
                    new InventoryTurnModelStepResult(
                        Proposal: new InventoryToolCallProposal(
                            CallId: "hist-b-1",
                            ToolName: InventoryToolNames.ListPackageHistory,
                            ArgumentsJson: $$"""{"packageId":"{{packageBId}}"}"""
                        ),
                        FinalText: null,
                        Usage: new InventoryTokenUsage(25, 12, InventoryTokenUsageKind.Actual)
                    )
                );
            }
        );

        harness.Model.EnqueueStep(
            (request, _) =>
            {
                var obs = Assert.IsType<InventoryPackageHistoryToolObservation>(
                    Assert.Single(request.ToolObservations)
                );
                Assert.Equal(packageBId, obs.Page.PackageId);

                return Task.FromResult(
                    new InventoryTurnModelStepResult(
                        Proposal: null,
                        FinalText: $"История упаковки {packageBId}.",
                        Usage: new InventoryTokenUsage(30, 12, InventoryTokenUsageKind.Actual)
                    )
                );
            }
        );

        Guid[] knownPackages = reversedOrder ? [packageBId, packageAId] : [packageAId, packageBId];
        var context = new InventoryTrustedTurnContext(
            OwnerUserId: ownerUserId,
            ConversationScope: defaultScope,
            Selection: new SelectedPackageTurnSelection(
                SelectedPackageId: packageBId,
                KnownPackageIds: knownPackages
            )
        );

        var result = await harness.Handler.HandleAsync(
            CreateEnvelope(
                text: "Покажи историю этой упаковки",
                scope: defaultScope,
                trustedContext: context
            ),
            CreateControls(
                inventoryGroupEnabled: true,
                writesEnabled: true,
                mutationIdempotencyKey: "srv-key-pkg-1",
                canonicalGroupEnabled: true
            )
        );

        Assert.Equal(InventoryTurnOutcome.TextReply, result.Outcome);
        Assert.Contains(packageBId.ToString(), result.ReplyText);
        Assert.Same(historyPage, result.PackageHistoryPage);
        Assert.Equal(packageBId, result.PackageHistoryPage!.PackageId);
        var historyCall = Assert.Single(harness.PackageQueries.HistoryCalls);
        Assert.Equal(packageBId, historyCall.Query.PackageId);
        Assert.Empty(harness.Queries.DetailedCalls);
        Assert.Empty(harness.ReceiptCommands.ReceiptCalls);
        Assert.Empty(harness.CanonicalQueries.SearchCalls);
    }

    [Fact]
    public async Task Seed_KnownIngredientReceipt_DispatchesReceiptWithServerKeyAndQuantity()
    {
        var harness = CreateHarness(ownerUserId, canMutateDomain: true);
        var receiptResult = CreateReceiptResult(1m, "kg");
        harness.ReceiptCommands.ReceiptHandler = (_, _) =>
            Task.FromResult(CommandResult<RecordInventoryReceiptResult>.Success(receiptResult));

        harness.Model.EnqueueStep(
            (request, _) =>
            {
                var projected = Assert.IsType<KnownIngredientModelContext>(request.Context);
                Assert.Equal(pilsnerIngredient, projected.Ingredient);
                Assert.Equal(
                    [InventoryToolNames.GetDetailed, InventoryToolNames.RecordReceipt],
                    request.AvailableTools.Select(t => t.Name)
                );

                return Task.FromResult(
                    new InventoryTurnModelStepResult(
                        Proposal: new InventoryToolCallProposal(
                            CallId: "rec-pilsner-1",
                            ToolName: InventoryToolNames.RecordReceipt,
                            ArgumentsJson: $$"""{"originalName":"Pilsner","amount":1,"unit":"kg","canonicalIngredientId":"{{pilsnerCanonicalId}}"}"""
                        ),
                        FinalText: null,
                        Usage: new InventoryTokenUsage(28, 16, InventoryTokenUsageKind.Actual)
                    )
                );
            }
        );

        var context = new InventoryTrustedTurnContext(
            OwnerUserId: ownerUserId,
            ConversationScope: defaultScope,
            Selection: new KnownIngredientTurnSelection(pilsnerIngredient)
        );

        var result = await harness.Handler.HandleAsync(
            CreateEnvelope(
                text: "Купил 1 кг солода Pilsner",
                scope: defaultScope,
                trustedContext: context
            ),
            CreateControls(
                inventoryGroupEnabled: true,
                writesEnabled: true,
                mutationIdempotencyKey: "srv-key-receipt-pilsner",
                canonicalGroupEnabled: true
            )
        );

        Assert.Equal(InventoryTurnOutcome.ReceiptCommitted, result.Outcome);
        Assert.Same(receiptResult, result.CommittedReceipt);
        Assert.Equal(1m, result.CommittedReceipt!.ReceivedAmount);
        Assert.Equal("kg", result.CommittedReceipt.Unit);
        var receiptCall = Assert.Single(harness.ReceiptCommands.ReceiptCalls);
        Assert.Equal("srv-key-receipt-pilsner", receiptCall.Command.IdempotencyKey);
        Assert.Equal(pilsnerCanonicalId, receiptCall.Command.CanonicalIngredientId);
        Assert.Equal("Pilsner", receiptCall.Command.OriginalName);
        Assert.Equal(1m, receiptCall.Command.Amount);
        Assert.Equal("kg", receiptCall.Command.Unit);
        Assert.Empty(harness.CanonicalQueries.SearchCalls);
    }

    [Fact]
    public async Task Seed_MissingQuantityWithoutContext_EndsWithClarificationTextReplyAndZeroWrites()
    {
        var harness = CreateHarness(ownerUserId, canMutateDomain: true);
        harness.Model.EnqueueStep(
            (request, _) =>
            {
                Assert.Null(request.Context);
                return Task.FromResult(
                    new InventoryTurnModelStepResult(
                        Proposal: null,
                        FinalText: "Сколько Pilsner купили и в каких единицах?",
                        Usage: new InventoryTokenUsage(20, 10, InventoryTokenUsageKind.Actual)
                    )
                );
            }
        );

        var result = await harness.Handler.HandleAsync(
            CreateEnvelope(text: "Купил Pilsner", scope: defaultScope, trustedContext: null),
            CreateControls(
                inventoryGroupEnabled: true,
                writesEnabled: true,
                mutationIdempotencyKey: "srv-key-missing-qty"
            )
        );

        Assert.Equal(InventoryTurnOutcome.TextReply, result.Outcome);
        Assert.Equal("Сколько Pilsner купили и в каких единицах?", result.ReplyText);
        Assert.Equal(0, result.ToolCallsDispatched);
        Assert.Empty(harness.ReceiptCommands.ReceiptCalls);
        Assert.Empty(harness.Queries.DetailedCalls);
    }

    [Fact]
    public async Task Seed_ThanksWithKnownIngredientContext_EndsWithoutToolCallsAndProjectsNoStaleStock()
    {
        var harness = CreateHarness(ownerUserId, canMutateDomain: false);
        harness.Model.EnqueueStep(
            (request, _) =>
            {
                var projected = Assert.IsType<KnownIngredientModelContext>(request.Context);
                Assert.Equal(magnumIngredient, projected.Ingredient);
                Assert.Empty(request.ToolObservations);

                return Task.FromResult(
                    new InventoryTurnModelStepResult(
                        Proposal: null,
                        FinalText: "Пожалуйста!",
                        Usage: new InventoryTokenUsage(15, 5, InventoryTokenUsageKind.Actual)
                    )
                );
            }
        );

        var context = new InventoryTrustedTurnContext(
            OwnerUserId: ownerUserId,
            ConversationScope: defaultScope,
            Selection: new KnownIngredientTurnSelection(magnumIngredient)
        );

        var result = await harness.Handler.HandleAsync(
            CreateEnvelope(text: "Спасибо", scope: defaultScope, trustedContext: context),
            CreateControls(inventoryGroupEnabled: true, writesEnabled: false)
        );

        Assert.Equal(InventoryTurnOutcome.TextReply, result.Outcome);
        Assert.Equal("Пожалуйста!", result.ReplyText);
        Assert.Equal(1, result.ModelStepsExecuted);
        Assert.Equal(0, result.ToolCallsDispatched);
        Assert.Empty(harness.Queries.DetailedCalls);
        Assert.Empty(harness.PackageQueries.HistoryCalls);
        Assert.Empty(harness.ReceiptCommands.ReceiptCalls);
    }

    [Fact]
    public async Task Seed_PendingReceiptClarificationFollowUp1Kg_RestrictsToReceiptAndCommits()
    {
        var harness = CreateHarness(ownerUserId, canMutateDomain: true);
        var receiptResult = CreateReceiptResult(1m, "kg");
        harness.ReceiptCommands.ReceiptHandler = (_, _) =>
            Task.FromResult(CommandResult<RecordInventoryReceiptResult>.Success(receiptResult));

        harness.Model.EnqueueStep(
            (request, _) =>
            {
                var projected = Assert.IsType<PendingReceiptClarificationModelContext>(
                    request.Context
                );
                Assert.Equal(pilsnerIngredient, projected.Ingredient);
                Assert.Equal(
                    [InventoryToolNames.RecordReceipt],
                    request.AvailableTools.Select(t => t.Name)
                );

                return Task.FromResult(
                    new InventoryTurnModelStepResult(
                        Proposal: new InventoryToolCallProposal(
                            CallId: "rec-followup-1",
                            ToolName: InventoryToolNames.RecordReceipt,
                            ArgumentsJson: $$"""{"originalName":"Pilsner","amount":1,"unit":"kg","canonicalIngredientId":"{{pilsnerCanonicalId}}","ingredientKind":"Malt"}"""
                        ),
                        FinalText: null,
                        Usage: new InventoryTokenUsage(24, 14, InventoryTokenUsageKind.Actual)
                    )
                );
            }
        );

        var context = new InventoryTrustedTurnContext(
            OwnerUserId: ownerUserId,
            ConversationScope: defaultScope,
            Selection: new PendingReceiptClarificationTurnSelection(pilsnerIngredient)
        );

        var result = await harness.Handler.HandleAsync(
            CreateEnvelope(text: "1 кг", scope: defaultScope, trustedContext: context),
            CreateControls(
                inventoryGroupEnabled: true,
                writesEnabled: true,
                mutationIdempotencyKey: "srv-key-followup-1kg",
                canonicalGroupEnabled: true
            )
        );

        Assert.Equal(InventoryTurnOutcome.ReceiptCommitted, result.Outcome);
        Assert.Same(receiptResult, result.CommittedReceipt);
        var receiptCall = Assert.Single(harness.ReceiptCommands.ReceiptCalls);
        Assert.Equal("srv-key-followup-1kg", receiptCall.Command.IdempotencyKey);
        Assert.Equal(pilsnerCanonicalId, receiptCall.Command.CanonicalIngredientId);
        Assert.Equal("Malt", receiptCall.Command.IngredientKind);
        Assert.Equal(1m, receiptCall.Command.Amount);
        Assert.Equal("kg", receiptCall.Command.Unit);
    }

    [Fact]
    public async Task Seed_UnresolvedMagnumWithoutContext_PreservesCanonicalSearchToDetailedFlow()
    {
        var harness = CreateHarness(ownerUserId, canMutateDomain: false);
        var searchPage = new CanonicalIngredientSearchPage(
            Items:
            [
                new CanonicalIngredientCandidate(
                    Ingredient: new IngredientIdentity("Hop", magnumCanonicalId),
                    Name: "Magnum",
                    ParentIngredient: null,
                    ParentName: null,
                    IsActive: true
                ),
            ],
            Query: new CanonicalIngredientSearchQuery("Magnum"),
            TotalRows: 1,
            HasMore: false,
            MatchStatus: CanonicalIngredientMatchStatus.Unique
        );
        var detailedPage = CreateDetailedPage(magnumCanonicalId, "Hop", "Magnum", 230m, "g", 2);
        harness.CanonicalQueries.SearchHandler = (_, _) =>
            Task.FromResult(QueryResult<CanonicalIngredientSearchPage>.Success(searchPage));
        harness.Queries.DetailedHandler = (_, _) =>
            Task.FromResult(QueryResult<InventoryDetailedPage>.Success(detailedPage));

        harness.Model.EnqueueStep(
            (request, _) =>
            {
                Assert.Null(request.Context);
                return Task.FromResult(
                    new InventoryTurnModelStepResult(
                        Proposal: new InventoryToolCallProposal(
                            CallId: "search-magnum-1",
                            ToolName: InventoryToolNames.CanonicalSearchIngredients,
                            ArgumentsJson: """{"text":"Magnum"}"""
                        ),
                        FinalText: null,
                        Usage: new InventoryTokenUsage(20, 10, InventoryTokenUsageKind.Actual)
                    )
                );
            }
        );

        harness.Model.EnqueueStep(
            (request, _) =>
            {
                Assert.Null(request.Context);
                return Task.FromResult(
                    new InventoryTurnModelStepResult(
                        Proposal: new InventoryToolCallProposal(
                            CallId: "detailed-magnum-2",
                            ToolName: InventoryToolNames.GetDetailed,
                            ArgumentsJson: $$"""{"ingredients":[{"canonicalIngredientId":"{{magnumCanonicalId}}"}]}"""
                        ),
                        FinalText: null,
                        Usage: new InventoryTokenUsage(25, 10, InventoryTokenUsageKind.Actual)
                    )
                );
            }
        );

        harness.Model.EnqueueResult(
            new InventoryTurnModelStepResult(
                Proposal: null,
                FinalText: "Осталось 230 г Magnum.",
                Usage: new InventoryTokenUsage(30, 10, InventoryTokenUsageKind.Actual)
            )
        );

        var result = await harness.Handler.HandleAsync(
            CreateEnvelope(
                text: "Сколько у меня Magnum?",
                scope: defaultScope,
                trustedContext: null
            ),
            CreateControls(
                inventoryGroupEnabled: true,
                writesEnabled: false,
                canonicalGroupEnabled: true
            )
        );

        Assert.Equal(InventoryTurnOutcome.TextReply, result.Outcome);
        Assert.Equal("Осталось 230 г Magnum.", result.ReplyText);
        Assert.Same(detailedPage, result.DetailedPage);
        Assert.Equal(2, result.ToolCallsDispatched);
        Assert.Single(harness.CanonicalQueries.SearchCalls);
        Assert.Single(harness.Queries.DetailedCalls);
    }

    [Theory]
    [InlineData("other-bot", "chat-42", "thread-7")]
    [InlineData("bot-main", "chat-99", "thread-7")]
    [InlineData("bot-main", "chat-42", "thread-9")]
    [InlineData("BOT-MAIN", "chat-42", "thread-7")]
    [InlineData("bot-main ", "chat-42", "thread-7")]
    public async Task Adversarial_ScopeMismatch_RejectsBeforeModelOrTools(
        string contextBot,
        string contextChat,
        string contextThread
    )
    {
        var harness = CreateHarness(ownerUserId, canMutateDomain: true);
        var context = new InventoryTrustedTurnContext(
            OwnerUserId: ownerUserId,
            ConversationScope: new InventoryTurnConversationScope(
                contextBot,
                contextChat,
                contextThread
            ),
            Selection: new KnownIngredientTurnSelection(magnumIngredient)
        );

        var result = await harness.Handler.HandleAsync(
            CreateEnvelope(
                text: "Сколько у меня Magnum?",
                scope: defaultScope,
                trustedContext: context
            ),
            CreateControls(writesEnabled: true, mutationIdempotencyKey: "srv-key-scope")
        );

        Assert.Equal(InventoryTurnOutcome.PermissionDenied, result.Outcome);
        Assert.Equal(0, result.ModelStepsExecuted);
        Assert.Equal(0, result.ToolCallsDispatched);
        Assert.Empty(harness.Model.RecordedCalls);
        Assert.Empty(harness.Queries.DetailedCalls);
        Assert.Empty(harness.ReceiptCommands.ReceiptCalls);
    }

    [Fact]
    public async Task Adversarial_ForeignOrEmptyContextOwner_RejectsBeforeModelOrTools()
    {
        var harness = CreateHarness(ownerUserId, canMutateDomain: true);

        var foreignContext = new InventoryTrustedTurnContext(
            OwnerUserId: foreignUserId,
            ConversationScope: defaultScope,
            Selection: new KnownIngredientTurnSelection(magnumIngredient)
        );
        var foreignResult = await harness.Handler.HandleAsync(
            CreateEnvelope(
                text: "Сколько у меня Magnum?",
                scope: defaultScope,
                trustedContext: foreignContext
            ),
            CreateControls(writesEnabled: true, mutationIdempotencyKey: "srv-key-owner")
        );

        var emptyOwnerContext = new InventoryTrustedTurnContext(
            OwnerUserId: Guid.Empty,
            ConversationScope: defaultScope,
            Selection: new KnownIngredientTurnSelection(magnumIngredient)
        );
        var emptyResult = await harness.Handler.HandleAsync(
            CreateEnvelope(
                text: "Сколько у меня Magnum?",
                scope: defaultScope,
                trustedContext: emptyOwnerContext
            ),
            CreateControls(writesEnabled: true, mutationIdempotencyKey: "srv-key-owner")
        );

        Assert.Equal(InventoryTurnOutcome.PermissionDenied, foreignResult.Outcome);
        Assert.Equal(InventoryTurnOutcome.PermissionDenied, emptyResult.Outcome);
        Assert.Empty(harness.Model.RecordedCalls);
        Assert.Empty(harness.Queries.DetailedCalls);
        Assert.Empty(harness.ReceiptCommands.ReceiptCalls);
    }

    [Fact]
    public async Task Adversarial_MissingOrIncompleteScopeWhenContextSupplied_RejectsBeforeModelOrTools()
    {
        var harness = CreateHarness(ownerUserId, canMutateDomain: true);
        var validContext = new InventoryTrustedTurnContext(
            OwnerUserId: ownerUserId,
            ConversationScope: defaultScope,
            Selection: new KnownIngredientTurnSelection(magnumIngredient)
        );

        var noEnvelopeScope = await harness.Handler.HandleAsync(
            CreateEnvelope(
                text: "Сколько у меня Magnum?",
                scope: null,
                trustedContext: validContext
            ),
            CreateControls()
        );

        var blankEnvelopeThread = await harness.Handler.HandleAsync(
            CreateEnvelope(
                text: "Сколько у меня Magnum?",
                scope: new InventoryTurnConversationScope("bot-main", "chat-42", "   "),
                trustedContext: validContext
            ),
            CreateControls()
        );

        var noContextScope = await harness.Handler.HandleAsync(
            CreateEnvelope(
                text: "Сколько у меня Magnum?",
                scope: defaultScope,
                trustedContext: new InventoryTrustedTurnContext(
                    ownerUserId,
                    ConversationScope: null,
                    Selection: new KnownIngredientTurnSelection(magnumIngredient)
                )
            ),
            CreateControls()
        );

        Assert.Equal(InventoryTurnOutcome.InvalidRequest, noEnvelopeScope.Outcome);
        Assert.Equal(InventoryTurnOutcome.InvalidRequest, blankEnvelopeThread.Outcome);
        Assert.Equal(InventoryTurnOutcome.InvalidRequest, noContextScope.Outcome);
        Assert.Empty(harness.Model.RecordedCalls);
        Assert.Empty(harness.Queries.DetailedCalls);
    }

    [Fact]
    public async Task Adversarial_MissingOrInvalidSelection_ReturnsClarificationWithoutGuessing()
    {
        var harness = CreateHarness(ownerUserId, canMutateDomain: true);

        var nullSelection = await harness.Handler.HandleAsync(
            CreateEnvelope(
                text: "Покажи историю этой упаковки",
                scope: defaultScope,
                trustedContext: new InventoryTrustedTurnContext(
                    ownerUserId,
                    defaultScope,
                    Selection: null
                )
            ),
            CreateControls()
        );

        var missingSelectedPackage = await harness.Handler.HandleAsync(
            CreateEnvelope(
                text: "Покажи историю этой упаковки",
                scope: defaultScope,
                trustedContext: new InventoryTrustedTurnContext(
                    ownerUserId,
                    defaultScope,
                    Selection: new SelectedPackageTurnSelection(
                        SelectedPackageId: null,
                        KnownPackageIds: [packageAId, packageBId]
                    )
                )
            ),
            CreateControls()
        );

        var noBAmongCandidates = await harness.Handler.HandleAsync(
            CreateEnvelope(
                text: "Покажи историю этой упаковки",
                scope: defaultScope,
                trustedContext: new InventoryTrustedTurnContext(
                    ownerUserId,
                    defaultScope,
                    Selection: new SelectedPackageTurnSelection(
                        SelectedPackageId: packageBId,
                        KnownPackageIds: [packageAId]
                    )
                )
            ),
            CreateControls()
        );

        var emptyCandidateList = await harness.Handler.HandleAsync(
            CreateEnvelope(
                text: "Покажи историю этой упаковки",
                scope: defaultScope,
                trustedContext: new InventoryTrustedTurnContext(
                    ownerUserId,
                    defaultScope,
                    Selection: new SelectedPackageTurnSelection(
                        SelectedPackageId: packageBId,
                        KnownPackageIds: []
                    )
                )
            ),
            CreateControls()
        );

        var invalidIngredient = await harness.Handler.HandleAsync(
            CreateEnvelope(
                text: "Сколько у меня Magnum?",
                scope: defaultScope,
                trustedContext: new InventoryTrustedTurnContext(
                    ownerUserId,
                    defaultScope,
                    Selection: new KnownIngredientTurnSelection(
                        new InventoryKnownIngredient(magnumCanonicalId, "InvalidKind", "Magnum")
                    )
                )
            ),
            CreateControls()
        );

        Assert.Equal(InventoryTurnOutcome.ClarificationRequired, nullSelection.Outcome);
        Assert.Equal(
            InventoryTurnContextClarificationReason.MissingSelection,
            nullSelection.ContextClarificationReason
        );

        Assert.Equal(InventoryTurnOutcome.ClarificationRequired, missingSelectedPackage.Outcome);
        Assert.Equal(
            InventoryTurnContextClarificationReason.MissingSelectedPackage,
            missingSelectedPackage.ContextClarificationReason
        );

        Assert.Equal(InventoryTurnOutcome.ClarificationRequired, noBAmongCandidates.Outcome);
        Assert.Equal(
            InventoryTurnContextClarificationReason.UnknownSelectedPackage,
            noBAmongCandidates.ContextClarificationReason
        );

        Assert.Equal(InventoryTurnOutcome.ClarificationRequired, emptyCandidateList.Outcome);
        Assert.Equal(
            InventoryTurnContextClarificationReason.InvalidPackageCandidates,
            emptyCandidateList.ContextClarificationReason
        );

        Assert.Equal(InventoryTurnOutcome.ClarificationRequired, invalidIngredient.Outcome);
        Assert.Equal(
            InventoryTurnContextClarificationReason.InvalidKnownIngredient,
            invalidIngredient.ContextClarificationReason
        );

        Assert.Empty(harness.Model.RecordedCalls);
        Assert.Empty(harness.PackageQueries.HistoryCalls);
        Assert.Empty(harness.Queries.DetailedCalls);
    }

    [Fact]
    public async Task Adversarial_PackageContext_RejectsWrongPackageIdAndMutationSwitch()
    {
        var harness = CreateHarness(ownerUserId, canMutateDomain: true);
        var packageContext = new InventoryTrustedTurnContext(
            OwnerUserId: ownerUserId,
            ConversationScope: defaultScope,
            Selection: new SelectedPackageTurnSelection(
                SelectedPackageId: packageBId,
                KnownPackageIds: [packageAId, packageBId]
            )
        );

        harness.Model.EnqueueResult(
            new InventoryTurnModelStepResult(
                Proposal: new InventoryToolCallProposal(
                    CallId: "wrong-pkg-a",
                    ToolName: InventoryToolNames.ListPackageHistory,
                    ArgumentsJson: $$"""{"packageId":"{{packageAId}}"}"""
                ),
                FinalText: null,
                Usage: new InventoryTokenUsage(20, 10, InventoryTokenUsageKind.Actual)
            )
        );

        var wrongPkgResult = await harness.Handler.HandleAsync(
            CreateEnvelope(
                text: "Покажи историю этой упаковки",
                scope: defaultScope,
                trustedContext: packageContext
            ),
            CreateControls(writesEnabled: true, mutationIdempotencyKey: "srv-key-pkg-wrong")
        );

        Assert.Equal(InventoryTurnOutcome.ProposalRejected, wrongPkgResult.Outcome);
        Assert.Equal(
            InventoryToolBindingErrorCode.InvalidPropertyValue,
            wrongPkgResult.BindingErrorCode
        );
        var wrongPkgTrace = Assert.Single(wrongPkgResult.ProposalTrace);
        Assert.Equal(
            InventoryToolProposalOutcome.RejectedContextConstraintMismatch,
            wrongPkgTrace.Outcome
        );
        Assert.Empty(wrongPkgResult.DispatchTrace);

        harness.Model.EnqueueResult(
            new InventoryTurnModelStepResult(
                Proposal: new InventoryToolCallProposal(
                    CallId: "switch-to-receipt",
                    ToolName: InventoryToolNames.RecordReceipt,
                    ArgumentsJson: $$"""{"originalName":"Magnum","amount":1,"unit":"kg","canonicalIngredientId":"{{magnumCanonicalId}}"}"""
                ),
                FinalText: null,
                Usage: new InventoryTokenUsage(20, 10, InventoryTokenUsageKind.Actual)
            )
        );

        var mutationSwitchResult = await harness.Handler.HandleAsync(
            CreateEnvelope(
                text: "Покажи историю этой упаковки",
                scope: defaultScope,
                trustedContext: packageContext
            ),
            CreateControls(writesEnabled: true, mutationIdempotencyKey: "srv-key-pkg-switch")
        );

        Assert.Equal(InventoryTurnOutcome.ProposalRejected, mutationSwitchResult.Outcome);
        Assert.Equal(
            InventoryToolBindingErrorCode.ToolNotAvailable,
            mutationSwitchResult.BindingErrorCode
        );
        var switchTrace = Assert.Single(mutationSwitchResult.ProposalTrace);
        Assert.Equal(InventoryToolProposalOutcome.RejectedToolNotAvailable, switchTrace.Outcome);
        Assert.Empty(harness.PackageQueries.HistoryCalls);
        Assert.Empty(harness.ReceiptCommands.ReceiptCalls);
    }

    [Theory]
    [InlineData(
        """{"ingredients":[{"canonicalIngredientId":"05df9845-6c03-4be8-ba7c-000000000002"}]}"""
    )]
    [InlineData(
        """{"ingredients":[{"canonicalIngredientId":"05df9845-6c03-4be8-ba7c-000000000001","ingredientKind":"Malt"}]}"""
    )]
    [InlineData("""{}""")]
    public async Task Adversarial_KnownIngredientRead_RejectsWrongOrMissingIdOrKindWithoutReplacement(
        string argumentsJson
    )
    {
        var harness = CreateHarness(ownerUserId, canMutateDomain: false);
        harness.Model.EnqueueResult(
            new InventoryTurnModelStepResult(
                Proposal: new InventoryToolCallProposal(
                    CallId: "bad-read-1",
                    ToolName: InventoryToolNames.GetDetailed,
                    ArgumentsJson: argumentsJson
                ),
                FinalText: null,
                Usage: new InventoryTokenUsage(20, 10, InventoryTokenUsageKind.Actual)
            )
        );

        var context = new InventoryTrustedTurnContext(
            OwnerUserId: ownerUserId,
            ConversationScope: defaultScope,
            Selection: new KnownIngredientTurnSelection(magnumIngredient)
        );

        var result = await harness.Handler.HandleAsync(
            CreateEnvelope(
                text: "Сколько у меня Magnum?",
                scope: defaultScope,
                trustedContext: context
            ),
            CreateControls()
        );

        Assert.Equal(InventoryTurnOutcome.ProposalRejected, result.Outcome);
        Assert.Equal(InventoryToolBindingErrorCode.InvalidPropertyValue, result.BindingErrorCode);
        var trace = Assert.Single(result.ProposalTrace);
        Assert.Equal(InventoryToolProposalOutcome.RejectedContextConstraintMismatch, trace.Outcome);
        Assert.Equal(0, result.ToolCallsDispatched);
        Assert.Empty(harness.Queries.DetailedCalls);
    }

    [Theory]
    [InlineData(
        """{"originalName":"Magnum","amount":1,"unit":"kg","canonicalIngredientId":"05df9845-6c03-4be8-ba7c-000000000001"}"""
    )]
    [InlineData("""{"originalName":"Pilsner","amount":1,"unit":"kg"}""")]
    [InlineData(
        """{"originalName":"Pilsner","amount":1,"unit":"kg","canonicalIngredientId":"05df9845-6c03-4be8-ba7c-000000000002","ingredientKind":"Hop"}"""
    )]
    public async Task Adversarial_ReceiptContextViolations_RejectWithoutSilentWrites(
        string argumentsJson
    )
    {
        var harness = CreateHarness(ownerUserId, canMutateDomain: true);
        harness.Model.EnqueueResult(
            new InventoryTurnModelStepResult(
                Proposal: new InventoryToolCallProposal(
                    CallId: "bad-receipt-1",
                    ToolName: InventoryToolNames.RecordReceipt,
                    ArgumentsJson: argumentsJson
                ),
                FinalText: null,
                Usage: new InventoryTokenUsage(20, 10, InventoryTokenUsageKind.Actual)
            )
        );

        var context = new InventoryTrustedTurnContext(
            OwnerUserId: ownerUserId,
            ConversationScope: defaultScope,
            Selection: new PendingReceiptClarificationTurnSelection(pilsnerIngredient)
        );

        var result = await harness.Handler.HandleAsync(
            CreateEnvelope(text: "1 кг", scope: defaultScope, trustedContext: context),
            CreateControls(writesEnabled: true, mutationIdempotencyKey: "srv-key-no-silent-write")
        );

        Assert.Equal(InventoryTurnOutcome.ProposalRejected, result.Outcome);
        Assert.Equal(InventoryToolBindingErrorCode.InvalidPropertyValue, result.BindingErrorCode);
        var trace = Assert.Single(result.ProposalTrace);
        Assert.Equal(InventoryToolProposalOutcome.RejectedContextConstraintMismatch, trace.Outcome);
        Assert.Equal(0, result.ToolCallsDispatched);
        Assert.Empty(harness.ReceiptCommands.ReceiptCalls);
    }

    [Theory]
    [InlineData(
        """{"originalName":"Pilsner","unit":"kg","canonicalIngredientId":"05df9845-6c03-4be8-ba7c-000000000002"}"""
    )]
    [InlineData(
        """{"originalName":"Pilsner","amount":0,"unit":"kg","canonicalIngredientId":"05df9845-6c03-4be8-ba7c-000000000002"}"""
    )]
    public async Task Adversarial_PendingReceiptClarification_MissingOrInvalidAmountRejectedByBinderWithoutWrites(
        string argumentsJson
    )
    {
        var harness = CreateHarness(ownerUserId, canMutateDomain: true);
        harness.Model.EnqueueResult(
            new InventoryTurnModelStepResult(
                Proposal: new InventoryToolCallProposal(
                    CallId: "bad-amount-1",
                    ToolName: InventoryToolNames.RecordReceipt,
                    ArgumentsJson: argumentsJson
                ),
                FinalText: null,
                Usage: new InventoryTokenUsage(20, 10, InventoryTokenUsageKind.Actual)
            )
        );

        var context = new InventoryTrustedTurnContext(
            OwnerUserId: ownerUserId,
            ConversationScope: defaultScope,
            Selection: new PendingReceiptClarificationTurnSelection(pilsnerIngredient)
        );

        var result = await harness.Handler.HandleAsync(
            CreateEnvelope(text: "много", scope: defaultScope, trustedContext: context),
            CreateControls(writesEnabled: true, mutationIdempotencyKey: "srv-key-bad-amount")
        );

        Assert.Equal(InventoryTurnOutcome.ProposalRejected, result.Outcome);
        var trace = Assert.Single(result.ProposalTrace);
        Assert.Equal(InventoryToolProposalOutcome.RejectedInvalidArguments, trace.Outcome);
        Assert.Equal(0, result.ToolCallsDispatched);
        Assert.Empty(harness.ReceiptCommands.ReceiptCalls);
    }

    [Fact]
    public async Task Adversarial_KnownIngredientReceipt_WrongCanonicalIdRejectedWithoutSilentWrite()
    {
        var harness = CreateHarness(ownerUserId, canMutateDomain: true);
        harness.Model.EnqueueResult(
            new InventoryTurnModelStepResult(
                Proposal: new InventoryToolCallProposal(
                    CallId: "wrong-known-receipt",
                    ToolName: InventoryToolNames.RecordReceipt,
                    ArgumentsJson: $$"""{"originalName":"Magnum","amount":1,"unit":"kg","canonicalIngredientId":"{{magnumCanonicalId}}"}"""
                ),
                FinalText: null,
                Usage: new InventoryTokenUsage(20, 10, InventoryTokenUsageKind.Actual)
            )
        );

        var context = new InventoryTrustedTurnContext(
            OwnerUserId: ownerUserId,
            ConversationScope: defaultScope,
            Selection: new KnownIngredientTurnSelection(pilsnerIngredient)
        );

        var result = await harness.Handler.HandleAsync(
            CreateEnvelope(
                text: "Купил 1 кг солода Pilsner",
                scope: defaultScope,
                trustedContext: context
            ),
            CreateControls(writesEnabled: true, mutationIdempotencyKey: "srv-key-wrong-known-rec")
        );

        Assert.Equal(InventoryTurnOutcome.ProposalRejected, result.Outcome);
        Assert.Equal(InventoryToolBindingErrorCode.InvalidPropertyValue, result.BindingErrorCode);
        var trace = Assert.Single(result.ProposalTrace);
        Assert.Equal(InventoryToolProposalOutcome.RejectedContextConstraintMismatch, trace.Outcome);
        Assert.Equal(0, result.ToolCallsDispatched);
        Assert.Empty(harness.ReceiptCommands.ReceiptCalls);
    }

    [Fact]
    public async Task Adversarial_ReadOnlyReceiptContext_GrantsNoNewRightsAndAllowsTextReply()
    {
        var harness = CreateHarness(ownerUserId, canMutateDomain: false);
        var receiptContext = new InventoryTrustedTurnContext(
            OwnerUserId: ownerUserId,
            ConversationScope: defaultScope,
            Selection: new PendingReceiptClarificationTurnSelection(pilsnerIngredient)
        );

        harness.Model.EnqueueStep(
            (request, _) =>
            {
                Assert.Empty(request.AvailableTools);
                return Task.FromResult(
                    new InventoryTurnModelStepResult(
                        Proposal: new InventoryToolCallProposal(
                            CallId: "ro-write-1",
                            ToolName: InventoryToolNames.RecordReceipt,
                            ArgumentsJson: $$"""{"originalName":"Pilsner","amount":1,"unit":"kg","canonicalIngredientId":"{{pilsnerCanonicalId}}"}"""
                        ),
                        FinalText: null,
                        Usage: new InventoryTokenUsage(20, 10, InventoryTokenUsageKind.Actual)
                    )
                );
            }
        );

        var rejected = await harness.Handler.HandleAsync(
            CreateEnvelope(text: "1 кг", scope: defaultScope, trustedContext: receiptContext),
            CreateControls(writesEnabled: true, mutationIdempotencyKey: "srv-key-ro-actor")
        );

        Assert.Equal(InventoryTurnOutcome.ProposalRejected, rejected.Outcome);
        Assert.Equal(InventoryToolBindingErrorCode.ToolNotAvailable, rejected.BindingErrorCode);
        Assert.Empty(harness.ReceiptCommands.ReceiptCalls);

        harness.Model.EnqueueStep(
            (request, _) =>
            {
                Assert.Empty(request.AvailableTools);
                return Task.FromResult(
                    new InventoryTurnModelStepResult(
                        Proposal: null,
                        FinalText: "Запись поступлений сейчас недоступна.",
                        Usage: new InventoryTokenUsage(15, 8, InventoryTokenUsageKind.Actual)
                    )
                );
            }
        );

        var textReply = await harness.Handler.HandleAsync(
            CreateEnvelope(text: "1 кг", scope: defaultScope, trustedContext: receiptContext),
            CreateControls(writesEnabled: false)
        );

        Assert.Equal(InventoryTurnOutcome.TextReply, textReply.Outcome);
        Assert.Equal("Запись поступлений сейчас недоступна.", textReply.ReplyText);
        Assert.Empty(harness.ReceiptCommands.ReceiptCalls);
    }

    [Fact]
    public async Task StockCommand_IgnoresPriorContextAndRemainsFreshAuthorizedAndModelFree()
    {
        var harness = CreateHarness(ownerUserId, canMutateDomain: false);
        var fullStockPage = CreateDetailedPage(magnumCanonicalId, "Hop", "Magnum", 230m, "g", 2);
        harness.Queries.DetailedHandler = (_, _) =>
            Task.FromResult(QueryResult<InventoryDetailedPage>.Success(fullStockPage));

        var packageContext = new InventoryTrustedTurnContext(
            OwnerUserId: ownerUserId,
            ConversationScope: defaultScope,
            Selection: new SelectedPackageTurnSelection(packageBId, [packageAId, packageBId])
        );

        var result = await harness.Handler.HandleAsync(
            CreateEnvelope(text: "/stock", scope: defaultScope, trustedContext: packageContext),
            CreateControls(inventoryGroupEnabled: true)
        );

        Assert.Equal(InventoryTurnOutcome.StockDetailed, result.Outcome);
        Assert.Same(fullStockPage, result.DetailedPage);
        Assert.Equal(0, result.ModelStepsExecuted);
        Assert.Equal(1, result.ToolCallsDispatched);
        Assert.Empty(harness.Model.RecordedCalls);
        var queryCall = Assert.Single(harness.Queries.DetailedCalls);
        Assert.Null(queryCall.Query.Ingredients);
    }

    [Fact]
    public async Task CrossTurnReset_ContextIsNeverReusedOrReplayedAcrossTurns()
    {
        var harness = CreateHarness(ownerUserId, canMutateDomain: false);
        var detailedPage = CreateDetailedPage(magnumCanonicalId, "Hop", "Magnum", 230m, "g", 2);
        harness.Queries.DetailedHandler = (_, _) =>
            Task.FromResult(QueryResult<InventoryDetailedPage>.Success(detailedPage));

        harness.Model.EnqueueStep(
            (request, _) =>
            {
                Assert.IsType<KnownIngredientModelContext>(request.Context);
                return Task.FromResult(
                    new InventoryTurnModelStepResult(
                        Proposal: new InventoryToolCallProposal(
                            CallId: "turn1-call",
                            ToolName: InventoryToolNames.GetDetailed,
                            ArgumentsJson: $$"""{"ingredients":[{"canonicalIngredientId":"{{magnumCanonicalId}}"}]}"""
                        ),
                        FinalText: null,
                        Usage: new InventoryTokenUsage(20, 10, InventoryTokenUsageKind.Actual)
                    )
                );
            }
        );
        harness.Model.EnqueueResult(
            new InventoryTurnModelStepResult(
                Proposal: null,
                FinalText: "Осталось 230 г Magnum.",
                Usage: new InventoryTokenUsage(20, 10, InventoryTokenUsageKind.Actual)
            )
        );

        var turn1 = await harness.Handler.HandleAsync(
            CreateEnvelope(
                text: "Сколько у меня Magnum?",
                scope: defaultScope,
                trustedContext: new InventoryTrustedTurnContext(
                    ownerUserId,
                    defaultScope,
                    new KnownIngredientTurnSelection(magnumIngredient)
                )
            ),
            CreateControls()
        );
        Assert.Equal(InventoryTurnOutcome.TextReply, turn1.Outcome);

        harness.Model.EnqueueStep(
            (request, _) =>
            {
                Assert.Null(request.Context);
                Assert.Empty(request.ToolObservations);
                Assert.Equal(
                    [InventoryToolNames.GetDetailed, InventoryToolNames.ListPackageHistory],
                    request.AvailableTools.Select(t => t.Name)
                );

                return Task.FromResult(
                    new InventoryTurnModelStepResult(
                        Proposal: null,
                        FinalText: "Готов помочь с новым запросом.",
                        Usage: new InventoryTokenUsage(15, 10, InventoryTokenUsageKind.Actual)
                    )
                );
            }
        );

        var turn2 = await harness.Handler.HandleAsync(
            CreateEnvelope(text: "Привет", scope: defaultScope, trustedContext: null),
            CreateControls()
        );

        Assert.Equal(InventoryTurnOutcome.TextReply, turn2.Outcome);
        Assert.Null(turn2.DetailedPage);
        Assert.Equal(0, turn2.ToolCallsDispatched);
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
        return new TurnTestHarness(
            handler,
            queries,
            packageQueries,
            receiptCommands,
            canonicalQueries,
            model
        );
    }

    private static InventoryVerifiedTurnEnvelope CreateEnvelope(
        string text,
        InventoryTurnConversationScope? scope = null,
        InventoryTrustedTurnContext? trustedContext = null,
        Guid? resolvedUserId = null
    ) =>
        new(
            CorrelationId: Guid.NewGuid(),
            ResolvedUserId: resolvedUserId ?? ownerUserId,
            IsIdentityAllowed: true,
            IsIdentityActive: true,
            UpdateKind: InventoryTurnUpdateKind.TextMessage,
            Text: text,
            ConversationScope: scope,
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

    private static InventoryDetailedPage CreateDetailedPage(
        Guid canonicalIngredientId,
        string kind,
        string name,
        decimal amount,
        string unit,
        int packageCount
    ) =>
        new(
            Items:
            [
                new InventoryIngredientBalance(
                    Ingredient: new IngredientIdentity(kind, canonicalIngredientId),
                    InventoryItemId: null,
                    Name: name,
                    Unit: unit,
                    Amount: amount,
                    PackageCount: packageCount
                ),
            ],
            Query: new InventoryDetailedQuery(),
            TotalRows: 1,
            HasMore: false
        );

    private static InventoryPackageHistoryPage CreatePackageHistoryPage(Guid packageId) =>
        new(
            PackageId: packageId,
            Unit: "g",
            Items: [],
            Query: new InventoryPackageHistoryQuery(packageId),
            TotalRows: 0,
            HasMore: false
        );

    private static RecordInventoryReceiptResult CreateReceiptResult(decimal amount, string unit) =>
        new(
            OperationId: Guid.NewGuid(),
            InventoryItemId: Guid.NewGuid(),
            InventoryTransactionId: Guid.NewGuid(),
            ReceivedAmount: amount,
            Unit: unit,
            CommittedAt: DateTimeOffset.UtcNow,
            WasReplayed: false
        );

    private sealed record TurnTestHarness(
        InventoryTextTurnHandler Handler,
        RecordingInventoryQueries Queries,
        RecordingInventoryPackageQueries PackageQueries,
        RecordingInventoryReceiptCommands ReceiptCommands,
        RecordingCanonicalIngredientQueries CanonicalQueries,
        ScriptedInventoryTurnModel Model
    );
}
